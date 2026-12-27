"""Offline software compositor using exact generated PNGs and barrel-SDF math for visual QA."""

from __future__ import annotations

import math
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw

from texgen.fonts import load_font
from texgen.postprocess import parse_hex_color


def _alpha_composite_into(dst: Image.Image, src: Image.Image, x: float, y: float) -> None:
    """Paste RGBA src onto RGBA dst centered or top-left at integer (x, y) using alpha compositing."""
    dst.alpha_composite(src, (int(round(x)), int(round(y))))


def _sprite_from_atlas(atlas: Image.Image, meta: dict) -> Image.Image:
    """Extract a sprite using Unity bottom-left coordinates."""
    _, ah = atlas.size
    x = int(meta["x"])
    w = int(meta["w"])
    h = int(meta["h"])
    top_y = ah - (int(meta["y"]) + h)
    return atlas.crop((x, top_y, x + w, top_y + h))


def _render_adi_barrel(
    w: int,
    h: int,
    arc_radius: float,
    pitch_deg: float,
    roll_deg: float,
    pitch_ladder: Image.Image,
    pitch_metrics: dict,
    sky_rgb: tuple[int, int, int],
    gnd_rgb: tuple[int, int, int],
    horizon_px: float = 2.5,
    pivot_offset_x: float = 0.0,
    pivot_offset_y: float = 0.0,
    ladder_top_clip_px: float | None = None,
) -> Image.Image:
    """Render barrel-SDF-clipped ADI matching Instrument_ADI.shader math."""
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    px = xx - (w - 1) * 0.5
    py = (h - 1) * 0.5 - yy  # +Y up to match Unity UV convention

    half_w = w * 0.5
    half_h = h * 0.5
    arc_y_offset = max(0.0, arc_radius - half_h)

    d_x = np.abs(px) - half_w
    d_arc = np.sqrt(px * px + (np.abs(py) + arc_y_offset) ** 2) - arc_radius
    d = np.maximum(d_x, d_arc)
    mask_alpha = np.clip(0.5 - d, 0.0, 1.0)

    # Shift into pitch/roll pivot coordinates (pivot_offset_y is +down in canvas px, so subtract from +Y-up py)
    lpx = px - pivot_offset_x
    lpy = py + pivot_offset_y

    # Rotate by roll angle
    rad = math.radians(roll_deg)
    s, c = math.sin(rad), math.cos(rad)
    rx = lpx * c - lpy * s
    ry = lpx * s + lpy * c

    # Sky/ground split at rotated pitch offset
    px_per_deg = float(pitch_metrics["PitchUvPerDeg"]) * float(pitch_metrics["PitchTexHeight"])
    shifted_y = ry + pitch_deg * px_per_deg

    t_sky = np.clip(0.5 + shifted_y * 0.8, 0.0, 1.0)[..., None]
    sky = np.array(sky_rgb, dtype=np.float32)
    gnd = np.array(gnd_rgb, dtype=np.float32)
    col = gnd * (1.0 - t_sky) + sky * t_sky

    # White horizon line
    hz = np.clip(1.0 - (np.abs(shifted_y) - horizon_px * 0.5), 0.0, 1.0)[..., None]
    col = col * (1.0 - hz) + 255.0 * hz

    # Sample pitch ladder texture with bilinear interpolation (matches Unity FilterMode.Bilinear)
    pl_arr = np.asarray(pitch_ladder, dtype=np.float32)
    pl_h, pl_w, _ = pl_arr.shape
    pl_u = (rx / float(pl_w)) + 0.5
    pl_v = 0.5 + (pitch_deg + ry / px_per_deg) * float(pitch_metrics["PitchUvPerDeg"])
    in_bounds = (pl_u >= 0.0) & (pl_u <= 1.0) & (pl_v >= 0.0) & (pl_v <= 1.0)
    if ladder_top_clip_px is not None:
        in_bounds = in_bounds & (yy >= ladder_top_clip_px)
    fx = np.clip(pl_u * (pl_w - 1), 0.0, pl_w - 1.001)
    fy = np.clip((1.0 - pl_v) * (pl_h - 1), 0.0, pl_h - 1.001)
    x0 = fx.astype(np.int32)
    y0 = fy.astype(np.int32)
    wx = (fx - x0)[..., None]
    wy = (fy - y0)[..., None]
    c00 = pl_arr[y0, x0]
    c10 = pl_arr[y0, x0 + 1]
    c01 = pl_arr[y0 + 1, x0]
    c11 = pl_arr[y0 + 1, x0 + 1]
    sampled = (c00 * (1.0 - wx) + c10 * wx) * (1.0 - wy) + (c01 * (1.0 - wx) + c11 * wx) * wy
    la = (sampled[..., 3:4] / 255.0) * in_bounds[..., None]
    col = col * (1.0 - la) + sampled[..., :3] * la

    out = np.empty((h, w, 4), dtype=np.uint8)
    out[..., :3] = np.clip(np.round(col), 0, 255).astype(np.uint8)
    out[..., 3] = np.clip(np.round(mask_alpha * 255.0), 0, 255).astype(np.uint8)
    return Image.fromarray(out, mode="RGBA")


def _sample_repeat_v_strip(
    drum_arr: np.ndarray,
    strip_min_u: float,
    strip_max_u: float,
    center_phase: float,
    visible_span_repeat: float,
    out_w: int,
    out_h: int,
) -> Image.Image:
    """Sample a Repeat-V texture strip with bilinear filtering + vertical box supersampling for minification."""
    th, tw, _ = drum_arr.shape
    arr_f = drum_arr.astype(np.float32)
    u_lin = np.linspace(strip_min_u + 0.5 / tw, strip_max_u - 0.5 / tw, out_w, dtype=np.float32)
    fx = np.clip(u_lin * (tw - 1), 0.0, tw - 1.001)
    x0 = fx.astype(np.int32)
    wx = (fx - x0)[None, :, None]

    # Supersample vertically to match mip-free bilinear/area downscaling cleanly without aliasing
    v_step = visible_span_repeat / float(out_h)
    sub_n = max(1, int(math.ceil(v_step * th)))
    sub_offsets = (np.arange(sub_n, dtype=np.float32) + 0.5) / sub_n - 0.5
    v_base = center_phase + np.linspace(0.5, -0.5, out_h, dtype=np.float32) * visible_span_repeat

    acc_pm = np.zeros((out_h, out_w, 3), dtype=np.float32)
    acc_a = np.zeros((out_h, out_w, 1), dtype=np.float32)
    for so in sub_offsets:
        v_mod = np.mod(v_base + so * v_step, 1.0)
        fy = (1.0 - v_mod) * th
        y0 = np.floor(fy).astype(np.int32) % th
        y1 = (y0 + 1) % th
        wy = (fy - np.floor(fy))[:, None, None]

        c00 = arr_f[y0[:, None], x0[None, :]]
        c10 = arr_f[y0[:, None], (x0 + 1)[None, :]]
        c01 = arr_f[y1[:, None], x0[None, :]]
        c11 = arr_f[y1[:, None], (x0 + 1)[None, :]]
        # Interpolate in premultiplied space to match clean alpha compositing
        row_rgb = (c00[..., :3] * (c00[..., 3:4] / 255.0) * (1.0 - wx) + c10[..., :3] * (c10[..., 3:4] / 255.0) * wx) * (1.0 - wy) + (
            c01[..., :3] * (c01[..., 3:4] / 255.0) * (1.0 - wx) + c11[..., :3] * (c11[..., 3:4] / 255.0) * wx
        ) * wy
        row_a = (c00[..., 3:4] * (1.0 - wx) + c10[..., 3:4] * wx) * (1.0 - wy) + (
            c01[..., 3:4] * (1.0 - wx) + c11[..., 3:4] * wx
        ) * wy
        acc_pm += row_rgb
        acc_a += row_a

    avg_a = acc_a / float(sub_n)
    avg_pm = acc_pm / float(sub_n)
    out = np.zeros((out_h, out_w, 4), dtype=np.uint8)
    mask = (avg_a[..., 0] > 1.0)
    out_rgb = np.zeros_like(avg_pm)
    out_rgb[mask] = np.clip(avg_pm[mask] / (avg_a[mask] / 255.0), 0.0, 255.0)
    out[..., :3] = np.round(out_rgb).astype(np.uint8)
    out[..., 3] = np.clip(np.round(avg_a[..., 0]), 0, 255).astype(np.uint8)
    return Image.fromarray(out, mode="RGBA")


def _compose_isis_bugs_page(
    state: dict,
    spec: dict,
    textures: dict[str, Image.Image],
    sprites_by_name: dict[str, dict],
    font_dir: Path | None = None,
) -> Image.Image:
    cw = int(spec["canvas"]["width"])
    ch = int(spec["canvas"]["height"])
    pal = spec["palette"]
    layout = spec["layout"]
    atlas = textures["symbolAtlas"]

    canvas = Image.new("RGBA", (cw, ch), (0, 0, 0, 255))
    draw = ImageDraw.Draw(canvas)

    white = parse_hex_color(pal["white"])
    cyan = parse_hex_color(pal["cyan"])
    font_lbl = load_font("regular", 34, font_dir=font_dir)
    font_num = load_font("mono", 31, font_dir=font_dir)
    font_off = load_font("regular", 33, font_dir=font_dir)
    font_hint = load_font("regular", 15, font_dir=font_dir)

    def _rect_center(key: str) -> tuple[float, float]:
        r = layout[key]
        return r["x"] + r["w"] * 0.5, r["y"] + r["h"] * 0.5

    def _draw_ink_centered(cx: float, cy: float, text: str, font, fill) -> None:
        bb = font.getbbox(text, anchor="lt")
        dx = cx - (bb[0] + bb[2]) * 0.5
        dy = cy - (bb[1] + bb[3]) * 0.5
        draw.text((dx, dy), text, font=font, fill=fill, anchor="lt")

    _draw_ink_centered(*_rect_center("bugsExitLabel"), "EXIT", font_lbl, cyan)
    if "sym_bugs_arrow_up" in sprites_by_name:
        arr_up = _sprite_from_atlas(atlas, sprites_by_name["sym_bugs_arrow_up"])
        r = layout["bugsExitArrow"]
        _alpha_composite_into(canvas, arr_up, r["x"], r["y"])

    _draw_ink_centered(*_rect_center("bugsTitleLabel"), "BUGS", font_lbl, white)
    _draw_ink_centered(*_rect_center("bugsSpdHeader"), "SPD", font_lbl, white)
    _draw_ink_centered(*_rect_center("bugsAltHeader"), "ALT", font_lbl, white)

    spd0 = layout["bugsSpdBox0"]
    spd1 = layout["bugsSpdBox1"]
    spd2 = layout["bugsSpdBox2"]
    spd3 = layout["bugsSpdBox3"]
    alt0 = layout["bugsAltBox0"]
    alt1 = layout["bugsAltBox1"]

    top_y = spd0["y"] + spd0["h"] // 2
    bot_y = spd3["y"] + spd3["h"] // 2
    spd_cx = spd0["x"] + spd0["w"] // 2
    alt_cx = 345

    draw.rectangle([spd0["x"] + spd0["w"], top_y - 1, alt_cx, top_y], fill=white)
    draw.rectangle([alt_cx - 1, top_y - 1, alt_cx, alt0["y"] - 1], fill=white)
    draw.rectangle([spd_cx - 1, spd0["y"] + spd0["h"], spd_cx, spd1["y"] - 1], fill=white)
    draw.rectangle([spd_cx - 1, spd1["y"] + spd1["h"], spd_cx, spd2["y"] - 1], fill=white)
    draw.rectangle([spd_cx - 1, spd2["y"] + spd2["h"], spd_cx, spd3["y"] - 1], fill=white)
    draw.rectangle([alt_cx - 1, alt0["y"] + alt0["h"], alt_cx, alt1["y"] - 1], fill=white)
    draw.rectangle([alt_cx - 1, alt1["y"] + alt1["h"], alt_cx, bot_y], fill=white)
    draw.rectangle([spd3["x"] + spd3["w"], bot_y - 1, alt_cx, bot_y], fill=white)

    _draw_ink_centered(*_rect_center("bugsPlusHint"), "(+)", font_hint, white)
    _draw_ink_centered(*_rect_center("bugsMinusHint"), "(-)", font_hint, white)

    selected_idx = int(state.get("bugsSelectedIndex", 0))
    flash_visible = bool(state.get("bugsFlashBoxVisible", True))
    spd_bugs = list(state.get("spdBugs", []))
    alt_bugs = list(state.get("altBugs", []))

    spd_box_sprite = _sprite_from_atlas(atlas, sprites_by_name["sym_bugs_box_spd"]) if "sym_bugs_box_spd" in sprites_by_name else None
    alt_box_sprite = _sprite_from_atlas(atlas, sprites_by_name["sym_bugs_box_alt"]) if "sym_bugs_box_alt" in sprites_by_name else None

    for i in range(4):
        b = spd_bugs[i] if i < len(spd_bugs) else {}
        enabled = bool(b.get("enabled", False))
        kt = int(round(float(b.get("kt", 0))))
        box_key = f"bugsSpdBox{i}"
        off_key = f"bugsSpdOff{i}"
        r = layout[box_key]
        if spd_box_sprite is not None and not (selected_idx == i and not flash_visible):
            _alpha_composite_into(canvas, spd_box_sprite, r["x"], r["y"])
        _draw_ink_centered(r["x"] + r["w"] * 0.5, r["y"] + r["h"] * 0.5 + 1.0, f"{kt:03d}", font_num, white)
        if not enabled:
            ox, oy = _rect_center(off_key)
            _draw_ink_centered(ox, oy + 1.0, "OFF", font_off, white)

    alt_sel_map = {0: 5, 1: 4}
    for i in range(2):
        b = alt_bugs[i] if i < len(alt_bugs) else {}
        enabled = bool(b.get("enabled", False))
        ft = int(round(float(b.get("ft", 0))))
        box_key = f"bugsAltBox{i}"
        off_key = f"bugsAltOff{i}"
        r = layout[box_key]
        if alt_box_sprite is not None and not (selected_idx == alt_sel_map[i] and not flash_visible):
            _alpha_composite_into(canvas, alt_box_sprite, r["x"], r["y"])
        _draw_ink_centered(r["x"] + r["w"] * 0.5, r["y"] + r["h"] * 0.5 + 1.0, f"{ft:05d}", font_num, white)
        if not enabled:
            ox, oy = _rect_center(off_key)
            _draw_ink_centered(ox, oy + 1.0, "OFF", font_off, white)

    _draw_ink_centered(*_rect_center("bugsSetSelectLabel"), "SET/SELECT", font_lbl, cyan)
    if "sym_bugs_arrow_right" in sprites_by_name:
        arr_rt = _sprite_from_atlas(atlas, sprites_by_name["sym_bugs_arrow_right"])
        r = layout["bugsSetSelectArrow"]
        _alpha_composite_into(canvas, arr_rt, r["x"], r["y"])

    return canvas


def compose_isis_scenario(
    state: dict,
    spec: dict,
    textures: dict[str, Image.Image],
    sprites_by_name: dict[str, dict],
    metrics: dict,
    font_dir: Path | None = None,
) -> Image.Image:
    """Compose a 512x512 ISIS frame from generated textures matching the Unity shader design."""
    if state.get("bugsPageActive"):
        return _compose_isis_bugs_page(state, spec, textures, sprites_by_name, font_dir=font_dir)

    cw = int(spec["canvas"]["width"])
    ch = int(spec["canvas"]["height"])
    pal = spec["palette"]
    layout = spec["layout"]

    canvas = Image.new("RGBA", (cw, ch), (0, 0, 0, 255))
    draw = ImageDraw.Draw(canvas)

    pitch_deg = float(state.get("pitchDeg", 0.0))
    roll_deg = float(state.get("rollDeg", 0.0))
    ias_kt = float(state.get("iasKt", 250.0))
    alt_ft = float(state.get("altFt", 36000.0))
    mach = state.get("mach")
    baro = str(state.get("baro", "STD"))
    ls_on = bool(state.get("lsOn", False))
    loc_dots = float(state.get("locDots", 0.0))
    gs_dots = float(state.get("gsDots", 0.0))
    spd_bugs = list(state.get("spdBugs", []))
    alt_bugs = list(state.get("altBugs", []))

    # 1) ADI barrel
    adi_l = layout["adi"]
    pivot_x = float(adi_l.get("pivotX", adi_l["x"] + adi_l["w"] * 0.5))
    pivot_y = float(adi_l.get("pivotY", adi_l["y"] + adi_l["h"] * 0.5 + 14.5))
    adi_cx = adi_l["x"] + adi_l["w"] * 0.5
    adi_cy = adi_l["y"] + adi_l["h"] * 0.5

    adi_img = _render_adi_barrel(
        w=int(adi_l["w"]),
        h=int(adi_l["h"]),
        arc_radius=float(adi_l["arcRadius"]),
        pitch_deg=pitch_deg,
        roll_deg=roll_deg,
        pitch_ladder=textures["pitchLadder"],
        pitch_metrics=metrics,
        sky_rgb=parse_hex_color(pal["sky"])[:3],
        gnd_rgb=parse_hex_color(pal["ground"])[:3],
        pivot_offset_x=pivot_x - adi_cx,
        pivot_offset_y=pivot_y - adi_cy,
        ladder_top_clip_px=float(adi_l.get("ladderTopClipPx", 60.0)),
    )
    _alpha_composite_into(canvas, adi_img, adi_l["x"], adi_l["y"])

    atlas = textures["symbolAtlas"]

    # 2) Roll scale arc (fixed) & roll index/slip (clipped softly to ADI barrel width)
    if "sym_roll_scale_arc" in sprites_by_name:
        arc = _sprite_from_atlas(atlas, sprites_by_name["sym_roll_scale_arc"])
        arc_x = int(round(pivot_x - arc.width * 0.5))
        arc_y = int(round(adi_l["y"] + 4))
        # Clip arc horizontally to ADI bounds
        clip_l = max(0, int(round(adi_l["x"])) - arc_x)
        clip_r = min(arc.width, int(round(adi_l["x"] + adi_l["w"])) - arc_x)
        if clip_r > clip_l:
            arc_crop = arc.crop((clip_l, 0, clip_r, arc.height))
            _alpha_composite_into(canvas, arc_crop, arc_x + clip_l, arc_y)

    if "sym_roll_index" in sprites_by_name:
        ri = _sprite_from_atlas(atlas, sprites_by_name["sym_roll_index"])
        # Rotate roll index + slip trapezoid together around ADI pivot when rolled
        slip = _sprite_from_atlas(atlas, sprites_by_name["sym_slip_trapezoid"]) if "sym_slip_trapezoid" in sprites_by_name else None
        ri_top_y = adi_l["y"] + 27
        if abs(roll_deg) > 0.01:
            rad = math.radians(roll_deg)
            dist = pivot_y - (ri_top_y + ri.height * 0.5)
            rx_c = pivot_x + math.sin(rad) * dist
            ry_c = pivot_y - math.cos(rad) * dist
            ri_rot = ri.rotate(-roll_deg, resample=Image.Resampling.BICUBIC, expand=True)
            _alpha_composite_into(canvas, ri_rot, rx_c - ri_rot.width * 0.5, ry_c - ri_rot.height * 0.5)
            if slip is not None:
                sdist = pivot_y - (ri_top_y + ri.height + slip.height * 0.5 - 3)
                sx_c = pivot_x + math.sin(rad) * sdist
                sy_c = pivot_y - math.cos(rad) * sdist
                slip_rot = slip.rotate(-roll_deg, resample=Image.Resampling.BICUBIC, expand=True)
                _alpha_composite_into(canvas, slip_rot, sx_c - slip_rot.width * 0.5, sy_c - slip_rot.height * 0.5)
        else:
            _alpha_composite_into(canvas, ri, pivot_x - ri.width * 0.5, ri_top_y)
            if slip is not None:
                _alpha_composite_into(canvas, slip, pivot_x - slip.width * 0.5, ri_top_y + ri.height - 3)

    # 3) Speed tape slice (centered vertically at pivot_y)
    spd_l = layout["speedTape"]
    st_arr = np.asarray(textures["speedTape"], dtype=np.uint8)
    st_h, st_w, _ = st_arr.shape
    spd_mid_y = spd_l["y"] + spd_l["h"] * 0.5
    spd_offset_px = pivot_y - spd_mid_y
    v_center = float(metrics["SpdUvAtMin"]) + (ias_kt - float(metrics["SpdMinKt"])) * float(metrics["SpdUvPerKt"])
    v_center += spd_offset_px / float(st_h)
    v_span = float(spd_l["h"]) / float(st_h)
    v_lin = v_center + np.linspace(0.5, -0.5, int(spd_l["h"]), dtype=np.float32) * v_span
    sy = np.clip(np.round((1.0 - v_lin) * (st_h - 1)).astype(np.int32), 0, st_h - 1)
    in_b = (v_lin >= 0.0) & (v_lin <= 1.0)
    slice_arr = st_arr[sy, -int(spd_l["w"]):].copy()
    slice_arr[~in_b, 3] = 0
    _alpha_composite_into(canvas, Image.fromarray(slice_arr, mode="RGBA"), spd_l["x"], spd_l["y"])

    # Speed reference yellow triangle
    if "sym_spd_ref_tri" in sprites_by_name:
        tri = _sprite_from_atlas(atlas, sprites_by_name["sym_spd_ref_tri"])
        _alpha_composite_into(canvas, tri, adi_l["x"], pivot_y - tri.height * 0.5)

    spd_px_per_kt = float(metrics["SpdUvPerKt"]) * float(metrics["SpdTexHeight"])
    if spd_bugs and "sym_bug_cyan_dash" in sprites_by_name:
        dash = _sprite_from_atlas(atlas, sprites_by_name["sym_bug_cyan_dash"])
        dash_x = spd_l["x"] + spd_l["w"] - dash.width
        for b in spd_bugs:
            if not b.get("enabled", False):
                continue
            bug_kt = float(b.get("kt", 0.0))
            bug_y = pivot_y - (bug_kt - ias_kt) * spd_px_per_kt
            if spd_l["y"] <= bug_y <= spd_l["y"] + spd_l["h"]:
                _alpha_composite_into(canvas, dash, dash_x, bug_y - dash.height * 0.5)

    # 4) Altitude tape ticks (Strip 0) + pooled 500ft labels
    alt_l = layout["altTape"]
    drum_arr = np.asarray(textures["altTapeDrum"], dtype=np.uint8)
    px_per_100 = float(metrics["AltPxPer100Ft"])
    alt_mid_y = alt_l["y"] + alt_l["h"] * 0.5
    alt_offset_rep = (pivot_y - alt_mid_y) / (5.0 * px_per_100)
    alt_phase = (alt_ft / float(metrics["AltFeetPerRepeat"])) + alt_offset_rep
    vis_rep = float(alt_l["h"]) / (5.0 * px_per_100)
    strip0_w = int(round((metrics["AltStrip0MaxU"] - metrics["AltStrip0MinU"]) * metrics["AltTexWidth"]))
    tick_img = _sample_repeat_v_strip(
        drum_arr,
        float(metrics["AltStrip0MinU"]),
        float(metrics["AltStrip0MaxU"]),
        alt_phase,
        vis_rep,
        strip0_w,
        int(alt_l["h"]),
    )
    _alpha_composite_into(canvas, tick_img, alt_l["x"], alt_l["y"])

    # 500ft labels (e.g. 355, 360, 365) aligned strictly with 500ft dots
    alt_font = load_font("mono", 31, font_dir=font_dir)
    white = parse_hex_color(pal["white"])
    alt_center_y = pivot_y
    base_500 = int(math.floor(alt_ft / 500.0)) * 500
    px_per_ft = px_per_100 / 100.0
    for off in range(-3, 4):
        val = base_500 + off * 500
        ly = alt_center_y - (val - alt_ft) * px_per_ft
        if alt_l["y"] + 8 <= ly <= alt_l["y"] + alt_l["h"] - 8:
            lbl = f"{abs(val) // 100:03d}"
            draw.text((alt_l["x"] + 8, ly), lbl, font=alt_font, fill=white, anchor="lm")

    alt_bug_near = False
    if alt_bugs:
        dash = _sprite_from_atlas(atlas, sprites_by_name["sym_bug_cyan_dash"]) if "sym_bug_cyan_dash" in sprites_by_name else None
        bug_box = _sprite_from_atlas(atlas, sprites_by_name["sym_alt_bug_box_cyan"]) if "sym_alt_bug_box_cyan" in sprites_by_name else None
        for b in alt_bugs:
            if not b.get("enabled", False):
                continue
            bug_ft = float(b.get("ft", 0.0))
            if abs(alt_ft - bug_ft) <= 100.0:
                alt_bug_near = True
            bug_y = alt_center_y - (bug_ft - alt_ft) * px_per_ft
            if not (alt_l["y"] <= bug_y <= alt_l["y"] + alt_l["h"]):
                continue
            if int(round(bug_ft)) % 500 == 0 and bug_box is not None:
                lbl = f"{abs(int(round(bug_ft))) // 100:03d}"
                bb = alt_font.getbbox(lbl, anchor="lm")
                lbl_cx = alt_l["x"] + 8 + (bb[0] + bb[2]) * 0.5
                _alpha_composite_into(canvas, bug_box, lbl_cx - bug_box.width * 0.5, bug_y - bug_box.height * 0.5)
            elif dash is not None:
                _alpha_composite_into(canvas, dash, alt_l["x"] + 2, bug_y - dash.height * 0.5)

    # 5) Fixed aircraft symbol (drawn underneath LS GS bar / yellow alt box)
    if "sym_aircraft_fixed" in sprites_by_name:
        ac = _sprite_from_atlas(atlas, sprites_by_name["sym_aircraft_fixed"])
        _alpha_composite_into(canvas, ac, pivot_x - ac.width * 0.5, alt_center_y - 10.5)

    # 6) Optional LS LOC/GS bars + magenta diamonds
    if ls_on:
        loc_l = layout.get("locBar")
        gs_l = layout.get("gsBar")
        if "sym_ls_loc_bar" in sprites_by_name:
            lbar = _sprite_from_atlas(atlas, sprites_by_name["sym_ls_loc_bar"])
            lx = float(loc_l["x"]) if loc_l else pivot_x - lbar.width * 0.5
            ly = float(loc_l["y"]) if loc_l else adi_l["y"] + adi_l["h"] - 34
            _alpha_composite_into(canvas, lbar, lx, ly)
            if "sym_ls_diamond_full" in sprites_by_name:
                dia = _sprite_from_atlas(atlas, sprites_by_name["sym_ls_diamond_full"])
                dia_loc = dia.resize((28, 17), Image.Resampling.LANCZOS)
                dx = (lx + lbar.width * 0.5) + max(-2.0, min(2.0, loc_dots)) * 41.5 - dia_loc.width * 0.5
                dy = ly + lbar.height * 0.5 - dia_loc.height * 0.5
                _alpha_composite_into(canvas, dia_loc, dx, dy)
        if "sym_ls_gs_bar" in sprites_by_name:
            gbar = _sprite_from_atlas(atlas, sprites_by_name["sym_ls_gs_bar"])
            gx = float(gs_l["x"]) if gs_l else adi_l["x"] + adi_l["w"] - 85
            gy = float(gs_l["y"]) if gs_l else pivot_y - gbar.height * 0.5
            _alpha_composite_into(canvas, gbar, gx, gy)
            if "sym_ls_diamond_full" in sprites_by_name:
                dia = _sprite_from_atlas(atlas, sprites_by_name["sym_ls_diamond_full"])
                dia_gs = dia.resize((17, 28), Image.Resampling.LANCZOS)
                dx = gx + gbar.width * 0.5 - dia_gs.width * 0.5
                dy = gy + gbar.height * 0.5 - max(-2.0, min(2.0, gs_dots)) * 41.5 - dia_gs.height * 0.5
                _alpha_composite_into(canvas, dia_gs, dx, dy)

    alt_box_key = "sym_alt_box_cyan" if alt_bug_near and "sym_alt_box_cyan" in sprites_by_name else "sym_alt_box_yellow"
    if alt_box_key in sprites_by_name:
        abox = _sprite_from_atlas(atlas, sprites_by_name[alt_box_key])
        abox_l = layout.get("altBox")
        bx = float(abox_l["x"]) if abox_l else alt_l["x"] - 70
        by = alt_center_y - abox.height * 0.5
        _alpha_composite_into(canvas, abox, bx, by)

        green = parse_hex_color(pal["green"])
        big_font = load_font("mono", 38, font_dir=font_dir)
        hi_val = int(math.floor(abs(alt_ft) / 100.0))
        hi_text = str(hi_val)
        draw.text((bx + 100, alt_center_y), hi_text, font=big_font, fill=green, anchor="rm")

        drum_phase = (alt_ft % 100.0) / 100.0
        drum_img = _sample_repeat_v_strip(
            drum_arr,
            float(metrics["AltDrum20MinU"]),
            float(metrics["AltDrum20MaxU"]),
            drum_phase,
            0.22,
            52,
            52,
        )
        _alpha_composite_into(canvas, drum_img, bx + 106, by + 6)

    # 8) Bottom Mach & Baro text
    cyan = parse_hex_color(pal["cyan"])
    green = parse_hex_color(pal["green"])
    bot_font = load_font("regular", 34, font_dir=font_dir)
    if mach is not None and float(mach) > 0.50:
        draw.text((48, 446), f".{int(round(float(mach) * 100)):02d}", font=bot_font, fill=green, anchor="lm")
    baro_l = layout.get("baroLabel")
    baro_x = float(baro_l["x"] + baro_l["w"] * 0.5) if baro_l else pivot_x - 8
    baro_y = float(baro_l["y"] + baro_l["h"] * 0.5) if baro_l else 446
    draw.text((baro_x, baro_y), baro, font=bot_font, fill=cyan, anchor="mm")

    return canvas


def run_qa_composites(
    spec: dict,
    textures: dict[str, Image.Image],
    sprites_by_name: dict[str, dict],
    metrics: dict,
    qa_out: Path,
    ref_dir: Path | None = None,
    font_dir: Path | None = None,
) -> list[Path]:
    qa_out.mkdir(parents=True, exist_ok=True)
    outputs: list[Path] = []
    scenarios = spec.get("qaScenarios", [])
    for sc in scenarios:
        name = sc["name"]
        comp = compose_isis_scenario(sc["state"], spec, textures, sprites_by_name, metrics, font_dir=font_dir)
        out_single = qa_out / f"qa_offline_{name}.png"
        comp.save(out_single)
        outputs.append(out_single)

        ref_file = sc.get("refFile")
        if ref_dir is not None and ref_file:
            ref_path = ref_dir / ref_file
            if ref_path.is_file():
                ref_img = Image.open(ref_path).convert("RGBA").resize(comp.size, Image.Resampling.LANCZOS)
                ref_rgb = np.asarray(ref_img.convert("RGB"), dtype=np.int16)
                comp_rgb = np.asarray(comp.convert("RGB"), dtype=np.int16)
                diff = np.clip(np.abs(ref_rgb - comp_rgb) * 2, 0, 255).astype(np.uint8)
                diff_img = Image.fromarray(diff, mode="RGB")

                w, h = comp.size
                sheet = Image.new("RGB", (w * 3, h), (16, 16, 16))
                sheet.paste(ref_img.convert("RGB"), (0, 0))
                sheet.paste(comp.convert("RGB"), (w, 0))
                sheet.paste(diff_img, (w * 2, 0))
                out_cmp = qa_out / f"qa_compare_{name}.png"
                sheet.save(out_cmp)
                outputs.append(out_cmp)
    return outputs
