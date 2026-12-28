"""Offline software compositor using exact generated PNGs and barrel-SDF math for visual QA."""

from __future__ import annotations

import json
import math
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw

from texgen.compare import compute_metrics, make_roi_contact_sheet, make_three_panel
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


def _eval_knots(deg: float, knots: list[tuple[float, float]]) -> float:
    if len(knots) < 2:
        return 0.0
    if deg <= knots[0][0]:
        d0, p0 = knots[0]
        d1, p1 = knots[1]
        slope = (p1 - p0) / max(1e-6, d1 - d0)
        return p0 + (deg - d0) * slope
    if deg >= knots[-1][0]:
        d0, p0 = knots[-2]
        d1, p1 = knots[-1]
        slope = (p1 - p0) / max(1e-6, d1 - d0)
        return p1 + (deg - d1) * slope
    for i in range(len(knots) - 1):
        d0, p0 = knots[i]
        d1, p1 = knots[i + 1]
        if d0 <= deg <= d1:
            t = (deg - d0) / max(1e-6, d1 - d0)
            return p0 + t * (p1 - p0)
    return 0.0


def _pitch_deg_to_px_scalar(
    deg: float,
    knots: list[tuple[float, float]] | None,
    default_px_per_deg: float,
    pos_knots: list[tuple[float, float]] | None = None,
    neg_knots: list[tuple[float, float]] | None = None,
) -> float:
    if pos_knots and deg >= 0.0:
        return _eval_knots(deg, pos_knots)
    if neg_knots and deg < 0.0:
        return _eval_knots(deg, neg_knots)
    if not knots:
        return deg * default_px_per_deg
    sign = 1.0 if deg >= 0.0 else -1.0
    return sign * _eval_knots(abs(deg), knots)


def _extract_knots_prefixed(metrics: dict, prefix: str) -> list[tuple[float, float]] | None:
    cnt = int(metrics.get(f"{prefix}KnotCount", 0))
    if cnt < 2:
        return None
    pts = [(float(metrics[f"{prefix}KnotDeg{i}"]), float(metrics[f"{prefix}KnotPx{i}"])) for i in range(cnt)]
    pts.sort(key=lambda item: item[0])
    return pts


def _extract_pitch_knots(metrics: dict) -> list[tuple[float, float]] | None:
    return _extract_knots_prefixed(metrics, "Pitch")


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
    pitch_knots: list[tuple[float, float]] | None = None,
    pitch_pos_knots: list[tuple[float, float]] | None = None,
    pitch_neg_knots: list[tuple[float, float]] | None = None,
    cap_limit_px: float | None = None,
    cap_top_px: float | None = None,
    cap_bottom_px: float | None = None,
    cap_line_px: float = 2.0,
    prot_eq_sprite: Image.Image | None = None,
    hdg_deg: float | None = None,
    hdg_px_per_deg: float | None = None,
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

    ct = cap_top_px if cap_top_px is not None else cap_limit_px
    cb = cap_bottom_px if cap_bottom_px is not None else cap_limit_px

    # Sky/ground split at rotated pitch offset
    px_per_deg = float(pitch_metrics["PitchUvPerDeg"]) * float(pitch_metrics["PitchTexHeight"])
    pitch_offset_px = _pitch_deg_to_px_scalar(pitch_deg, pitch_knots, px_per_deg, pitch_pos_knots, pitch_neg_knots)
    if ct is not None and cb is not None:
        horizon_offset_px = max(-ct, min(cb, pitch_offset_px))
        shifted_y = ry + horizon_offset_px
    else:
        shifted_y = ry + pitch_offset_px

    t_sky = np.clip(0.5 + shifted_y * 0.8, 0.0, 1.0)[..., None]
    sky = np.array(sky_rgb, dtype=np.float32)
    gnd = np.array(gnd_rgb, dtype=np.float32)
    col = gnd * (1.0 - t_sky) + sky * t_sky

    # White horizon line
    hz = np.clip(1.0 - (np.abs(shifted_y) - horizon_px * 0.5), 0.0, 1.0)[..., None]
    col = col * (1.0 - hz) + 255.0 * hz

    if hdg_deg is not None and hdg_px_per_deg is not None and hdg_px_per_deg > 0.0:
        spacing = hdg_px_per_deg * 10.0
        phase = (hdg_deg % 10.0) * hdg_px_per_deg
        rel_x = np.mod(rx + phase + spacing * 0.5, spacing) - spacing * 0.5
        in_tick_y = (shifted_y <= -horizon_px * 0.5) & (shifted_y >= -(horizon_px * 0.5 + 6.0))
        tick_a = np.clip(1.0 - (np.abs(rel_x) - 0.75), 0.0, 1.0) * in_tick_y
        col = col * (1.0 - tick_a[..., None]) + 255.0 * tick_a[..., None]

    # Sample pitch ladder texture with bilinear interpolation (matches Unity FilterMode.Bilinear)
    pl_arr = np.asarray(pitch_ladder, dtype=np.float32)
    pl_h, pl_w, _ = pl_arr.shape
    pl_u = (rx / float(pl_w)) + 0.5
    pl_v = 0.5 + (ry + pitch_offset_px) / float(pl_h)
    in_bounds = (pl_u >= 0.0) & (pl_u <= 1.0) & (pl_v >= 0.0) & (pl_v <= 1.0)
    if ladder_top_clip_px is not None:
        in_bounds = in_bounds & (yy >= ladder_top_clip_px)
    if ct is not None and cb is not None:
        in_bounds = in_bounds & (ry <= ct) & (ry >= -cb)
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

    if ct is not None and cb is not None:
        dist_cap = np.minimum(np.abs(ry - ct), np.abs(ry + cb))
        sh_a = np.clip(1.0 - (dist_cap - (cap_line_px * 0.5 + 0.9)), 0.0, 1.0)[..., None] * (120.0 / 255.0)
        col = col * (1.0 - sh_a)
        cap_a = np.clip(1.0 - (dist_cap - cap_line_px * 0.5), 0.0, 1.0)[..., None]
        col = col * (1.0 - cap_a) + 255.0 * cap_a

    out = np.empty((h, w, 4), dtype=np.uint8)
    out[..., :3] = np.clip(np.round(col), 0, 255).astype(np.uint8)
    out[..., 3] = np.clip(np.round(mask_alpha * 255.0), 0, 255).astype(np.uint8)
    adi_img = Image.fromarray(out, mode="RGBA")

    if prot_eq_sprite is not None:
        eq_layer = Image.new("RGBA", (w, h), (0, 0, 0, 0))
        eq_rot = prot_eq_sprite.rotate(-roll_deg, resample=Image.Resampling.BICUBIC, expand=True)
        for pdeg, half_x in ((30.0, 49.7), (-15.0, 22.5)):
            bar_ry = _pitch_deg_to_px_scalar(pdeg, pitch_knots, px_per_deg, pitch_pos_knots, pitch_neg_knots) - pitch_offset_px
            if ct is not None and cb is not None and (bar_ry > ct - 0.5 or bar_ry < -cb + 0.5):
                continue
            for side_x in (-half_x, half_x):
                lpx_p = side_x * c + bar_ry * s
                lpy_p = -side_x * s + bar_ry * c
                sx = (w - 1) * 0.5 + pivot_offset_x + lpx_p
                sy = (h - 1) * 0.5 + pivot_offset_y - lpy_p
                eq_layer.alpha_composite(eq_rot, (int(round(sx - eq_rot.width * 0.5)), int(round(sy - eq_rot.height * 0.5))))
        el_arr = np.asarray(eq_layer, dtype=np.float32)
        el_arr[..., 3] *= mask_alpha
        adi_img.alpha_composite(Image.fromarray(np.clip(np.round(el_arr), 0, 255).astype(np.uint8), mode="RGBA"))

    return adi_img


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


def _sample_repeat_u_strip(
    tex_arr: np.ndarray,
    center_u: float,
    span_u: float,
    out_w: int,
    out_h: int,
) -> Image.Image:
    th, tw, _ = tex_arr.shape
    arr_f = tex_arr.astype(np.float32)
    u_lin = np.mod(center_u + np.linspace(-0.5, 0.5, out_w, dtype=np.float32) * span_u, 1.0)
    fx = u_lin * tw
    x0 = np.floor(fx).astype(np.int32) % tw
    x1 = (x0 + 1) % tw
    wx = (fx - np.floor(fx))[None, :, None]

    fy = np.linspace(0.0, th - 1.001, out_h, dtype=np.float32)
    y0 = np.floor(fy).astype(np.int32)
    y1 = np.minimum(y0 + 1, th - 1)
    wy = (fy - np.floor(fy))[:, None, None]

    c00 = arr_f[y0[:, None], x0[None, :]]
    c10 = arr_f[y0[:, None], x1[None, :]]
    c01 = arr_f[y1[:, None], x0[None, :]]
    c11 = arr_f[y1[:, None], x1[None, :]]

    a00 = c00[..., 3:4] / 255.0
    a10 = c10[..., 3:4] / 255.0
    a01 = c01[..., 3:4] / 255.0
    a11 = c11[..., 3:4] / 255.0

    rgb_pm = (c00[..., :3] * a00 * (1.0 - wx) + c10[..., :3] * a10 * wx) * (1.0 - wy) + (
        c01[..., :3] * a01 * (1.0 - wx) + c11[..., :3] * a11 * wx
    ) * wy
    alpha = (c00[..., 3:4] * (1.0 - wx) + c10[..., 3:4] * wx) * (1.0 - wy) + (
        c01[..., 3:4] * (1.0 - wx) + c11[..., 3:4] * wx
    ) * wy

    out = np.zeros((out_h, out_w, 4), dtype=np.uint8)
    mask = alpha[..., 0] > 1.0
    out_rgb = np.zeros_like(rgb_pm)
    out_rgb[mask] = np.clip(rgb_pm[mask] / (alpha[mask] / 255.0), 0.0, 255.0)
    out[..., :3] = np.round(out_rgb).astype(np.uint8)
    out[..., 3] = np.clip(np.round(alpha[..., 0]), 0, 255).astype(np.uint8)
    return Image.fromarray(out, mode="RGBA")


def _tint_rgba(img: Image.Image, rgb: tuple[int, int, int]) -> Image.Image:
    arr = np.asarray(img, dtype=np.float32).copy()
    arr[..., 0] = arr[..., 0] * (rgb[0] / 255.0)
    arr[..., 1] = arr[..., 1] * (rgb[1] / 255.0)
    arr[..., 2] = arr[..., 2] * (rgb[2] / 255.0)
    return Image.fromarray(np.clip(np.round(arr), 0, 255).astype(np.uint8), mode="RGBA")


def _vsi_fpm_to_y(fpm: float) -> float:
    af = abs(fpm)
    sign = 1.0 if fpm >= 0.0 else -1.0
    pts = [
        (0.0, 0.0),
        (500.0, 44.0),
        (1000.0, 87.67),
        (1500.0, 104.0),
        (2000.0, 120.33),
        (4000.0, 136.67),
        (6000.0, 152.67),
    ]
    if af >= 6000.0:
        off = 152.67
    else:
        off = 0.0
        for i in range(len(pts) - 1):
            f0, y0 = pts[i]
            f1, y1 = pts[i + 1]
            if f0 <= af <= f1:
                t = (af - f0) / max(1e-6, f1 - f0)
                off = y0 + t * (y1 - y0)
                break
    return 260.33 - sign * off


def _vsi_trapezoid_right_x(y: float) -> float:
    if y < 96.67 or y > 424.0:
        return 488.67
    if y < 142.67:
        t = (y - 96.67) / (142.67 - 96.67)
        return 488.67 + t * (502.0 - 488.67)
    if y > 378.0:
        t = (y - 378.0) / (424.0 - 378.0)
        return 502.0 + t * (488.67 - 502.0)
    return 502.0


def compose_pfd_scenario(
    state: dict,
    spec: dict,
    textures: dict[str, Image.Image],
    sprites_by_name: dict[str, dict],
    metrics: dict,
    font_dir: Path | None = None,
) -> Image.Image:
    cw = int(spec["canvas"]["width"])
    ch = int(spec["canvas"]["height"])
    pal = spec["palette"]
    layout = spec["layout"]

    canvas = Image.new("RGBA", (cw, ch), (0, 0, 0, 255))
    draw = ImageDraw.Draw(canvas)

    white = parse_hex_color(pal["white"])
    green = parse_hex_color(pal["green"])
    cyan = parse_hex_color(pal["cyan"])
    yellow = parse_hex_color(pal["yellow"])
    amber = parse_hex_color(pal["amber"])
    red = parse_hex_color(pal["red"])
    magenta = parse_hex_color(pal["magenta"])
    tape_bg = parse_hex_color(pal["tapeBg"])

    if state.get("selftest"):
        f_st = load_font("mono", 21, font_dir=font_dir)
        draw.text((256, 248), "SELF TEST IN PROGRESS", font=f_st, fill=green, anchor="mm")
        draw.text((256, 279), "(MAX 40 SECONDS)", font=f_st, fill=green, anchor="mm")
        return canvas

    pitch_deg = float(state.get("pitchDeg", 0.0))
    roll_deg = float(state.get("rollDeg", 0.0))
    ias_kt = float(state.get("iasKt", 265.0))
    alt_ft = float(state.get("altFt", 36000.0))
    hdg_deg = float(state.get("hdgDeg", 274.1))
    vs_fpm = float(state.get("vsFpm", 0.0))
    trk_fpa = bool(state.get("trkFpa", False))
    fd_on = bool(state.get("fdOn", True))
    ls_on = bool(state.get("lsOn", False))
    loc_dots = float(state.get("locDots", 0.0))
    gs_dots = float(state.get("gsDots", 0.0))
    mach = state.get("mach")
    baro = state.get("baro")
    baro_val = state.get("baroVal")
    ra_ft = state.get("raFt")
    mda_ft = state.get("mdaFt")
    alt_amber = bool(state.get("altAmber", False)) or (mda_ft is not None and alt_ft <= float(mda_ft))
    alt_below_mda = mda_ft is not None and alt_ft <= float(mda_ft)
    ils_ident = state.get("ilsIdent")
    ils_freq = state.get("ilsFreq")
    target_alt = state.get("targetAlt")
    target_alt_color_key = str(state.get("targetAltColor", "cyan")).lower()
    target_spd = state.get("targetSpd")
    v1_kt = state.get("v1Kt")
    f_speed_kt = state.get("fSpeedKt")
    s_speed_kt = state.get("sSpeedKt")
    fd_pitch_offset_px = float(state.get("fdPitchOffsetPx", 0.0))
    green_dot = state.get("greenDotKt")
    vfe_next = state.get("vfeNextKt")
    vmax_kt = state.get("vmaxKt")
    vls_kt = state.get("vlsKt")
    alpha_prot_kt = state.get("alphaProtKt")
    alpha_max_kt = state.get("alphaMaxKt")
    sidestick = bool(state.get("sidestick", False))
    gnd_ref_ft = state.get("groundRefFt")
    hdg_bug_deg = state.get("hdgBugDeg")
    trk_deg = state.get("trkDeg")
    ils_crs_deg = state.get("ilsCrsDeg")
    fma = state.get("fma", {})

    adi_l = layout["adi"]
    pivot_x = float(adi_l.get("pivotX", adi_l["x"] + adi_l["w"] * 0.5))
    pivot_y = float(adi_l.get("pivotY", adi_l["y"] + adi_l["h"] * 0.5))
    adi_cx = adi_l["x"] + adi_l["w"] * 0.5
    adi_cy = adi_l["y"] + adi_l["h"] * 0.5
    cap_limit_px = float(adi_l["capLimitPx"]) if "capLimitPx" in adi_l else None
    cap_line_px = float(adi_l.get("capLinePx", 1.3))
    ra_rising_start_ft = float(adi_l.get("raRisingStartFt", 189.0))
    ra_px_per_ft = float(adi_l.get("raPxPerFt", 0.538))
    cap_top_px = cap_limit_px
    cap_bottom_px = cap_limit_px
    if cap_limit_px is not None and ra_ft is not None and float(ra_ft) < ra_rising_start_ft:
        cap_bottom_px = min(cap_limit_px, max(0.0, float(ra_ft) * ra_px_per_ft))
    pitch_knots = _extract_pitch_knots(metrics)
    pitch_pos_knots = _extract_knots_prefixed(metrics, "PitchPos")
    pitch_neg_knots = _extract_knots_prefixed(metrics, "PitchNeg")
    hdg_px_per_deg = float(metrics["HdgPxPerDeg"])
    atlas = textures["symbolAtlas"]
    eq_spr = _sprite_from_atlas(atlas, sprites_by_name["sym_pfd_prot_eq_green"]) if "sym_pfd_prot_eq_green" in sprites_by_name else None

    adi_img = _render_adi_barrel(
        w=int(round(adi_l["w"])),
        h=int(round(adi_l["h"])),
        arc_radius=float(adi_l["arcRadius"]),
        pitch_deg=pitch_deg,
        roll_deg=roll_deg,
        pitch_ladder=textures["pitchLadder"],
        pitch_metrics=metrics,
        sky_rgb=parse_hex_color(pal["sky"])[:3],
        gnd_rgb=parse_hex_color(pal["ground"])[:3],
        horizon_px=2.0,
        pivot_offset_x=pivot_x - adi_cx,
        pivot_offset_y=pivot_y - adi_cy,
        ladder_top_clip_px=None,
        pitch_knots=pitch_knots,
        pitch_pos_knots=pitch_pos_knots,
        pitch_neg_knots=pitch_neg_knots,
        cap_limit_px=cap_limit_px,
        cap_top_px=cap_top_px,
        cap_bottom_px=cap_bottom_px,
        cap_line_px=cap_line_px,
        prot_eq_sprite=eq_spr,
        hdg_deg=hdg_deg,
        hdg_px_per_deg=hdg_px_per_deg,
    )
    _alpha_composite_into(canvas, adi_img, adi_l["x"], adi_l["y"])

    if "sym_pfd_roll_scale" in sprites_by_name:
        rs = _sprite_from_atlas(atlas, sprites_by_name["sym_pfd_roll_scale"])
        _alpha_composite_into(canvas, rs, pivot_x - rs.width * 0.5, adi_l["y"] - 15.33)

    if "sym_pfd_roll_index" in sprites_by_name:
        ri = _sprite_from_atlas(atlas, sprites_by_name["sym_pfd_roll_index"])
        slip = _sprite_from_atlas(atlas, sprites_by_name["sym_pfd_slip_trapezoid"]) if "sym_pfd_slip_trapezoid" in sprites_by_name else None
        ri_top = adi_l["y"] + 2.5
        slip_gap = 1.0
        if abs(roll_deg) > 0.01:
            rad = math.radians(roll_deg)
            dist = pivot_y - (ri_top + ri.height * 0.5)
            ri_rot = ri.rotate(-roll_deg, resample=Image.Resampling.BICUBIC, expand=True)
            _alpha_composite_into(canvas, ri_rot, pivot_x + math.sin(rad) * dist - ri_rot.width * 0.5, pivot_y - math.cos(rad) * dist - ri_rot.height * 0.5)
            if slip is not None:
                sdist = pivot_y - (ri_top + ri.height + slip_gap + slip.height * 0.5)
                slip_rot = slip.rotate(-roll_deg, resample=Image.Resampling.BICUBIC, expand=True)
                _alpha_composite_into(canvas, slip_rot, pivot_x + math.sin(rad) * sdist - slip_rot.width * 0.5, pivot_y - math.cos(rad) * sdist - slip_rot.height * 0.5)
        else:
            _alpha_composite_into(canvas, ri, pivot_x - ri.width * 0.5, ri_top)
            if slip is not None:
                _alpha_composite_into(canvas, slip, pivot_x - slip.width * 0.5, ri_top + ri.height + slip_gap)

    if eq_spr is not None:
        for sign in (-1.0, 1.0):
            rad = math.radians(sign * 67.0)
            ex = pivot_x + math.sin(rad) * 135.5
            ey = pivot_y - math.cos(rad) * 135.5
            eq_rot = eq_spr.rotate(sign * 23.0, resample=Image.Resampling.BICUBIC, expand=True)
            _alpha_composite_into(canvas, eq_rot, ex - eq_rot.width * 0.5, ey - eq_rot.height * 0.5)

    if sidestick and "sym_pfd_sidestick_corner" in sprites_by_name:
        sc = _sprite_from_atlas(atlas, sprites_by_name["sym_pfd_sidestick_corner"])
        sb = layout.get("sidestickCornerBox", {"x": 126.67, "y": 186.0, "w": 191.33, "h": 149.33})
        _alpha_composite_into(canvas, sc, sb["x"], sb["y"])
        _alpha_composite_into(canvas, sc.rotate(-90), sb["x"] + sb["w"] - sc.width, sb["y"])
        _alpha_composite_into(canvas, sc.rotate(90), sb["x"], sb["y"] + sb["h"] - sc.height)
        _alpha_composite_into(canvas, sc.rotate(180), sb["x"] + sb["w"] - sc.width, sb["y"] + sb["h"] - sc.height)
        if "sym_pfd_sidestick_cross" in sprites_by_name:
            scross = _sprite_from_atlas(atlas, sprites_by_name["sym_pfd_sidestick_cross"])
            _alpha_composite_into(canvas, scross, pivot_x - scross.width * 0.5, pivot_y - scross.height * 0.5)

    if "sym_pfd_aircraft_center_bg" in sprites_by_name:
        cbg = _sprite_from_atlas(atlas, sprites_by_name["sym_pfd_aircraft_center_bg"])
        _alpha_composite_into(canvas, cbg, pivot_x - cbg.width * 0.5, pivot_y - cbg.height * 0.5)

    if fd_on and not trk_fpa:
        if "sym_pfd_fd_bar_h" in sprites_by_name:
            fdh = _sprite_from_atlas(atlas, sprites_by_name["sym_pfd_fd_bar_h"])
            _alpha_composite_into(canvas, fdh, pivot_x - fdh.width * 0.5, pivot_y - fdh.height * 0.5 + fd_pitch_offset_px)
        if "sym_pfd_fd_bar_v" in sprites_by_name:
            fdv = _sprite_from_atlas(atlas, sprites_by_name["sym_pfd_fd_bar_v"])
            _alpha_composite_into(canvas, fdv, pivot_x - fdv.width * 0.5, pivot_y - fdv.height * 0.5)

    if "sym_pfd_aircraft_wings" in sprites_by_name:
        wings = _sprite_from_atlas(atlas, sprites_by_name["sym_pfd_aircraft_wings"])
        _alpha_composite_into(canvas, wings, pivot_x - wings.width * 0.5, pivot_y - 6.5)
    elif "sym_pfd_aircraft_fixed" in sprites_by_name:
        ac = _sprite_from_atlas(atlas, sprites_by_name["sym_pfd_aircraft_fixed"])
        _alpha_composite_into(canvas, ac, pivot_x - ac.width * 0.5, pivot_y - 6.5)

    if "sym_pfd_aircraft_center_frame" in sprites_by_name:
        cf = _sprite_from_atlas(atlas, sprites_by_name["sym_pfd_aircraft_center_frame"])
        _alpha_composite_into(canvas, cf, pivot_x - cf.width * 0.5, pivot_y - cf.height * 0.5)

    if trk_fpa:
        if "sym_pfd_fpv_bird" in sprites_by_name:
            bird = _sprite_from_atlas(atlas, sprites_by_name["sym_pfd_fpv_bird"])
            _alpha_composite_into(canvas, bird, pivot_x - bird.width * 0.5 + 10, pivot_y - bird.height * 0.5 + 24)
        if fd_on and "sym_pfd_fpd_circle" in sprites_by_name:
            fpd = _sprite_from_atlas(atlas, sprites_by_name["sym_pfd_fpd_circle"])
            _alpha_composite_into(canvas, fpd, pivot_x - fpd.width * 0.5 + 10, pivot_y - fpd.height * 0.5 + 44)

    if ra_ft is not None:
        ra_col = green if float(ra_ft) >= 400 else amber
        f_ra = load_font("regular", 20, font_dir=font_dir)
        ra_txt = str(int(round(float(ra_ft))))
        if abs(roll_deg) > 0.05:
            ra_layer = Image.new("RGBA", (120, 40), (0, 0, 0, 0))
            ImageDraw.Draw(ra_layer).text((60, 20), ra_txt, font=f_ra, fill=ra_col, anchor="mm")
            ra_rot = ra_layer.rotate(-roll_deg, resample=Image.Resampling.BICUBIC, expand=True)
            dist = (adi_l["y"] + adi_l["h"] - 18.0) - pivot_y
            rad = math.radians(roll_deg)
            rx_ra = pivot_x - math.sin(rad) * dist
            ry_ra = pivot_y + math.cos(rad) * dist
            _alpha_composite_into(canvas, ra_rot, rx_ra - ra_rot.width * 0.5, ry_ra - ra_rot.height * 0.5)
        else:
            draw.text((pivot_x, adi_l["y"] + adi_l["h"] - 18), ra_txt, font=f_ra, fill=ra_col, anchor="mm")

    spd_l = layout["speedTape"]
    spd_bg_x0 = int(round(spd_l["x"]))
    spd_bg_y0 = int(round(spd_l["y"]))
    spd_bg_h = int(round(spd_l["h"]))
    spd_border_x = int(round(spd_l.get("rightBorderLineX", spd_l["x"] + spd_l["w"])))
    draw.rectangle([spd_bg_x0, spd_bg_y0, spd_border_x, spd_bg_y0 + spd_bg_h], fill=tape_bg)

    st_arr = np.asarray(textures["speedTape"], dtype=np.uint8)
    st_h, st_w, _ = st_arr.shape
    spd_mid_y = spd_l["y"] + spd_l["h"] * 0.5
    v_center = float(metrics["SpdUvAtMin"]) + (ias_kt - float(metrics["SpdMinKt"])) * float(metrics["SpdUvPerKt"])
    v_center += (pivot_y - spd_mid_y) / float(st_h)
    v_span = float(spd_l["h"]) / float(st_h)
    v_lin = v_center + np.linspace(0.5, -0.5, spd_bg_h, dtype=np.float32) * v_span
    sy = np.clip(np.round((1.0 - v_lin) * (st_h - 1)).astype(np.int32), 0, st_h - 1)
    in_b = (v_lin >= 0.0) & (v_lin <= 1.0)
    vis_w = min(st_w, spd_border_x - spd_bg_x0)
    slice_arr = st_arr[sy, st_w - vis_w : st_w].copy()
    slice_arr[~in_b, 3] = 0
    _alpha_composite_into(canvas, Image.fromarray(slice_arr, mode="RGBA"), spd_border_x - vis_w, spd_bg_y0)

    draw.line([(spd_border_x, spd_bg_y0), (spd_border_x, spd_bg_y0 + spd_bg_h)], fill=white, width=2)
    draw.line([(spd_bg_x0, spd_bg_y0), (spd_border_x + 16, spd_bg_y0)], fill=white, width=2)
    draw.line([(spd_bg_x0, spd_bg_y0 + spd_bg_h), (spd_border_x + 16, spd_bg_y0 + spd_bg_h)], fill=white, width=2)

    spd_px_per_kt = float(metrics["SpdUvPerKt"]) * float(metrics["SpdTexHeight"])

    def _spd_y(kt: float) -> float:
        return pivot_y - (kt - ias_kt) * spd_px_per_kt

    strip_x0 = spd_border_x + 1
    strip_x1 = spd_border_x + 10
    if vmax_kt is not None:
        vy = _spd_y(float(vmax_kt))
        if vy > spd_bg_y0:
            y_end = min(spd_bg_y0 + spd_bg_h, vy)
            draw.rectangle([strip_x0, spd_bg_y0 + 1, strip_x1, y_end], fill=red)
            for by in range(spd_bg_y0 + 4, int(y_end), 12):
                draw.rectangle([strip_x0, by, strip_x1, min(int(y_end), by + 5)], fill=(0, 0, 0, 255))
    if vls_kt is not None:
        ly = _spd_y(float(vls_kt))
        ap_y = _spd_y(float(alpha_prot_kt)) if alpha_prot_kt is not None else spd_bg_y0 + spd_bg_h
        if ly < spd_bg_y0 + spd_bg_h:
            draw.line([(strip_x0 + 4, max(spd_bg_y0, ly)), (strip_x0 + 4, min(spd_bg_y0 + spd_bg_h, ap_y))], fill=amber, width=3)
    if alpha_prot_kt is not None:
        ay0 = max(spd_bg_y0, _spd_y(float(alpha_prot_kt)))
        ay1 = min(spd_bg_y0 + spd_bg_h, _spd_y(float(alpha_max_kt)) if alpha_max_kt is not None else spd_bg_y0 + spd_bg_h)
        if ay1 > ay0:
            draw.rectangle([strip_x0, ay0, strip_x1, ay1], fill=amber)
            for by in range(int(ay0) + 2, int(ay1), 8):
                draw.rectangle([strip_x0, by, strip_x1, min(int(ay1), by + 3)], fill=(0, 0, 0, 255))
    if alpha_max_kt is not None:
        my0 = max(spd_bg_y0, _spd_y(float(alpha_max_kt)))
        if my0 < spd_bg_y0 + spd_bg_h:
            draw.rectangle([strip_x0, my0, strip_x1, spd_bg_y0 + spd_bg_h - 1], fill=red)

    if green_dot is not None and "sym_pfd_spd_greendot" in sprites_by_name:
        gd = _sprite_from_atlas(atlas, sprites_by_name["sym_pfd_spd_greendot"])
        gy = _spd_y(float(green_dot))
        if spd_bg_y0 <= gy <= spd_bg_y0 + spd_bg_h:
            _alpha_composite_into(canvas, gd, spd_border_x + 1 - gd.width * 0.5, gy - gd.height * 0.5)

    if vfe_next is not None and "sym_pfd_spd_vfe_next" in sprites_by_name:
        vf = _sprite_from_atlas(atlas, sprites_by_name["sym_pfd_spd_vfe_next"])
        vy = _spd_y(float(vfe_next))
        if spd_bg_y0 <= vy <= spd_bg_y0 + spd_bg_h:
            _alpha_composite_into(canvas, vf, spd_border_x - vf.width, vy - vf.height * 0.5)

    f_fs = load_font("regular", 20, font_dir=font_dir)
    for char_kt, char_lbl in ((f_speed_kt, "F"), (s_speed_kt, "S")):
        if char_kt is not None:
            cy_c = _spd_y(float(char_kt))
            if spd_bg_y0 <= cy_c <= spd_bg_y0 + spd_bg_h:
                draw.line([(spd_border_x + 1, cy_c), (spd_border_x + 12, cy_c)], fill=green, width=2)
                draw.text((spd_border_x + 15, cy_c), char_lbl, font=f_fs, fill=green, anchor="lm")

    if target_spd is not None:
        ty = _spd_y(float(target_spd))
        if spd_bg_y0 <= ty <= spd_bg_y0 + spd_bg_h and "sym_pfd_spd_target_cyan" in sprites_by_name:
            st_spr = _sprite_from_atlas(atlas, sprites_by_name["sym_pfd_spd_target_cyan"])
            _alpha_composite_into(canvas, st_spr, spd_border_x, ty - st_spr.height * 0.5)

    if "sym_pfd_spd_ref" in sprites_by_name:
        sr = _sprite_from_atlas(atlas, sprites_by_name["sym_pfd_spd_ref"])
        _alpha_composite_into(canvas, sr, 0, pivot_y - sr.height * 0.5)

    if v1_kt is not None:
        f_v1 = load_font("regular", 12, font_dir=font_dir)
        draw.text((spd_border_x + 19, spd_bg_y0 + 11.5), str(int(round(float(v1_kt)))), font=f_v1, fill=cyan, anchor="mm")

    if target_spd is not None:
        ty = _spd_y(float(target_spd))
        f_sp_ov = load_font("regular", 16, font_dir=font_dir)
        if ty < spd_bg_y0:
            ov = layout.get("speedOverflowTop", {"x": 51.33, "y": 106.67, "w": 24.0, "h": 11.33})
            draw.text((ov["x"] + ov["w"] * 0.5, ov["y"] + ov["h"] * 0.5), f"{int(round(float(target_spd))):03d}", font=f_sp_ov, fill=cyan, anchor="mm")
        elif ty > spd_bg_y0 + spd_bg_h:
            ov = layout.get("speedOverflowBottom", {"x": 50.67, "y": 402.67, "w": 24.67, "h": 11.33})
            draw.text((ov["x"] + ov["w"] * 0.5, ov["y"] + ov["h"] * 0.5), f"{int(round(float(target_spd))):03d}", font=f_sp_ov, fill=cyan, anchor="mm")

    if mach is not None:
        f_m = load_font("regular", 21, font_dir=font_dir)
        draw.text((22, 434), f".{int(round(float(mach) * 1000)):03d}", font=f_m, fill=green, anchor="lm")

    alt_l = layout["altTape"]
    alt_x0 = int(round(alt_l["x"]))
    alt_y0 = int(round(alt_l["y"]))
    alt_h = int(round(alt_l["h"]))
    alt_border_x = int(round(alt_l.get("rightBorderLineX", alt_l["x"] + alt_l["w"])))
    draw.rectangle([alt_x0, alt_y0, alt_border_x, alt_y0 + alt_h], fill=tape_bg)

    drum_arr = np.asarray(textures["altTapeDrum"], dtype=np.uint8)
    px_per_100 = float(metrics["AltPxPer100Ft"])
    px_per_ft = px_per_100 / 100.0
    if alt_below_mda:
        draw.rectangle([alt_x0, int(round(pivot_y + 14.0)), alt_border_x, alt_y0 + alt_h], fill=parse_hex_color(pal["ground"]))

    alt_mid_y = alt_y0 + alt_h * 0.5
    alt_offset_rep = (pivot_y - alt_mid_y) / (5.0 * px_per_100)
    alt_phase = (alt_ft / float(metrics["AltFeetPerRepeat"])) + alt_offset_rep
    vis_rep = float(alt_h) / (5.0 * px_per_100)
    strip0_w = int(round((metrics["AltStrip0MaxU"] - metrics["AltStrip0MinU"]) * metrics["AltTexWidth"]))
    tick_img = _sample_repeat_v_strip(
        drum_arr,
        float(metrics["AltStrip0MinU"]),
        float(metrics["AltStrip0MaxU"]),
        alt_phase,
        vis_rep,
        strip0_w,
        alt_h,
    )
    _alpha_composite_into(canvas, tick_img, alt_border_x - strip0_w, alt_y0)

    draw.line([(alt_border_x, alt_y0), (alt_border_x, alt_y0 + alt_h)], fill=white, width=2)
    draw.line([(alt_x0, alt_y0), (alt_border_x + 15, alt_y0)], fill=white, width=2)
    draw.line([(alt_x0, alt_y0 + alt_h), (alt_border_x + 15, alt_y0 + alt_h)], fill=white, width=2)

    alt_lbl_font = load_font("mono", 17, font_dir=font_dir)
    chev = _sprite_from_atlas(atlas, sprites_by_name["sym_pfd_alt_500_chevron"]) if "sym_pfd_alt_500_chevron" in sprites_by_name else None
    base_500 = int(math.floor(alt_ft / 500.0)) * 500
    for off in range(-3, 4):
        val = base_500 + off * 500
        ly = pivot_y - (val - alt_ft) * px_per_ft
        if alt_y0 + 10 <= ly <= alt_y0 + alt_h - 10:
            lbl = f"{abs(val) // 100:03d}"
            draw.text((alt_border_x - 9, ly), lbl, font=alt_lbl_font, fill=white, anchor="rm")
            if chev is not None:
                _alpha_composite_into(canvas, chev, alt_x0 - 7, ly - chev.height * 0.5)

    if "sym_pfd_alt_ref_bar" in sprites_by_name:
        rbar = _sprite_from_atlas(atlas, sprites_by_name["sym_pfd_alt_ref_bar"])
        _alpha_composite_into(canvas, rbar, 342.5, pivot_y - rbar.height * 0.5)
    if "sym_pfd_alt_center_caret" in sprites_by_name:
        caret = _sprite_from_atlas(atlas, sprites_by_name["sym_pfd_alt_center_caret"])
        _alpha_composite_into(canvas, caret, alt_x0 - 7, pivot_y - caret.height * 0.5)

    alt_digit_col = amber if alt_amber else green
    bx = alt_x0 - 1
    by = pivot_y - 24.0
    if "sym_pfd_alt_box_bg" in sprites_by_name:
        abg = _sprite_from_atlas(atlas, sprites_by_name["sym_pfd_alt_box_bg"])
        _alpha_composite_into(canvas, abg, bx, by)

    if gnd_ref_ft is not None:
        gy = pivot_y - (float(gnd_ref_ft) - alt_ft) * px_per_ft
        if gy < alt_y0 + alt_h:
            draw.rectangle([alt_border_x + 2, max(alt_y0, gy), alt_border_x + 10, alt_y0 + alt_h], fill=red)

    big_font = load_font("mono", 18, font_dir=font_dir)
    hi_val = int(math.floor(abs(alt_ft) / 100.0)) % 1000
    draw.text((bx + 39, pivot_y), f"{hi_val:d}", font=big_font, fill=alt_digit_col, anchor="rm")
    drum_phase = (alt_ft % 100.0) / 100.0
    drum_img = _sample_repeat_v_strip(
        drum_arr,
        float(metrics["AltDrum20MinU"]),
        float(metrics["AltDrum20MaxU"]),
        drum_phase,
        0.56,
        26,
        42,
    )
    drum_tinted = _tint_rgba(drum_img, alt_digit_col[:3])
    _alpha_composite_into(canvas, drum_tinted, bx + 43, by + 3)

    if "sym_pfd_alt_box_yellow" in sprites_by_name:
        abox = _sprite_from_atlas(atlas, sprites_by_name["sym_pfd_alt_box_yellow"])
        _alpha_composite_into(canvas, abox, bx, by)

    if target_alt is not None:
        ta_str = target_alt if isinstance(target_alt, str) else str(int(round(float(target_alt))))
        ta_col = parse_hex_color(pal.get(target_alt_color_key, pal["cyan"]))
        if ta_str.startswith("FL"):
            fl_rest = ta_str[2:].strip()
            f_fl = load_font("regular", 15, font_dir=font_dir)
            f_fl_num = load_font("regular", 19, font_dir=font_dir)
            total_w = f_fl.getlength("FL") + 5.0 + f_fl_num.getlength(fl_rest)
            x_start = alt_x0 + 28.0 - total_w * 0.5
            y_base = alt_y0 - 2.5
            draw.text((x_start, y_base), "FL", font=f_fl, fill=ta_col, anchor="lb")
            draw.text((x_start + f_fl.getlength("FL") + 5.0, y_base), fl_rest, font=f_fl_num, fill=ta_col, anchor="lb")
        else:
            f_ta = load_font("regular", 19, font_dir=font_dir)
            draw.text((alt_x0 + 28, alt_y0 - 9), ta_str, font=f_ta, fill=ta_col, anchor="mm")

    if baro is not None:
        f_baro = load_font("regular", 18, font_dir=font_dir)
        if str(baro) == "STD":
            draw.rectangle([402, 424, 446, 448], outline=yellow, width=2)
            draw.text((424, 436), "STD", font=f_baro, fill=cyan, anchor="mm")
        else:
            qnh_y = float(layout.get("baroQnhBox", {}).get("y", 424.0)) + float(layout.get("baroQnhBox", {}).get("h", 28.0)) * 0.5
            draw.text((398, qnh_y), str(baro), font=f_baro, fill=white, anchor="mm")
            if baro_val is not None:
                draw.text((454, qnh_y), str(baro_val), font=f_baro, fill=cyan, anchor="mm")

    hdg_l = layout["headingTape"]
    hx0 = int(round(hdg_l["x"]))
    hy0 = int(round(hdg_l["y"]))
    hw = int(round(hdg_l["w"]))
    hh = int(round(hdg_l["h"]))
    hdg_grey_h = hh - 3

    hdg_px_per_deg = float(metrics["HdgPxPerDeg"])
    hdg_cx = pivot_x

    def _hdg_dx(target: float) -> float:
        d = (target - hdg_deg + 540.0) % 360.0 - 180.0
        return d * hdg_px_per_deg

    if hdg_bug_deg is not None and "sym_pfd_hdg_bug_cyan" in sprites_by_name:
        bug = _sprite_from_atlas(atlas, sprites_by_name["sym_pfd_hdg_bug_cyan"])
        dx = _hdg_dx(float(hdg_bug_deg))
        if abs(dx) <= hw * 0.52:
            _alpha_composite_into(canvas, bug, hdg_cx + dx - bug.width * 0.5, hy0 - 20)

    draw.rectangle([hx0, hy0, hx0 + hw, hy0 + hdg_grey_h], fill=tape_bg)

    hdg_arr = np.asarray(textures["headingTape"], dtype=np.uint8)
    center_u = (hdg_deg % 360.0) / 360.0
    span_u = float(metrics["HdgVisibleSpanU"])
    hdg_strip = _sample_repeat_u_strip(hdg_arr, center_u, span_u, hw, hdg_grey_h)
    _alpha_composite_into(canvas, hdg_strip, hx0, hy0)
    draw.line([(hx0, hy0), (hx0, hy0 + hh)], fill=white, width=2)
    draw.line([(hx0 + hw, hy0), (hx0 + hw, hy0 + hh)], fill=white, width=2)

    if ils_crs_deg is not None and "sym_pfd_hdg_ils_dagger" in sprites_by_name:
        dg = _sprite_from_atlas(atlas, sprites_by_name["sym_pfd_hdg_ils_dagger"])
        dx = _hdg_dx(float(ils_crs_deg))
        if abs(dx) <= hw * 0.52:
            _alpha_composite_into(canvas, dg, hdg_cx + dx - dg.width * 0.5, hy0)

    if "sym_pfd_hdg_lubber" in sprites_by_name:
        lub = _sprite_from_atlas(atlas, sprites_by_name["sym_pfd_hdg_lubber"])
        _alpha_composite_into(canvas, lub, hdg_cx - lub.width * 0.5, hy0 - 20)

    if trk_deg is not None and "sym_pfd_hdg_track_diamond" in sprites_by_name:
        td = _sprite_from_atlas(atlas, sprites_by_name["sym_pfd_hdg_track_diamond"])
        dx = _hdg_dx(float(trk_deg))
        if abs(dx) <= hw * 0.52:
            _alpha_composite_into(canvas, td, hdg_cx + dx - td.width * 0.5, hy0 - 2)

    if "sym_pfd_vsi_bg" in sprites_by_name:
        vsi_bg = _sprite_from_atlas(atlas, sprites_by_name["sym_pfd_vsi_bg"])
        vl = layout.get("vsiBg", {"x": 472.0, "y": 96.67})
        _alpha_composite_into(canvas, vsi_bg, vl["x"], vl["y"])

    vs_pivot_x = 528.72
    vs_pivot_y = 260.33
    vs_tip_y = _vsi_fpm_to_y(vs_fpm)
    vs_col = amber if abs(vs_fpm) >= 6000 else green
    x_tip = 485.0
    x_end = 510.0
    if abs(vs_fpm) < 1.0:
        y_end = 260.33
    else:
        slope = (vs_pivot_y - vs_tip_y) / (vs_pivot_x - x_tip)
        y_end = vs_tip_y + slope * (x_end - x_tip)

    vss = 4
    vsi_box = (472, 96, 512, 426)
    vw, vh = vsi_box[2] - vsi_box[0], vsi_box[3] - vsi_box[1]
    vsi_hi = Image.new("RGBA", (vw * vss, vh * vss), (0, 0, 0, 0))
    vd = ImageDraw.Draw(vsi_hi)
    p0 = ((x_tip - vsi_box[0]) * vss, (vs_tip_y - vsi_box[1]) * vss)
    p1 = ((x_end - vsi_box[0]) * vss, (y_end - vsi_box[1]) * vss)
    vd.line([p0, p1], fill=(0, 0, 0, 120), width=int(round(5.4 * vss)))
    vd.line([p0, p1], fill=vs_col, width=int(round(3.6 * vss)))
    vsi_needle = vsi_hi.resize((vw, vh), Image.Resampling.LANCZOS)
    _alpha_composite_into(canvas, vsi_needle, vsi_box[0], vsi_box[1])

    if abs(vs_fpm) >= 200:
        f_vs = load_font("regular", 13, font_dir=font_dir)
        val_txt = f"{int(round(abs(vs_fpm) / 100.0)):02d}"
        by = vs_tip_y + (-10 if vs_fpm >= 0 else 10)
        draw.rectangle([485, by - 6, 507, by + 6], fill=(0, 0, 0, 255))
        draw.text((496, by), val_txt, font=f_vs, fill=vs_col, anchor="mm")

    if ls_on:
        if "sym_pfd_ls_loc_scale" in sprites_by_name:
            loc_s = _sprite_from_atlas(atlas, sprites_by_name["sym_pfd_ls_loc_scale"])
            lx = pivot_x - loc_s.width * 0.5
            ly = 411.0
            _alpha_composite_into(canvas, loc_s, lx, ly)
            dia_k = "sym_pfd_ls_diamond_loc_half" if abs(loc_dots) >= 2.0 else "sym_pfd_ls_diamond_loc"
            if dia_k in sprites_by_name:
                dia = _sprite_from_atlas(atlas, sprites_by_name[dia_k])
                dx = pivot_x + max(-2.0, min(2.0, loc_dots)) * 48.68 - dia.width * 0.5
                dy = ly + loc_s.height * 0.5 - dia.height * 0.5
                _alpha_composite_into(canvas, dia, dx, dy)
            if "sym_pfd_ls_loc_center_tick" in sprites_by_name:
                ct = _sprite_from_atlas(atlas, sprites_by_name["sym_pfd_ls_loc_center_tick"])
                _alpha_composite_into(canvas, ct, pivot_x - ct.width * 0.5, ly + loc_s.height * 0.5 - ct.height * 0.5)
        if "sym_pfd_ls_gs_scale" in sprites_by_name:
            gs_s = _sprite_from_atlas(atlas, sprites_by_name["sym_pfd_ls_gs_scale"])
            gx = 353.5 - gs_s.width * 0.5
            gy = pivot_y - gs_s.height * 0.5
            _alpha_composite_into(canvas, gs_s, gx, gy)
            dia_k = "sym_pfd_ls_diamond_gs_half" if abs(gs_dots) >= 2.0 else "sym_pfd_ls_diamond_gs"
            if dia_k in sprites_by_name:
                dia = _sprite_from_atlas(atlas, sprites_by_name[dia_k])
                dx = 353.5 - dia.width * 0.5
                dy = pivot_y - max(-2.0, min(2.0, gs_dots)) * 48.75 - dia.height * 0.5
                _alpha_composite_into(canvas, dia, dx, dy)
            if "sym_pfd_ls_gs_center_tick" in sprites_by_name:
                ct = _sprite_from_atlas(atlas, sprites_by_name["sym_pfd_ls_gs_center_tick"])
                _alpha_composite_into(canvas, ct, 356.0 - ct.width * 0.5, pivot_y - ct.height * 0.5)

    if ils_ident and ils_freq:
        f_ils_id = load_font("regular", 21, font_dir=font_dir)
        f_ils_big = load_font("regular", 20, font_dir=font_dir)
        f_ils_sm = load_font("regular", 15, font_dir=font_dir)
        draw.text((5, 462), str(ils_ident), font=f_ils_id, fill=magenta, anchor="lm")
        freq_s = str(ils_freq)
        if "." in freq_s:
            whole, frac = freq_s.split(".", 1)
            draw.text((5, 487), whole, font=f_ils_big, fill=magenta, anchor="lb")
            w_end = 5 + f_ils_big.getlength(whole)
            draw.text((w_end, 487), "." + frac, font=f_ils_sm, fill=magenta, anchor="lb")
        else:
            draw.text((5, 487), freq_s, font=f_ils_big, fill=magenta, anchor="lb")

    for x_div in (106.67, 213.33, 330.33, 431.0):
        draw.line([(x_div, 0), (x_div, 69)], fill=(128, 128, 128, 255), width=2)

    col_bounds = {
        "c1": (8.0, 99.0),
        "c2": (113.0, 206.0),
        "c3": (220.0, 323.0),
        "c4": (334.0, 427.0),
        "c5": (436.0, 504.0),
    }
    row_centers = [15.5, 38.7, 61.5]
    row_heights = [20.5, 20.5, 20.5]
    for col_key, (x0, x1) in col_bounds.items():
        cx_f = (x0 + x1) * 0.5
        rows = fma.get(col_key, [])
        for r_idx, entry in enumerate(rows):
            if not entry:
                continue
            bspan = int(entry.get("boxSpan", entry.get("rowSpan", 1)))
            y_top = row_centers[r_idx] - row_heights[r_idx] * 0.5
            y_bot = row_centers[r_idx + bspan - 1] + row_heights[r_idx + bspan - 1] * 0.5
            cy_f = row_centers[r_idx] + float(entry.get("offsetY", 0.0))
            if entry.get("box"):
                draw.rectangle([x0, y_top, x1, y_bot], outline=white, width=2)
            fsize = int(entry.get("fontSize", 16 if col_key == "c5" else 18))
            f_use = load_font("regular", fsize, font_dir=font_dir)
            if "leftText" in entry or "rightText" in entry:
                lt = entry.get("leftText", "")
                rt = entry.get("rightText", "")
                lc = parse_hex_color(pal.get(entry.get("leftColor", "white"), "#FFFFFF"))
                rc = parse_hex_color(pal.get(entry.get("rightColor", "cyan"), "#00FFFF"))
                if lt:
                    draw.text((x0 + 3, cy_f), lt, font=f_use, fill=lc, anchor="lm")
                if rt:
                    draw.text((x1 - 3, cy_f), rt, font=f_use, fill=rc, anchor="rm")
            else:
                txt = entry.get("text", "")
                col_c = parse_hex_color(pal.get(entry.get("color", "white"), "#FFFFFF"))
                align = str(entry.get("align", "center")).lower()
                if align == "left":
                    pad_l = float(entry.get("padLeft", 3.0))
                    draw.text((x0 + pad_l, cy_f), txt, font=f_use, fill=col_c, anchor="lm")
                elif align == "right":
                    draw.text((x1 - 3, cy_f), txt, font=f_use, fill=col_c, anchor="rm")
                else:
                    draw.text((cx_f, cy_f), txt, font=f_use, fill=col_c, anchor="mm")

    return canvas


def _write_pfd_dark_sheets(
    textures: dict[str, Image.Image],
    qa_out: Path,
) -> list[Path]:
    outputs: list[Path] = []
    dark_bg = (14, 18, 24, 255)

    def _save_dark(img: Image.Image, fname: str, max_w: int | None = None, max_h: int | None = None) -> None:
        show = img
        if max_w is not None and show.width > max_w:
            nh = max(1, int(round(show.height * (max_w / float(show.width)))))
            show = show.resize((max_w, nh), Image.Resampling.LANCZOS)
        if max_h is not None and show.height > max_h:
            nw = max(1, int(round(show.width * (max_h / float(show.height)))))
            show = show.resize((nw, max_h), Image.Resampling.LANCZOS)
        bg = Image.new("RGBA", show.size, dark_bg)
        bg.alpha_composite(show)
        p = qa_out / fname
        bg.convert("RGB").save(p)
        outputs.append(p)

    if "pitchLadder" in textures:
        _save_dark(textures["pitchLadder"], "qa_pitchladder_dark.png", max_h=1024)
    if "speedTape" in textures:
        _save_dark(textures["speedTape"], "qa_speedtape_dark.png", max_h=1024)
    if "altTapeDrum" in textures:
        _save_dark(textures["altTapeDrum"], "qa_altdrum_dark.png")
    if "headingTape" in textures:
        hdg = textures["headingTape"]
        seam_strip = Image.new("RGBA", (1024, hdg.height), (0, 0, 0, 0))
        left_half = hdg.crop((hdg.width - 512, 0, hdg.width, hdg.height))
        right_half = hdg.crop((0, 0, 512, hdg.height))
        seam_strip.alpha_composite(left_half, (0, 0))
        seam_strip.alpha_composite(right_half, (512, 0))
        _save_dark(seam_strip, "qa_headingtape_dark.png")
    if "symbolAtlas" in textures:
        _save_dark(textures["symbolAtlas"], "qa_symbolatlas_dark.png")
    return outputs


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
    is_pfd = str(spec.get("id", "")).lower() == "pfd"
    scenarios = spec.get("qaScenarios", [])
    rois = spec.get("qaRois", [])
    report_entries: list[dict] = []
    for sc in scenarios:
        name = sc["name"]
        if is_pfd:
            comp = compose_pfd_scenario(sc["state"], spec, textures, sprites_by_name, metrics, font_dir=font_dir)
        else:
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
                m = compute_metrics(ref_rgb, comp_rgb, diff_threshold=12)

                sheet = make_three_panel(ref_img, comp, diff_gain=2)
                out_cmp = qa_out / f"qa_compare_{name}.png"
                sheet.save(out_cmp)
                outputs.append(out_cmp)

                roi_metrics: list[dict] = []
                if isinstance(rois, list) and rois:
                    roi_sheet, roi_metrics = make_roi_contact_sheet(ref_img, comp, rois, zoom=2, diff_gain=4)
                    out_roi = qa_out / f"qa_roi_{name}.png"
                    roi_sheet.save(out_roi)
                    outputs.append(out_roi)

                report_entries.append({"name": name, "refFile": str(ref_file), **m, "rois": roi_metrics})
                print(f"[texgen qa] {name:24s} MAE={m['mae']:5.2f}  max={int(m['maxError']):3d}  >12={m['pctOverThreshold']:5.2f}%")

    if report_entries:
        report_path = qa_out / "qa_offline_report.json"
        report_path.write_text(
            json.dumps({"instrument": str(spec.get("instrument", "")), "scenarios": report_entries}, indent=2) + "\n",
            encoding="utf-8",
        )
        outputs.append(report_path)

    if is_pfd:
        outputs.extend(_write_pfd_dark_sheets(textures, qa_out))
    return outputs
