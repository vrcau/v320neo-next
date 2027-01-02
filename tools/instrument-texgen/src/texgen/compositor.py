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

    if "metricAltBox" in layout:
        mb = layout["metricAltBox"]
        mx0, my0 = float(mb["x"]), float(mb["y"])
        mx1, my1 = mx0 + float(mb["w"]), my0 + float(mb["h"])
        yellow = parse_hex_color(pal["yellow"])
        draw.rectangle([mx0, my0, mx1, my1], fill=(0, 0, 0, 255), outline=yellow, width=2)
        m_val = int(round(alt_ft * 0.3048 / 10.0)) * 10
        m_font_num = load_font("mono", 28, font_dir=font_dir)
        m_font_unit = load_font("regular", 28, font_dir=font_dir)
        m_cy = (my0 + my1) * 0.5
        draw.text((mx1 - 38.0, m_cy), str(m_val), font=m_font_num, fill=green, anchor="rm")
        draw.text((mx1 - 19.0, m_cy), "M", font=m_font_unit, fill=cyan, anchor="mm")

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
    metric_alt_on = bool(state.get("metricAltOn", False))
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

    if metric_alt_on:
        mt_l = layout.get("metricAltTop", {"x": 274.0, "y": 105.33, "w": 78.0, "h": 16.0})
        tgt_ft = state.get("targetAltFt")
        if tgt_ft is None and target_alt is not None:
            if isinstance(target_alt, str):
                s_ta = target_alt.strip()
                tgt_ft = float(s_ta[2:].strip()) * 100.0 if s_ta.startswith("FL") else float(s_ta)
            else:
                tgt_ft = float(target_alt)
        if tgt_ft is not None:
            tgt_m = int(round(float(tgt_ft) * 0.3048 / 10.0)) * 10
            ta_col = parse_hex_color(pal.get(target_alt_color_key, pal["cyan"]))
            f_mt = load_font("regular", 14, font_dir=font_dir)
            mt_cy = float(mt_l["y"]) + float(mt_l["h"]) * 0.5
            mt_r = float(mt_l["x"]) + float(mt_l["w"])
            draw.text((mt_r - 19.0, mt_cy), str(tgt_m), font=f_mt, fill=ta_col, anchor="rm")
            draw.text((mt_r - 8.0, mt_cy), "M", font=f_mt, fill=cyan, anchor="mm")

        mb_l = layout.get("metricAltBottomBox", {"x": 375.33, "y": 451.33, "w": 95.33, "h": 24.67})
        mb_x0, mb_y0 = float(mb_l["x"]), float(mb_l["y"])
        mb_x1, mb_y1 = mb_x0 + float(mb_l["w"]), mb_y0 + float(mb_l["h"])
        draw.rectangle([mb_x0, mb_y0, mb_x1, mb_y1], fill=(0, 0, 0, 255), outline=yellow, width=2)
        alt_m = int(round(alt_ft * 0.3048 / 10.0)) * 10
        f_mb = load_font("regular", 16, font_dir=font_dir)
        mb_cy = (mb_y0 + mb_y1) * 0.5
        mb_col = amber if alt_below_mda else green
        draw.text((mb_x1 - 24.0, mb_cy), str(alt_m), font=f_mb, fill=mb_col, anchor="rm")
        draw.text((mb_x1 - 12.0, mb_cy), "M", font=f_mb, fill=cyan, anchor="mm")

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


def _draw_nd_sdf_dashed_circle(
    canvas: Image.Image,
    cx: float,
    cy: float,
    radius: float,
    stroke_px: float,
    color_rgba: tuple[int, int, int, int],
    dash_deg: float = 7.0,
    gap_deg: float = 4.25,
    phase_deg: float = 0.0,
    arc_min_deg: float | None = None,
    arc_max_deg: float | None = None,
) -> None:
    """Render an anti-aliased SDF dashed circle/arc matching the planned Unity shader."""
    w, h = canvas.size
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    dx = xx - cx
    dy = yy - cy
    dist = np.hypot(dx, dy)
    radial_a = np.clip(0.5 - (np.abs(dist - radius) - stroke_px * 0.5), 0.0, 1.0)
    period = dash_deg + gap_deg
    ang = (np.degrees(np.arctan2(dx, -dy)) + 360.0) % 360.0
    ang_signed = np.degrees(np.arctan2(dx, -dy))
    if arc_min_deg is not None and arc_max_deg is not None:
        in_arc = (ang_signed >= arc_min_deg) & (ang_signed <= arc_max_deg)
        p = np.mod(ang_signed - phase_deg, period)
    else:
        in_arc = np.ones_like(ang, dtype=bool)
        p = np.mod(ang - phase_deg, period)
    deg_per_px = 180.0 / (math.pi * max(1.0, radius))
    aa_deg = max(0.25, deg_per_px * 0.75)
    dash_a = np.clip((dash_deg - p) / aa_deg + 0.5, 0.0, 1.0) * np.clip(p / aa_deg + 0.5, 0.0, 1.0)
    alpha = radial_a * dash_a * in_arc.astype(np.float32)
    if not np.any(alpha > 0.002):
        return
    layer = np.zeros((h, w, 4), dtype=np.uint8)
    layer[..., 0] = color_rgba[0]
    layer[..., 1] = color_rgba[1]
    layer[..., 2] = color_rgba[2]
    layer[..., 3] = np.clip(np.round(alpha * color_rgba[3]), 0, 255).astype(np.uint8)
    canvas.alpha_composite(Image.fromarray(layer, mode="RGBA"))


def _paste_rotated_at_polar(
    canvas: Image.Image,
    sprite: Image.Image,
    cx: float,
    cy: float,
    radius: float,
    angle_deg: float,
    extra_rot_deg: float = 0.0,
) -> None:
    """Paste sprite centered at polar (radius, angle_deg CW from up), rotated so its top points outward."""
    rad = math.radians(angle_deg)
    px = cx + math.sin(rad) * radius
    py = cy - math.cos(rad) * radius
    rot = sprite.rotate(-(angle_deg + extra_rot_deg), resample=Image.Resampling.BICUBIC, expand=True)
    _paste_subpixel_center(canvas, rot, px, py)


def _draw_nd_radial_line(
    draw: ImageDraw.ImageDraw,
    cx: float,
    cy: float,
    r0: float,
    r1: float,
    angle_deg: float,
    color_rgba: tuple[int, int, int, int],
    width: int = 2,
) -> None:
    rad = math.radians(angle_deg)
    sin_a, cos_a = math.sin(rad), math.cos(rad)
    draw.line(
        [(cx + sin_a * r0, cy - cos_a * r0), (cx + sin_a * r1, cy - cos_a * r1)],
        fill=color_rgba,
        width=width,
    )


def _draw_nd_bearing_pointer(
    canvas: Image.Image,
    cx: float,
    cy: float,
    rel_deg: float,
    slot: int,
    ntype: str,
    r_inner: float,
    r_outer: float,
    pal_c: dict[str, tuple[int, int, int, int]],
    sprites: dict[str, Image.Image],
    draw_tail: bool = True,
) -> None:
    nt = ntype.upper()
    if nt not in ("VOR", "ADF"):
        return
    overlay = Image.new("RGBA", canvas.size, (0, 0, 0, 0))
    od = ImageDraw.Draw(overlay)
    s = 2
    hi = Image.new("RGBA", (canvas.width * s, canvas.height * s), (0, 0, 0, 0))
    hd = ImageDraw.Draw(hi)
    hcx, hcy = (cx + 0.5) * s, (cy + 0.5) * s

    def line_rad(r0: float, r1: float, deg: float, col: tuple[int, int, int, int], w: float = 1.5, perp: float = 0.0) -> None:
        if r0 > r1:
            r0, r1 = r1, r0
        rad = math.radians(deg)
        ux, uy = math.sin(rad), -math.cos(rad)
        px_v, py_v = math.cos(rad), math.sin(rad)
        hd.line(
            [
                (hcx + ux * r0 * s + px_v * perp * s, hcy + uy * r0 * s + py_v * perp * s),
                (hcx + ux * r1 * s + px_v * perp * s, hcy + uy * r1 * s + py_v * perp * s),
            ],
            fill=col,
            width=max(2, ((int(round(w * s)) + 1) // 2) * 2),
        )

    def poly_rel(pts_rp: list[tuple[float, float]], deg: float, col: tuple[int, int, int, int], w: float = 1.5, closed: bool = True) -> None:
        rad = math.radians(deg)
        ux, uy = math.sin(rad), -math.cos(rad)
        px_v, py_v = math.cos(rad), math.sin(rad)
        pts = [(hcx + ux * r * s + px_v * p * s, hcy + uy * r * s + py_v * p * s) for r, p in pts_rp]
        if closed:
            pts.append(pts[0])
        hd.line(pts, fill=col, width=max(1, int(round(w * s))), joint="curve")

    col = pal_c["white"] if nt == "VOR" else pal_c["green"]
    if r_outer > 200.0:
        # ARC mode (r_inner=245.5, r_outer=327.85): head/tail sit near outer ring, reciprocal tail visible when in view
        if slot == 1 and nt == "VOR":
            line_rad(r_inner, 294.8, rel_deg, col, 1.5)
            poly_rel([(309.8, 0.0), (294.8, -9.5), (294.8, 9.5)], rel_deg, col, 1.5, closed=True)
            line_rad(309.8, r_outer, rel_deg, col, 1.5)
            if draw_tail:
                line_rad(-r_inner, -294.8, rel_deg, col, 1.5)
                poly_rel([(-294.8, 0.0), (-309.8, -9.5), (-309.8, 9.5)], rel_deg, col, 1.5, closed=True)
                line_rad(-309.8, -r_outer, rel_deg, col, 1.5)
        elif slot == 1 and nt == "ADF":
            line_rad(r_inner, r_outer, rel_deg, col, 1.5)
            poly_rel([(293.0, -9.5), (309.5, 0.0), (293.0, 9.5)], rel_deg, col, 1.5, closed=False)
            if draw_tail:
                line_rad(-r_inner, -r_outer, rel_deg, col, 1.5)
                poly_rel([(-309.5, -9.5), (-293.0, 0.0), (-309.5, 9.5)], rel_deg, col, 1.5, closed=False)
        elif slot == 2 and nt == "VOR":
            line_rad(r_inner, 271.0, rel_deg, col, 1.5, perp=-4.8)
            line_rad(r_inner, 271.0, rel_deg, col, 1.5, perp=4.8)
            poly_rel([(286.0, 0.0), (271.0, -9.5), (271.0, 9.5)], rel_deg, col, 1.5, closed=True)
            line_rad(286.0, r_outer, rel_deg, col, 1.5)
            if draw_tail:
                line_rad(-r_inner, -285.0, rel_deg, col, 1.5, perp=-4.8)
                line_rad(-r_inner, -285.0, rel_deg, col, 1.5, perp=4.8)
                poly_rel([(-285.0, -4.8), (-285.0, 4.8)], rel_deg, col, 1.5, closed=False)
                line_rad(-285.0, -r_outer, rel_deg, col, 1.5)
        elif slot == 2 and nt == "ADF":
            poly_rel([(r_inner, -9.4), (265.5, -9.4), (284.5, 0.0), (265.5, 9.4), (r_inner, 9.4)], rel_deg, col, 1.6, closed=False)
            line_rad(284.5, r_outer, rel_deg, col, 1.6)
            if draw_tail:
                poly_rel([(-r_inner, -9.4), (-280.2, -9.4), (-268.8, 0.0), (-280.2, 9.4), (-r_inner, 9.4)], rel_deg, col, 1.6, closed=False)
                line_rad(-268.8, -r_outer, rel_deg, col, 1.6)
    elif slot == 1 and nt == "VOR":
        line_rad(r_inner, 133.0, rel_deg, col, 1.5)
        poly_rel([(147.5, 0.0), (133.0, -9.5), (133.0, 9.5)], rel_deg, col, 1.5, closed=True)
        line_rad(147.5, r_outer, rel_deg, col, 1.5)
        if draw_tail:
            line_rad(-r_inner, -133.5, rel_deg, col, 1.5)
            poly_rel([(-133.5, 0.0), (-149.0, -9.5), (-149.0, 9.5)], rel_deg, col, 1.5, closed=True)
            line_rad(-149.0, -r_outer, rel_deg, col, 1.5)
    elif slot == 1 and nt == "ADF":
        line_rad(r_inner, r_outer, rel_deg, col, 1.5)
        poly_rel([(132.0, -9.5), (149.0, 0.0), (132.0, 9.5)], rel_deg, col, 1.5, closed=False)
        if draw_tail:
            line_rad(-r_inner, -r_outer, rel_deg, col, 1.5)
            poly_rel([(-149.0, -9.5), (-132.0, 0.0), (-149.0, 9.5)], rel_deg, col, 1.5, closed=False)
    elif slot == 2 and nt == "VOR":
        line_rad(r_inner, 106.0, rel_deg, col, 1.5, perp=-4.8)
        line_rad(r_inner, 106.0, rel_deg, col, 1.5, perp=4.8)
        poly_rel([(121.0, 0.0), (106.0, -9.5), (106.0, 9.5)], rel_deg, col, 1.5, closed=True)
        line_rad(121.0, r_outer, rel_deg, col, 1.5)
        if draw_tail:
            line_rad(-r_inner, -122.0, rel_deg, col, 1.5, perp=-4.8)
            line_rad(-r_inner, -122.0, rel_deg, col, 1.5, perp=4.8)
            poly_rel([(-122.0, -4.8), (-122.0, 4.8)], rel_deg, col, 1.5, closed=False)
            line_rad(-122.0, -r_outer, rel_deg, col, 1.5)
    elif slot == 2 and nt == "ADF":
        poly_rel([(r_inner, -9.4), (105.0, -9.4), (121.5, 0.0), (105.0, 9.4), (r_inner, 9.4)], rel_deg, col, 1.6, closed=False)
        line_rad(121.5, r_outer, rel_deg, col, 1.6)
        if draw_tail:
            poly_rel([(-r_inner, -9.4), (-122.0, -9.4), (-108.0, 0.0), (-122.0, 9.4), (-r_inner, 9.4)], rel_deg, col, 1.6, closed=False)
            line_rad(-122.0, -r_outer, rel_deg, col, 1.6)

    small = hi.resize(canvas.size, Image.Resampling.LANCZOS)
    canvas.alpha_composite(small)
    _ = overlay, od, sprites


def _nd_char_metrics(draw: ImageDraw.ImageDraw, ch: str, font) -> tuple[float, float]:
    """Return (advance, x_offset) using tight ink bounds for '.' and ':' in mono fonts."""
    if ch in (".", ":"):
        bb = font.getbbox(ch, anchor="ls")
        ink_w = max(1.0, float(bb[2] - bb[0]))
        left_pad = 2.0 if ch == "." else 2.5
        right_pad = 2.5 if ch == "." else 3.0
        # Place glyph ink so its visible left edge starts at left_pad
        # Measure real ink bbox via mask because B612Mono pads '.' and ':' horizontally inside full cell
        mask = font.getmask(ch)
        mb = mask.getbbox()
        if mb is not None:
            mw = max(1.0, float(mb[2] - mb[0]))
            # text(anchor="ls") draws glyph with bitmap left at x + bb_x0; compute exact offset
            return (mw + left_pad + right_pad, left_pad - float(mb[0]))
        return (ink_w + left_pad + right_pad, left_pad - float(bb[0]))
    return (float(draw.textlength(ch, font=font)), 0.0)


def _measure_nd_tracked(draw: ImageDraw.ImageDraw, text: str, font, tracking: float = 0.0) -> float:
    advs = [_nd_char_metrics(draw, ch, font)[0] for ch in text]
    return sum(advs) + tracking * max(0, len(text) - 1)


def _draw_nd_tracked(
    draw: ImageDraw.ImageDraw,
    x: float,
    y_base: float,
    text: str,
    font,
    fill: tuple[int, int, int, int],
    tracking: float = 0.0,
    align: str = "left",
) -> float:
    metrics = [_nd_char_metrics(draw, ch, font) for ch in text]
    total_w = sum(m[0] for m in metrics) + tracking * max(0, len(text) - 1)
    if align == "right":
        cx = x - total_w
    elif align == "center":
        cx = x - total_w * 0.5
    else:
        cx = x
    for ch, (adv, ox) in zip(text, metrics):
        draw.text((cx + ox, y_base), ch, font=font, fill=fill, anchor="ls")
        cx += adv + tracking
    return total_w


def _draw_nd_dashes(
    draw: ImageDraw.ImageDraw,
    x_left: float,
    y_mid: float,
    count: int,
    dash_w: float,
    step_x: float,
    stroke_px: float,
    color: tuple[int, int, int, int],
) -> float:
    half_t = stroke_px * 0.5
    for i in range(count):
        dx0 = x_left + i * step_x
        draw.rectangle([dx0, y_mid - half_t, dx0 + dash_w, y_mid + half_t], fill=color)
    return (count - 1) * step_x + dash_w if count > 0 else 0.0


def _paste_subpixel_center(
    canvas: Image.Image,
    sprite: Image.Image,
    px: float,
    py: float,
) -> None:
    """Paste sprite so its geometric pixel center ((w-1)/2, (h-1)/2) lands at (px, py)."""
    scx = (sprite.width - 1) * 0.5
    scy = (sprite.height - 1) * 0.5
    x0 = px - scx
    y0 = py - scy
    ix = int(math.floor(x0))
    iy = int(math.floor(y0))
    fx = x0 - ix
    fy = y0 - iy
    if abs(fx) < 1e-3 and abs(fy) < 1e-3:
        canvas.alpha_composite(sprite, (ix, iy))
        return
    pad = 2
    nw, nh = sprite.width + pad * 2, sprite.height + pad * 2
    shifted = sprite.transform(
        (nw, nh),
        Image.Transform.AFFINE,
        (1.0, 0.0, -(pad + fx), 0.0, 1.0, -(pad + fy)),
        resample=Image.Resampling.BICUBIC,
    )
    canvas.alpha_composite(shifted, (ix - pad, iy - pad))


def _draw_nd_deg_ring(
    draw: ImageDraw.ImageDraw,
    cx: float,
    cy: float,
    radius: float,
    color: tuple[int, int, int, int],
    width: int = 1,
) -> None:
    draw.ellipse([cx - radius, cy - radius, cx + radius, cy + radius], outline=color, width=width)


def _draw_nd_freq_text(
    draw: ImageDraw.ImageDraw,
    x: float,
    y_base: float,
    freq_str: str,
    color: tuple[int, int, int, int],
    font_main,
    font_dec,
    align: str = "left",
    whole_tracking: float = 0.0,
    dec_tracking: float = 0.8,
    gap_px: float = 4.8,
) -> None:
    if "." in freq_str:
        whole, frac = freq_str.split(".", 1)
        frac_part = "." + frac
        w_whole = _measure_nd_tracked(draw, whole, font_main, tracking=whole_tracking)
        w_frac = _measure_nd_tracked(draw, frac_part, font_dec, tracking=dec_tracking)
        total_w = w_whole + gap_px + w_frac
        sx = x - total_w if align == "right" else x
        _draw_nd_tracked(draw, sx, y_base, whole, font_main, color, tracking=whole_tracking, align="left")
        _draw_nd_tracked(draw, sx + w_whole + gap_px, y_base, frac_part, font_dec, color, tracking=dec_tracking, align="left")
    else:
        _draw_nd_tracked(draw, x, y_base, freq_str, font_main, color, tracking=whole_tracking, align=align)


def _sample_arc_compass_rose(
    canvas: Image.Image,
    rose_img: Image.Image,
    logical_size: float,
    cx: float,
    cy: float,
    hdg_deg: float,
    clip_half_deg: float = 50.21,
    digit_clip_half_deg: float | None = None,
    digit_clip_r_px: float = 344.5,
    digit_clip_x_min: float | None = None,
    digit_clip_x_max: float | None = None,
) -> None:
    """Rotate and bilinear-sample the generated ARC compass rose with analytical angle/margin clipping."""
    cw, ch = canvas.size
    arr = np.asarray(rose_img, dtype=np.float32)
    th, tw, _ = arr.shape
    yy, xx = np.mgrid[0:ch, 0:cw].astype(np.float32)
    dx = xx - cx
    dy = yy - cy
    ang_screen = np.degrees(np.arctan2(dx, -dy))
    aa_deg = 0.25
    clip_a = np.clip((clip_half_deg - np.abs(ang_screen)) / aa_deg + 0.5, 0.0, 1.0)
    if digit_clip_half_deg is not None or digit_clip_x_min is not None or digit_clip_x_max is not None:
        dist = np.hypot(dx, dy)
        is_digit_band = dist > digit_clip_r_px
        dig_clip_a = clip_a.copy()
        if digit_clip_half_deg is not None:
            dig_clip_a = np.minimum(dig_clip_a, np.clip((digit_clip_half_deg - np.abs(ang_screen)) / aa_deg + 0.5, 0.0, 1.0))
        if digit_clip_x_min is not None:
            dig_clip_a = np.minimum(dig_clip_a, np.clip(xx - (digit_clip_x_min - 0.5), 0.0, 1.0))
        if digit_clip_x_max is not None:
            dig_clip_a = np.minimum(dig_clip_a, np.clip((digit_clip_x_max + 0.5) - xx, 0.0, 1.0))
        clip_a = np.where(is_digit_band, dig_clip_a, clip_a)

    rad = math.radians(hdg_deg)
    c, s = math.cos(rad), math.sin(rad)
    rx = dx * c - dy * s
    ry = dx * s + dy * c

    u = 0.5 + rx / max(1.0, logical_size)
    v = 0.5 + ry / max(1.0, logical_size)
    in_b = (u >= 0.0) & (u < 1.0) & (v >= 0.0) & (v < 1.0) & (clip_a > 0.002)
    if not np.any(in_b):
        return

    fx = np.clip(u * (tw - 1), 0.0, tw - 1.001)
    fy = np.clip(v * (th - 1), 0.0, th - 1.001)
    x0 = fx.astype(np.int32)
    y0 = fy.astype(np.int32)
    wx = (fx - x0)[..., None]
    wy = (fy - y0)[..., None]

    c00 = arr[y0, x0]
    c10 = arr[y0, x0 + 1]
    c01 = arr[y0 + 1, x0]
    c11 = arr[y0 + 1, x0 + 1]
    sampled = (c00 * (1.0 - wx) + c10 * wx) * (1.0 - wy) + (c01 * (1.0 - wx) + c11 * wx) * wy
    sampled[..., 3] *= clip_a * in_b.astype(np.float32)
    canvas.alpha_composite(Image.fromarray(np.clip(np.round(sampled), 0, 255).astype(np.uint8), mode="RGBA"))


def _draw_nd_map_overlays(
    canvas: Image.Image,
    map_symbols: list[dict],
    cx: float,
    cy: float,
    hdg_deg: float,
    nd_range: float,
    r_max: float,
    clip_half_deg: float | None,
    pal_c: dict[str, tuple[int, int, int, int]],
    sprites: dict[str, Image.Image],
    font_label,
) -> None:
    """Render EFIS map overlay symbols clipped analytically to compass circle (ROSE NAV) or arc sector (ARC)."""
    if not map_symbols:
        return
    cw, ch = canvas.size
    overlay = Image.new("RGBA", (cw, ch), (0, 0, 0, 0))
    od = ImageDraw.Draw(overlay)
    # In ARC, full range reaches outer arc r_max; in ROSE NAV, half range reaches outer rose r_max
    px_per_nm = (r_max / nd_range) if clip_half_deg is not None else (r_max / (nd_range * 0.5))
    type_map = {
        "vor": "sym_nd_map_vor",
        "vordme": "sym_nd_map_vordme",
        "vor.d": "sym_nd_map_vordme",
        "dme": "sym_nd_map_dme",
        "ndb": "sym_nd_map_ndb",
        "wpt": "sym_nd_map_wpt",
        "arpt": "sym_nd_map_arpt",
    }
    rad_h = math.radians(hdg_deg)
    ch_a, sh_a = math.cos(rad_h), math.sin(rad_h)

    for sym in map_symbols:
        st = str(sym.get("type", "")).lower()
        sp_key = type_map.get(st)
        if not sp_key or sp_key not in sprites:
            continue
        if "dx" in sym and "dy" in sym:
            # World ENU offsets in NM (dx=East, dy=North) rotated by -hdgDeg into screen-up aircraft frame
            dx_nm = float(sym["dx"])
            dy_nm = float(sym["dy"])
            rel_x = dx_nm * ch_a - dy_nm * sh_a
            rel_y = dx_nm * sh_a + dy_nm * ch_a
        else:
            rel_x = float(sym.get("xNm", 0.0))
            rel_y = float(sym.get("yNm", 0.0))
        sx = cx + rel_x * px_per_nm
        sy = cy - rel_y * px_per_nm
        dist = math.hypot(sx - cx, sy - cy)
        if dist > r_max - 2.0:
            continue
        if clip_half_deg is not None:
            if sx < 12.0 or sx > 500.0 or sy > 496.0:
                continue
            if sy > 440.0 and (sx < 100.0 or sx > 412.0):
                continue
        col_name = str(sym.get("color", "lsMagenta"))
        col_rgba = pal_c.get(col_name, pal_c.get(col_name.lower(), pal_c["lsMagenta"]))
        tinted = _tint_rgba(sprites[sp_key], col_rgba[:3])
        _paste_subpixel_center(overlay, tinted, sx, sy)
        ident = sym.get("ident")
        if ident:
            od.text((sx + 10.0, sy + 11.0), str(ident), font=font_label, fill=col_rgba, anchor="ls")

    # Pixel-exact sector/circle clip so label text and sprite edges never bleed outside the compass border
    yy, xx = np.mgrid[0:ch, 0:cw].astype(np.float32)
    dx_p = xx - cx
    dy_p = yy - cy
    mask = np.hypot(dx_p, dy_p) <= r_max
    if clip_half_deg is not None:
        mask &= (xx >= 12.0) & (xx <= 500.0) & (yy <= 496.0)
        mask &= ~((yy > 440.0) & ((xx < 100.0) | (xx > 412.0)))
    ov_arr = np.asarray(overlay, dtype=np.uint8).copy()
    ov_arr[~mask, 3] = 0
    canvas.alpha_composite(Image.fromarray(ov_arr, mode="RGBA"))


def compose_nd_scenario(
    state: dict,
    spec: dict,
    textures: dict[str, Image.Image],
    sprites_by_name: dict[str, dict],
    metrics: dict,
    font_dir: Path | None = None,
) -> Image.Image:
    cw = int(spec["canvas"]["width"])
    ch = int(spec["canvas"]["height"])
    layout = spec.get("layout", {})
    pal = spec.get("palette", {})
    pal_c = {
        "bg": parse_hex_color(pal.get("bg", "#040405")),
        "white": parse_hex_color(pal.get("white", "#FFFFFF")),
        "green": parse_hex_color(pal.get("green", "#00FF00")),
        "cyan": parse_hex_color(pal.get("cyan", "#00FFFF")),
        "yellow": parse_hex_color(pal.get("yellow", "#FFFF00")),
        "amber": parse_hex_color(pal.get("amber", "#FFA500")),
        "red": parse_hex_color(pal.get("red", "#FF0000")),
        "magenta": parse_hex_color(pal.get("magenta", "#FF00FF")),
        "lsMagenta": parse_hex_color(pal.get("lsMagenta", "#FF94FF")),
        "black": parse_hex_color(pal.get("black", "#000000")),
    }

    canvas = Image.new("RGBA", (cw, ch), pal_c["bg"])
    if state.get("coldDark"):
        return canvas

    draw = ImageDraw.Draw(canvas)
    f_reg_13 = load_font("regular", 13, font_dir=font_dir)
    f_mono_22 = load_font("mono", 22, font_dir=font_dir)
    f_mono_20 = load_font("mono", 20, font_dir=font_dir)
    f_mono_19 = load_font("mono", 19, font_dir=font_dir)
    f_mono_18 = load_font("mono", 18, font_dir=font_dir)
    f_mono_17 = load_font("mono", 17, font_dir=font_dir)
    f_mono_16 = load_font("mono", 16, font_dir=font_dir)
    f_mono_15 = load_font("mono", 15, font_dir=font_dir)
    f_mono_13 = load_font("mono", 13, font_dir=font_dir)

    if state.get("selfTest"):
        canvas = Image.new("RGBA", (cw, ch), (4, 4, 4, 255))
        draw = ImageDraw.Draw(canvas)
        st1 = layout.get("selfTestLine1", {})
        st2 = layout.get("selfTestLine2", {})
        _draw_nd_tracked(draw, float(st1.get("cx", 255.5)), float(st1.get("yBase", 256.0)), "SELF TEST IN PROGRESS", f_mono_20, pal_c["green"], tracking=0.0, align="center")
        _draw_nd_tracked(draw, float(st2.get("cx", 255.5)), float(st2.get("yBase", 287.0)), "MAX 40 SECONDS", f_mono_20, pal_c["green"], tracking=0.0, align="center")
        s = 2
        hi = Image.new("RGBA", (cw * s, ch * s), (0, 0, 0, 0))
        hd = ImageDraw.Draw(hi)
        py_top, py_bot = 271.0 * s, 288.0 * s
        pw = 8.0 * s
        pl_x1 = float(st2.get("parenLeftX", 162.5)) * s
        pr_x0 = float(st2.get("parenRightX", 347.5)) * s
        hd.arc([pl_x1 - pw, py_top, pl_x1 + pw * 0.5, py_bot], start=112, end=248, fill=pal_c["green"], width=max(2, int(round(1.6 * s))))
        hd.arc([pr_x0 - pw * 0.5, py_top, pr_x0 + pw, py_bot], start=-68, end=68, fill=pal_c["green"], width=max(2, int(round(1.6 * s))))
        canvas.alpha_composite(hi.resize((cw, ch), Image.Resampling.LANCZOS))
        return canvas

    atlas = textures.get("symbolAtlas")
    sprites: dict[str, Image.Image] = {}
    if atlas is not None:
        for nm, meta in sprites_by_name.items():
            sprites[nm] = _sprite_from_atlas(atlas, meta)

    mode = str(state.get("mode", "ROSE NAV")).upper()
    hdg_deg = float(state.get("hdgDeg", 300.0))
    trk_deg = float(state.get("trkDeg", hdg_deg))
    sel_hdg = state.get("selHdgDeg")
    nd_range = float(state.get("range", 20))
    hdg_fail = bool(state.get("hdgFail", False))
    gs = state.get("gs", 0)
    tas = state.get("tas", 0)
    wind_dir = state.get("windDir")
    wind_spd = state.get("windSpd")

    def _draw_corners() -> None:
        tl = layout.get("topLeftGsTas", {})
        tl_w = layout.get("topLeftWind", {})
        tl_a = layout.get("topLeftWindArrow", {})
        tl_trk = float(tl.get("tracking", -0.5))
        _draw_nd_tracked(draw, float(tl.get("labelX", 1.0)), float(tl.get("labelYBase", 17.0)), "GS", f_mono_16, pal_c["white"], tracking=tl_trk, align="left")
        _draw_nd_tracked(draw, float(tl.get("valRightX", 57.5)), float(tl.get("valYBase", 17.0)), f"{int(gs)}", f_mono_18, pal_c["green"], tracking=tl_trk, align="right")
        _draw_nd_tracked(draw, float(tl.get("tasLabelX", 64.5)), float(tl.get("tasLabelYBase", 16.5)), "TAS", f_mono_15, pal_c["white"], tracking=-0.2, align="left")
        _draw_nd_tracked(draw, float(tl.get("tasValRightX", 132.5)), float(tl.get("tasValYBase", 17.0)), f"{int(tas)}", f_mono_18, pal_c["green"], tracking=tl_trk, align="right")

        wd_str = f"{int(wind_dir):03d}" if wind_dir is not None else "---"
        ws_str = f"{int(wind_spd)}" if wind_spd is not None else "--"
        w_trk = float(tl_w.get("tracking", -0.5))
        _draw_nd_tracked(draw, float(tl_w.get("dirX", 1.0)), float(tl_w.get("dirYBase", 39.0)), wd_str, f_mono_17, pal_c["green"], tracking=w_trk, align="left")
        _draw_nd_tracked(draw, float(tl_w.get("slashX", 35.0)), float(tl_w.get("slashYBase", 38.5)), "/", f_mono_16, pal_c["white"], tracking=0.0, align="left")
        _draw_nd_tracked(draw, float(tl_w.get("spdX", 48.0)), float(tl_w.get("spdYBase", 38.5)), ws_str, f_mono_17, pal_c["green"], tracking=w_trk, align="left")

        hide_kt = float(tl_a.get("hideBelowKt", 2.0))
        if bool(state.get("showWindArrow", True)) and not hdg_fail and wind_dir is not None and wind_spd is not None and float(wind_spd) > hide_kt and "sym_nd_wind_arrow" in sprites:
            arrow_ang = (float(wind_dir) + 180.0 - hdg_deg) % 360.0
            rot_arr = sprites["sym_nd_wind_arrow"].rotate(-arrow_ang, resample=Image.Resampling.BICUBIC, expand=True)
            _paste_subpixel_center(canvas, rot_arr, float(tl_a.get("cx", 16.5)), float(tl_a.get("cy", 55.0)))

        if mode == "ROSE VOR":
            v1 = layout.get("topRightVorLine1", {})
            v2 = layout.get("topRightVorLine2", {})
            v3 = layout.get("topRightVorLine3", {})
            vor_side = int(state.get("vorSide", 1))
            vor_freq = state.get("vorFreq")
            vor_crs = state.get("vorCrs")
            vor_ident = str(state.get("vorIdent", ""))
            vor_crs_valid = bool(state.get("vorCrsValid", vor_crs is not None))
            vy1 = float(v1.get("yBase", 18.5))
            dec_trk = float(v1.get("decimalTracking", 1.0))
            _draw_nd_tracked(draw, float(v1.get("labelX", 389.0)), vy1, f"VOR{vor_side}", f_mono_16, pal_c["white"], tracking=0.0, align="left")
            if vor_freq is not None:
                freq_txt = f"{float(vor_freq):.2f}"
                whole, frac = freq_txt.split(".", 1)
                _draw_nd_tracked(draw, float(v1.get("freqWholeX", 441.0)), vy1, whole, f_mono_16, pal_c["white"], tracking=-0.2, align="left")
                _draw_nd_tracked(draw, float(v1.get("freqRightX", 496.5)), vy1, "." + frac, f_reg_13, pal_c["white"], tracking=dec_trk, align="right")
            else:
                _draw_nd_dashes(draw, float(v1.get("freqWholeX", 441.0)), vy1 - 4.5, 3, 7.0, 10.5, 1.5, pal_c["white"])
                _draw_nd_tracked(draw, float(v1.get("freqDotX", 475.5)), vy1, ".", f_reg_13, pal_c["white"], tracking=0.0, align="left")
                _draw_nd_dashes(draw, float(v1.get("freqRightX", 496.5)) - 14.5, vy1 - 4.5, 2, 6.0, 8.5, 1.4, pal_c["white"])

            vy2 = float(v2.get("yBase", 39.0))
            _draw_nd_tracked(draw, float(v2.get("labelX", 429.0)), vy2, "CRS", f_mono_16, pal_c["white"], tracking=0.0, align="left")
            if vor_crs_valid and vor_crs is not None:
                crs_txt = f"{int(round(float(vor_crs))) % 360:03d}"
                _draw_nd_tracked(draw, float(v2.get("valRightX", 498.5)), vy2, crs_txt, f_mono_16, pal_c["cyan"], tracking=-0.3, align="right")
            else:
                _draw_nd_dashes(draw, float(v2.get("valX", 470.0)), vy2 - 4.5, 3, 7.5, 10.5, 1.6, pal_c["cyan"])
            _draw_nd_deg_ring(draw, float(v2.get("degX", 507.5)), float(v2.get("degY", 26.5)), float(v2.get("degR", 1.6)), pal_c["cyan"], width=1)
            if vor_ident:
                _draw_nd_tracked(draw, float(v3.get("xRight", 497.0)), float(v3.get("yBase", 59.0)), vor_ident, f_mono_16, pal_c["white"], tracking=0.0, align="right")
        elif mode == "ROSE LS":
            l1 = layout.get("topRightLsLine1", {})
            l2 = layout.get("topRightLsLine2", {})
            l3 = layout.get("topRightLsLine3", {})
            ils_side = int(state.get("ilsSide", 2))
            ils_freq = state.get("ilsFreq")
            ils_crs = state.get("ilsCrs")
            ils_ident = str(state.get("ilsIdent", ""))
            ils_crs_valid = bool(state.get("ilsCrsValid", ils_crs is not None))
            ls_mag = pal_c["lsMagenta"]
            ly1 = float(l1.get("yBase", 18.67))
            dec_trk = float(l1.get("decimalTracking", 1.0))
            _draw_nd_tracked(draw, float(l1.get("labelX", 389.33)), ly1, f"ILS{ils_side}", f_mono_16, pal_c["white"], tracking=0.0, align="left")
            if ils_freq is not None:
                freq_txt = f"{float(ils_freq):.2f}"
                whole, frac = freq_txt.split(".", 1)
                _draw_nd_tracked(draw, float(l1.get("freqWholeX", 442.67)), ly1, whole, f_mono_16, ls_mag, tracking=-0.2, align="left")
                _draw_nd_tracked(draw, float(l1.get("freqRightX", 496.67)), ly1, "." + frac, f_reg_13, ls_mag, tracking=dec_trk, align="right")
            else:
                _draw_nd_dashes(draw, float(l1.get("freqWholeX", 442.67)), ly1 - 4.5, 3, 7.0, 10.5, 1.5, ls_mag)
                _draw_nd_tracked(draw, float(l1.get("freqDotX", 475.5)), ly1, ".", f_reg_13, ls_mag, tracking=0.0, align="left")
                _draw_nd_dashes(draw, float(l1.get("freqRightX", 496.67)) - 14.5, ly1 - 4.5, 2, 6.0, 8.5, 1.4, ls_mag)

            ly2 = float(l2.get("yBase", 38.67))
            _draw_nd_tracked(draw, float(l2.get("labelX", 430.67)), ly2, "CRS", f_mono_16, pal_c["white"], tracking=0.0, align="left")
            if ils_crs_valid and ils_crs is not None:
                crs_txt = f"{int(round(float(ils_crs))) % 360:03d}"
                _draw_nd_tracked(draw, float(l2.get("valRightX", 499.33)), ly2, crs_txt, f_mono_16, ls_mag, tracking=-0.3, align="right")
            else:
                _draw_nd_dashes(draw, float(l2.get("valX", 470.67)), ly2 - 4.5, 3, 7.5, 10.5, 1.6, ls_mag)
            _draw_nd_deg_ring(draw, float(l2.get("degX", 508.0)), float(l2.get("degY", 27.33)), float(l2.get("degR", 1.8)), pal_c["cyan"], width=1)
            if ils_ident:
                _draw_nd_tracked(draw, float(l3.get("xRight", 497.33)), float(l3.get("yBase", 58.67)), ils_ident, f_mono_16, ls_mag, tracking=0.0, align="right")
        else:
            to_wpt = state.get("toWpt")
            if to_wpt:
                nw = layout.get("topRightNavWpt", {})
                ne = layout.get("topRightNavEta", {})
                brg = state.get("toWptBrg", 0)
                eta = str(state.get("toWptEta", ""))
                nw_trk = float(nw.get("tracking", -0.5))
                _draw_nd_tracked(draw, float(nw.get("wptX", 393.0)), float(nw.get("wptYBase", 16.5)), str(to_wpt), f_mono_19, pal_c["white"], tracking=nw_trk, align="left")
                _draw_nd_tracked(draw, float(nw.get("brgX", 463.0)), float(nw.get("brgYBase", 17.0)), f"{int(brg):03d}", f_mono_19, pal_c["green"], tracking=nw_trk, align="left")
                _draw_nd_deg_ring(draw, float(nw.get("degX", 504.0)), float(nw.get("degY", 5.0)), float(nw.get("degR", 1.8)), pal_c["cyan"], width=1)
                if eta:
                    _draw_nd_tracked(draw, float(ne.get("xRight", 505.5)), float(ne.get("yBase", 61.0)), eta, f_mono_19, pal_c["green"], tracking=float(ne.get("tracking", -0.5)), align="right")

        p1 = state.get("p1")
        if p1 and p1.get("type", "OFF").upper() != "OFF":
            bl_ic = layout.get("bottomLeftNavaidIcon", {})
            bl_t = layout.get("bottomLeftNavaidType", {})
            bl_f = layout.get("bottomLeftNavaidFreq", {})
            bl_d = layout.get("bottomLeftNavaidDme", {})
            pt = str(p1["type"]).upper()
            col_main = pal_c["white"] if pt == "VOR" else pal_c["green"]
            icon_key = "sym_nd_vor1_icon" if pt == "VOR" else "sym_nd_adf1_icon"
            if icon_key in sprites:
                ic = sprites[icon_key]
                ic_cx = float(bl_ic.get("cxVor", 15.5) if pt == "VOR" else bl_ic.get("cxAdf", 16.0))
                ic_y = float(bl_ic.get("yVor", 449.0) if pt == "VOR" else bl_ic.get("yAdf", 451.0))
                _paste_subpixel_center(canvas, ic, ic_cx, ic_y + (ic.height - 1) * 0.5)
            _draw_nd_tracked(draw, float(bl_t.get("x", 24.0)), float(bl_t.get("yBase", 462.0)), f"{pt}1", f_mono_16, col_main, tracking=-0.3, align="left")
            if p1.get("freq") is not None:
                _draw_nd_freq_text(
                    draw,
                    float(bl_f.get("x", 24.0)),
                    float(bl_f.get("yBase", 481.0)),
                    f"{float(p1['freq']):.2f}",
                    col_main,
                    f_mono_16,
                    f_reg_13,
                    align="left",
                    whole_tracking=0.0,
                    dec_tracking=float(bl_f.get("decimalTracking", 0.9)),
                    gap_px=float(bl_f.get("gapPx", 4.8)),
                )
            elif p1.get("ident"):
                _draw_nd_tracked(draw, float(bl_f.get("x", 24.0)), float(bl_f.get("yBase", 481.0)), str(p1["ident"]), f_mono_16, col_main, tracking=0.0, align="left")
            if pt == "VOR":
                dme_val_right = float(bl_d.get("valRightX", 50.5))
                dme_y = float(bl_d.get("yBase", 506.0))
                nm_gap = float(bl_d.get("nmGapPx", 7.5))
                nm_y = float(bl_d.get("nmYBase", 505.5))
                dme_v = p1.get("dme")
                if dme_v is not None:
                    d_str = f"{float(dme_v):.1f}" if float(dme_v) < 20.0 else f"{int(round(float(dme_v)))}"
                    _draw_nd_tracked(draw, dme_val_right, dme_y, d_str, f_mono_16, pal_c["green"], tracking=-0.5, align="right")
                    _draw_nd_tracked(draw, dme_val_right + nm_gap, nm_y, "NM", f_mono_13, pal_c["cyan"], tracking=-0.5, align="left")
                elif p1.get("showDmeDashes"):
                    _draw_nd_dashes(draw, float(bl_d.get("dashStartX", 23.0)), dme_y - 4.5, 3, 6.8, 10.2, 1.5, pal_c["green"])
                    _draw_nd_tracked(draw, dme_val_right + nm_gap, nm_y, "NM", f_mono_13, pal_c["cyan"], tracking=-0.5, align="left")

        p2 = state.get("p2")
        if p2 and p2.get("type", "OFF").upper() != "OFF":
            br_ic = layout.get("bottomRightNavaidIcon", {})
            br_t = layout.get("bottomRightNavaidType", {})
            br_f = layout.get("bottomRightNavaidFreq", {})
            br_d = layout.get("bottomRightNavaidDme", {})
            pt = str(p2["type"]).upper()
            col_main = pal_c["white"] if pt == "VOR" else pal_c["green"]
            icon_key = "sym_nd_vor2_icon" if pt == "VOR" else "sym_nd_adf2_icon"
            if icon_key in sprites:
                ic = sprites[icon_key]
                _paste_subpixel_center(canvas, ic, float(br_ic.get("cx", 495.0)), float(br_ic.get("yTop", 449.0)) + (ic.height - 1) * 0.5)
            if pt == "VOR":
                _draw_nd_tracked(draw, float(br_t.get("vorRightX", 484.5)), float(br_t.get("yBase", 461.0)), "VOR2", f_mono_16, col_main, tracking=-0.2, align="right")
            else:
                _draw_nd_tracked(draw, float(br_t.get("adfLeftX", 444.0)), float(br_t.get("yBase", 461.0)), "ADF2", f_mono_16, col_main, tracking=0.0, align="left")
            if p2.get("freq") is not None:
                _draw_nd_freq_text(
                    draw,
                    float(br_f.get("rightX", 481.5)),
                    float(br_f.get("yBase", 481.0)),
                    f"{float(p2['freq']):.2f}",
                    col_main,
                    f_mono_16,
                    f_reg_13,
                    align="right",
                    whole_tracking=0.0,
                    dec_tracking=float(br_f.get("decimalTracking", 0.9)),
                    gap_px=float(br_f.get("gapPx", 4.8)),
                )
            elif p2.get("ident"):
                _draw_nd_tracked(draw, float(br_f.get("adfLeftX", 444.0)), float(br_f.get("yBase", 481.0)), str(p2["ident"]), f_mono_16, col_main, tracking=0.0, align="left")
            if pt == "VOR":
                dme_cx = float(br_d.get("valCenterX", 464.5))
                dme_y = float(br_d.get("yBase", 506.0))
                nm_x = float(br_d.get("nmLeftX", 489.5))
                nm_y = float(br_d.get("nmYBase", 505.5))
                dme_v = p2.get("dme")
                if dme_v is not None:
                    d_str = f"{float(dme_v):.1f}" if float(dme_v) < 20.0 else f"{int(round(float(dme_v)))}"
                    _draw_nd_tracked(draw, dme_cx, dme_y, d_str, f_mono_16, pal_c["green"], tracking=-0.5, align="center")
                    _draw_nd_tracked(draw, nm_x, nm_y, "NM", f_mono_13, pal_c["cyan"], tracking=-0.2, align="left")
                elif p2.get("showDmeDashes"):
                    _draw_nd_dashes(draw, dme_cx - 13.6, dme_y - 4.5, 3, 6.8, 10.2, 1.5, pal_c["green"])
                    _draw_nd_tracked(draw, nm_x, nm_y, "NM", f_mono_13, pal_c["cyan"], tracking=-0.2, align="left")

    def _draw_center_msg() -> None:
        msg = state.get("centerMsg")
        if msg:
            cm_cfg = layout.get("centerMessage", {})
            m_col = pal_c[str(state.get("centerMsgColor", "green")).lower()]
            msg_s = str(msg)
            if msg_s == "MAP NOT AVAIL":
                _draw_nd_tracked(
                    draw,
                    float(cm_cfg.get("mapNotAvailCx", 255.0)),
                    float(cm_cfg.get("mapNotAvailYBase", 215.0)),
                    msg_s,
                    f_mono_22,
                    m_col,
                    tracking=float(cm_cfg.get("mapNotAvailTracking", -0.5)),
                    align="center",
                )
            else:
                _draw_nd_tracked(
                    draw,
                    float(cm_cfg.get("rangeChangeCx", 255.0)),
                    float(cm_cfg.get("rangeChangeYBase", 213.0)),
                    msg_s,
                    f_mono_22,
                    m_col,
                    tracking=float(cm_cfg.get("rangeChangeTracking", 0.9)),
                    align="center",
                )

    lb_cfg = layout.get("lubberLine", {})
    ac_cfg = layout.get("aircraftSymbol", {})
    cr_cfg = layout.get("compassRose", {})
    it_cfg = layout.get("innerDriftTicks", {})
    tri_cfg = layout.get("fixed45Triangles", {})
    hb_cfg = layout.get("hdgBug", {})
    td_cfg = layout.get("trackDiamond", {})

    if mode == "ARC":
        arc_cfg = layout.get("arcCompass", {})
        acx = float(arc_cfg.get("cx", 255.67))
        acy = float(arc_cfg.get("cy", 412.91))
        ar = float(arc_cfg.get("outerRadiusPx", metrics.get("ArcCompassOuterRadiusPx", 327.85)))
        arc_stroke = float(arc_cfg.get("ringStrokePx", 1.33))
        clip_half = float(arc_cfg.get("clipHalfDeg", 50.21))
        ring_col = pal_c["red"] if hdg_fail else pal_c["white"]

        if hdg_fail:
            yy, xx = np.mgrid[0:ch, 0:cw].astype(np.float32)
            dist = np.hypot(xx - acx, yy - acy)
            ang_s = np.degrees(np.arctan2(xx - acx, -(yy - acy)))
            arc_a = np.clip(0.5 - (np.abs(dist - ar) - arc_stroke * 0.5), 0.0, 1.0) * (np.abs(ang_s) <= clip_half)
            rl = np.zeros((ch, cw, 4), dtype=np.uint8)
            rl[..., :3] = pal_c["red"][:3]
            rl[..., 3] = np.clip(np.round(arc_a * 255.0), 0, 255).astype(np.uint8)
            canvas.alpha_composite(Image.fromarray(rl, mode="RGBA"))
        else:
            arc_rose = textures.get("arcCompassRose")
            if arc_rose is not None:
                logical_sz = float(metrics.get("ArcCompassLogicalSize", 820.0))
                dig_clip = float(arc_cfg["digitClipHalfDeg"]) if "digitClipHalfDeg" in arc_cfg else None
                dig_clip_r = float(arc_cfg.get("digitClipRadiusPx", 344.5))
                dig_x_min = float(arc_cfg["digitClipXMin"]) if "digitClipXMin" in arc_cfg else None
                dig_x_max = float(arc_cfg["digitClipXMax"]) if "digitClipXMax" in arc_cfg else None
                _sample_arc_compass_rose(
                    canvas,
                    arc_rose,
                    logical_sz,
                    acx,
                    acy,
                    hdg_deg,
                    clip_half_deg=clip_half,
                    digit_clip_half_deg=dig_clip,
                    digit_clip_r_px=dig_clip_r,
                    digit_clip_x_min=dig_x_min,
                    digit_clip_x_max=dig_x_max,
                )

        arc_rings = arc_cfg.get(
            "rings",
            [
                {"frac": 0.25, "radiusPx": 81.83, "dashPx": 10.0, "gapPx": 6.5, "phaseDeg": -4.88, "spanMin": -88.4, "spanMax": 93.1},
                {"frac": 0.5, "radiusPx": 163.88, "dashPx": 10.0, "gapPx": 6.5, "phaseDeg": -2.85, "spanMin": -82.5, "spanMax": 82.2},
                {"frac": 0.75, "radiusPx": 245.91, "dashPx": 10.0, "gapPx": 6.5, "phaseDeg": 0.65, "spanMin": -82.3, "spanMax": 82.2},
            ],
        )
        for rinfo in arc_rings:
            frac = float(rinfo.get("frac", 0.5))
            if frac <= 0.26 and nd_range <= 10.0:
                continue
            r_px = float(rinfo["radiusPx"])
            dash_px = float(rinfo.get("dashPx", 10.0))
            gap_px = float(rinfo.get("gapPx", 6.5))
            deg_per_px = 180.0 / (math.pi * max(1.0, r_px))
            _draw_nd_sdf_dashed_circle(
                canvas,
                acx,
                acy,
                r_px,
                float(rinfo.get("strokePx", arc_stroke)),
                ring_col,
                dash_deg=dash_px * deg_per_px,
                gap_deg=gap_px * deg_per_px,
                phase_deg=float(rinfo.get("phaseDeg", 0.0)),
                arc_min_deg=float(rinfo.get("spanMin", -82.5)),
                arc_max_deg=float(rinfo.get("spanMax", 82.2)),
            )

        # 5 white radial inner drift ticks on the 2.5 NM physical ring:
        # range <= 10 NM -> r=[78.5, 84.5] (1/4 dashed ring hidden);
        # 10 < range <= 20 NM -> r=[37.5, 44.5] (around aircraft nose); range > 20 -> hidden.
        # Drift ticks stay white in HDG FAIL.
        ait_cfg = layout.get("arcInnerTicks", {})
        show_arc_ticks = bool(state.get("showInnerTicks", nd_range <= 20.0))
        if show_arc_ticks:
            if nd_range <= 10.0:
                tr0 = float(ait_cfg.get("range10InnerR", 78.5))
                tr1 = float(ait_cfg.get("range10OuterR", 84.5))
            else:
                tr0 = float(ait_cfg.get("range20InnerR", 37.5))
                tr1 = float(ait_cfg.get("range20OuterR", 44.5))
            t_stroke = float(ait_cfg.get("strokePx", 1.33))
            t_angles = ait_cfg.get("anglesDeg", [-60.0, -30.0, 0.0, 30.0, 60.0])
            t_hi = Image.new("RGBA", (cw * 2, ch * 2), (0, 0, 0, 0))
            td = ImageDraw.Draw(t_hi)
            for a in t_angles:
                _draw_nd_radial_line(td, (acx + 0.5) * 2, (acy + 0.5) * 2, tr0 * 2, tr1 * 2, float(a), pal_c["white"], width=max(1, int(round(t_stroke * 2))))
            canvas.alpha_composite(t_hi.resize((cw, ch), Image.Resampling.LANCZOS))

        # Cyan range marks: ONLY 1/2 and 3/4 labels (no 1/4 mark!)
        def _fmt_arc_rng(val: float) -> str:
            return f"{val:.1f}" if abs(val - round(val)) > 1e-4 else f"{int(round(val))}"

        arm = layout.get("arcRangeMarks", {})
        arm_trk = float(arm.get("tracking", -0.5))
        r_half_s = _fmt_arc_rng(nd_range * 0.5)
        r_3q_s = _fmt_arc_rng(nd_range * 0.75)
        _draw_nd_tracked(draw, float(arm.get("halfLeftX", 117.33)), float(arm.get("halfYBase", 352.0)), r_half_s, f_mono_15, pal_c["cyan"], tracking=arm_trk, align="left")
        _draw_nd_tracked(draw, float(arm.get("halfRightX2", 392.67)), float(arm.get("halfYBase", 352.0)), r_half_s, f_mono_15, pal_c["cyan"], tracking=arm_trk, align="right")
        _draw_nd_tracked(draw, float(arm.get("threeQuarterLeftX", 39.33)), float(arm.get("threeQuarterYBase", 321.33)), r_3q_s, f_mono_15, pal_c["cyan"], tracking=arm_trk, align="left")
        _draw_nd_tracked(draw, float(arm.get("threeQuarterRightX2", 470.67)), float(arm.get("threeQuarterYBase", 321.33)), r_3q_s, f_mono_15, pal_c["cyan"], tracking=arm_trk, align="right")

        # EFIS map overlays (clipped analytically to forward arc sector)
        if not hdg_fail and state.get("mapSymbols"):
            _draw_nd_map_overlays(canvas, list(state["mapSymbols"]), acx, acy, hdg_deg, nd_range, ar, clip_half, pal_c, sprites, f_mono_13)

        # Fixed yellow ARC lubber line drawn UNDER bearing pointers (when heading valid)
        if not hdg_fail:
            lb_hw = float(lb_cfg.get("halfWidthPx", 1.35))
            lb_cx = float(lb_cfg.get("cx", acx))
            lb_y0 = float(lb_cfg.get("arcTopY", 70.67))
            lb_y1 = float(lb_cfg.get("arcBottomY", 100.0))
            yy_l, xx_l = np.mgrid[0:ch, 0:cw].astype(np.float32)
            la_x = np.clip(0.5 - (np.abs(xx_l - lb_cx) - lb_hw), 0.0, 1.0)
            la_y = np.clip(yy_l - (lb_y0 - 0.5), 0.0, 1.0) * np.clip((lb_y1 + 0.5) - yy_l, 0.0, 1.0)
            lb_layer = np.zeros((ch, cw, 4), dtype=np.uint8)
            lb_layer[..., :3] = pal_c["yellow"][:3]
            lb_layer[..., 3] = np.clip(np.round(la_x * la_y * 255.0), 0, 255).astype(np.uint8)
            canvas.alpha_composite(Image.fromarray(lb_layer, mode="RGBA"))

        # Bearing pointers (r=245.5..327.85; reciprocal tail visible when in forward view; NOT hidden at +-90 deg)
        p1 = state.get("p1")
        if p1 and p1.get("type", "OFF").upper() != "OFF" and not hdg_fail and p1.get("relDeg") is not None:
            _draw_nd_bearing_pointer(canvas, acx, acy, float(p1["relDeg"]), 1, str(p1["type"]), 245.5, ar, pal_c, sprites, draw_tail=True)
        p2 = state.get("p2")
        if p2 and p2.get("type", "OFF").upper() != "OFF" and p2.get("relDeg") is not None:
            _draw_nd_bearing_pointer(canvas, acx, acy, float(p2["relDeg"]), 2, str(p2["type"]), 245.5, ar, pal_c, sprites, draw_tail=True)

        # Green track diamond (no track line in HDG mode) and cyan HDG bug / off-arc readout
        if not hdg_fail:
            if "sym_nd_track_diamond" in sprites:
                _paste_rotated_at_polar(canvas, sprites["sym_nd_track_diamond"], acx, acy, ar - 6.0, trk_deg - hdg_deg)
            if sel_hdg is not None:
                delta = ((float(sel_hdg) - hdg_deg + 180.0) % 360.0) - 180.0
                off_thresh = float(arc_cfg.get("offArcBugThresholdDeg", 48.25))
                if abs(delta) <= off_thresh:
                    if "sym_nd_hdg_bug" in sprites:
                        hb_r = float(arc_cfg.get("hdgBugOrbitRadiusPx", ar + 10.2))
                        _paste_rotated_at_polar(canvas, sprites["sym_nd_hdg_bug"], acx, acy, hb_r, delta)
                else:
                    is_left = delta < 0.0
                    off_cfg = layout.get("arcOffHdgLeft" if is_left else "arcOffHdgRight", {})
                    off_r = float(off_cfg.get("radiusPx", 378.7))
                    off_ang = float(off_cfg.get("angleDeg", -38.1 if is_left else 37.9))
                    txt = f"{int(round(float(sel_hdg))) % 360:03d}"
                    f_off = load_font("regular", int(round(float(off_cfg.get("fontSize", 16)))), font_dir=font_dir)
                    tile = Image.new("RGBA", (64, 32), (0, 0, 0, 0))
                    ImageDraw.Draw(tile).text((32, 16), txt, font=f_off, fill=pal_c["cyan"], anchor="mm")
                    rot = tile.rotate(-off_ang, resample=Image.Resampling.BICUBIC, expand=True)
                    rad_o = math.radians(off_ang)
                    _paste_subpixel_center(canvas, rot, acx + math.sin(rad_o) * off_r, acy - math.cos(rad_o) * off_r)

        # Fixed yellow aircraft OR red center circle on HDG FAIL
        if hdg_fail:
            hf_c = layout.get("hdgFailCenterCircle", {})
            acy_c = float(ac_cfg.get("arcCy", 417.0))
            yy, xx = np.mgrid[0:ch, 0:cw].astype(np.float32)
            dist = np.hypot(xx - acx, yy - acy_c)
            ring_a = np.clip(0.5 - (np.abs(dist - float(hf_c.get("radiusPx", 5.9))) - 0.72), 0.0, 1.0)
            rl = np.zeros((ch, cw, 4), dtype=np.uint8)
            rl[..., :3] = pal_c["red"][:3]
            rl[..., 3] = np.clip(np.round(ring_a * 255.0), 0, 255).astype(np.uint8)
            canvas.alpha_composite(Image.fromarray(rl, mode="RGBA"))
        elif "sym_nd_aircraft" in sprites:
            _paste_subpixel_center(canvas, sprites["sym_nd_aircraft"], float(ac_cfg.get("cx", 255.67)), float(ac_cfg.get("arcCy", 417.0)))

        _draw_corners()
        if hdg_fail:
            hf = layout.get("hdgRedFlag", {})
            _draw_nd_tracked(draw, float(hf.get("cx", 255.0)), float(hf.get("yBase", 161.0)), "HDG", f_mono_22, pal_c["red"], tracking=float(hf.get("tracking", -0.5)), align="center")
        _draw_center_msg()
        return canvas

    # ROSE NAV / ROSE VOR / ROSE LS / HDG FAIL
    cx = float(cr_cfg.get("cx", 255.5))
    cy = float(cr_cfg.get("cy", 255.5))
    r_out = float(cr_cfg.get("outerRadiusPx", metrics.get("CompassOuterRadiusPx", 166.5)))
    r_in = float(cr_cfg.get("innerRadiusPx", metrics.get("CompassInnerRadiusPx", 83.25)))

    # 1. Inner dashed ring (ROSE NAV / HDG FAIL only; hidden in ROSE VOR and ROSE LS)
    if mode not in ("ROSE VOR", "ROSE LS"):
        ring_col = pal_c["red"] if hdg_fail else pal_c["white"]
        _draw_nd_sdf_dashed_circle(
            canvas,
            cx,
            cy,
            float(state.get("dashRadius", cr_cfg.get("dashRadiusPx", 83.2))),
            float(cr_cfg.get("ringStrokePx", 1.4)),
            ring_col,
            dash_deg=float(state.get("dashDeg", cr_cfg.get("dashDeg", 6.95))),
            gap_deg=float(state.get("gapDeg", cr_cfg.get("gapDeg", 4.25))),
            phase_deg=float(state.get("dashPhaseDeg", cr_cfg.get("dashPhaseDeg", 4.48))),
        )

    # 2. 12 FIXED white radial inner ticks (2x supersampled)
    show_inner_ticks = bool(state.get("showInnerTicks", mode in ("ROSE VOR", "ROSE LS") or nd_range <= 20))
    if show_inner_ticks:
        if mode in ("ROSE VOR", "ROSE LS"):
            tr0, tr1 = float(it_cfg.get("vorInnerR", 80.33)), float(it_cfg.get("vorOuterR", 86.45))
        else:
            tr0, tr1 = float(it_cfg.get("navInnerR", 38.5)), float(it_cfg.get("navOuterR", 44.5))
        step_deg = int(it_cfg.get("stepDeg", 30))
        tw = float(it_cfg.get("strokePx", 1.5))
        t_hi = Image.new("RGBA", (cw * 2, ch * 2), (0, 0, 0, 0))
        td = ImageDraw.Draw(t_hi)
        for a in range(0, 360, step_deg):
            _draw_nd_radial_line(td, (cx + 0.5) * 2, (cy + 0.5) * 2, tr0 * 2, tr1 * 2, float(a), pal_c["white"], width=max(1, int(round(tw * 2))))
        canvas.alpha_composite(t_hi.resize((cw, ch), Image.Resampling.LANCZOS))

    # 3. Outer compass ring
    if hdg_fail:
        yy, xx = np.mgrid[0:ch, 0:cw].astype(np.float32)
        dist = np.hypot(xx - cx, yy - cy)
        ring_a = np.clip(0.5 - (np.abs(dist - r_out) - 0.75), 0.0, 1.0)
        rl = np.zeros((ch, cw, 4), dtype=np.uint8)
        rl[..., 0] = pal_c["red"][0]
        rl[..., 1] = pal_c["red"][1]
        rl[..., 2] = pal_c["red"][2]
        rl[..., 3] = np.clip(np.round(ring_a * 255.0), 0, 255).astype(np.uint8)
        canvas.alpha_composite(Image.fromarray(rl, mode="RGBA"))
    else:
        rose = textures.get("compassRose")
        if rose is not None:
            rose_rot = rose.rotate(hdg_deg, resample=Image.Resampling.BICUBIC, expand=False)
            rose_fit = rose_rot.resize((cw, ch), Image.Resampling.LANCZOS)
            canvas.alpha_composite(rose_fit)
        if "sym_nd_tri_45" in sprites:
            tri = sprites["sym_nd_tri_45"]
            tri_r = float(tri_cfg.get("centerRadiusPx", r_out + 4.4))
            for a in tri_cfg.get("anglesDeg", [45, 90, 135, 180, 225, 270, 315]):
                _paste_rotated_at_polar(canvas, tri, cx, cy, tri_r, float(a))

    def _fmt_rng(val: float) -> str:
        return f"{val:.1f}" if abs(val - round(val)) > 1e-4 else f"{int(round(val))}"

    rmi = layout.get("rangeMarkInner", {})
    rmo = layout.get("rangeMarkOuter", {})
    _draw_nd_tracked(draw, float(rmi.get("x", 206.5)), float(rmi.get("yBase", 316.0)), _fmt_rng(nd_range * 0.25), f_mono_15, pal_c["cyan"], tracking=float(rmi.get("tracking", -0.5)), align="left")
    _draw_nd_tracked(draw, float(rmo.get("x", 141.0)), float(rmo.get("yBase", 371.0)), _fmt_rng(nd_range * 0.5), f_mono_15, pal_c["cyan"], tracking=float(rmo.get("tracking", -0.5)), align="left")

    # 4b. EFIS map overlays in ROSE NAV (clipped analytically to outer compass circle)
    if mode == "ROSE NAV" and not hdg_fail and state.get("mapSymbols"):
        _draw_nd_map_overlays(canvas, list(state["mapSymbols"]), cx, cy, hdg_deg, nd_range, r_out, None, pal_c, sprites, f_mono_13)

    # 5. VOR course pointer + 4 hollow white dots + CDI bar (or ROSE LS course pointer + dots)
    if mode == "ROSE VOR" and not hdg_fail:
        vor_cfg = layout.get("vorCourseAndCdi", {})
        vor_crs = state.get("vorCrs")
        vor_crs_valid = bool(state.get("vorCrsValid", vor_crs is not None))
        crs_ref = float(vor_crs) if vor_crs is not None else float(state.get("dotsCrsDeg", hdg_deg))
        crs_rel = crs_ref - hdg_deg
        rad_c = math.radians(crs_rel)
        ux, uy = math.sin(rad_c), -math.cos(rad_c)
        px_v, py_v = math.cos(rad_c), math.sin(rad_c)

        if vor_crs_valid and vor_crs is not None:
            sh_hi = Image.new("RGBA", (cw * 2, ch * 2), (0, 0, 0, 0))
            sd = ImageDraw.Draw(sh_hi)
            sh_w = max(2, int(round(float(vor_cfg.get("shaftStrokePx", 2.0)) * 2)))
            hcx_v, hcy_v = (cx + 0.5) * 2, (cy + 0.5) * 2
            for r0, r1 in ((60.0, r_out), (-r_out, -60.0)):
                sd.line(
                    [(hcx_v + ux * r0 * 2, hcy_v + uy * r0 * 2), (hcx_v + ux * r1 * 2, hcy_v + uy * r1 * 2)],
                    fill=pal_c["cyan"],
                    width=sh_w,
                )
            canvas.alpha_composite(sh_hi.resize((cw, ch), Image.Resampling.LANCZOS))
            if "sym_nd_vor_crossbar" in sprites:
                _paste_rotated_at_polar(canvas, sprites["sym_nd_vor_crossbar"], cx, cy, float(vor_cfg.get("crossbarRadiusPx", 85.33)), crs_rel)

        if "sym_nd_vor_dot" in sprites:
            dot_sp = sprites["sym_nd_vor_dot"]
            for off in vor_cfg.get("dotOffsetsPx", [-98.67, -49.33, 49.33, 98.67]):
                dx = cx + px_v * float(off)
                dy = cy + py_v * float(off)
                _paste_subpixel_center(canvas, dot_sp, dx, dy)

        if bool(state.get("vorSignalValid", False)):
            dot_spacing = float(vor_cfg.get("dotSpacingPx", 49.33))
            dots = float(state.get("cdiDots", 0.0))
            max_dots = float(state.get("cdiMaxDots", vor_cfg.get("cdiMaxDotsReference", 2.40)))
            dots_clamped = max(-max_dots, min(max_dots, dots))
            offset_px = dots_clamped * dot_spacing
            to_from = str(state.get("vorToFrom", "TO")).upper()
            cdi_key = "sym_nd_vor_cdi_from" if to_from == "FROM" else "sym_nd_vor_cdi_to"
            if cdi_key in sprites:
                cdi_rot = sprites[cdi_key].rotate(-crs_rel, resample=Image.Resampling.BICUBIC, expand=True)
                _paste_subpixel_center(canvas, cdi_rot, cx + px_v * offset_px, cy + py_v * offset_px)

    ls_crs_rel = 0.0
    if mode == "ROSE LS" and not hdg_fail:
        ls_cfg = layout.get("lsCourseAndCdi", {})
        ls_crs = state.get("ilsCrs")
        ls_crs_valid = bool(state.get("ilsCrsValid", ls_crs is not None))
        crs_ref = float(ls_crs) if ls_crs is not None else hdg_deg
        ls_crs_rel = crs_ref - hdg_deg
        rad_c = math.radians(ls_crs_rel)
        ux, uy = math.sin(rad_c), -math.cos(rad_c)
        px_v, py_v = math.cos(rad_c), math.sin(rad_c)

        if ls_crs_valid and ls_crs is not None:
            sh_hi = Image.new("RGBA", (cw * 2, ch * 2), (0, 0, 0, 0))
            sd = ImageDraw.Draw(sh_hi)
            sh_w = max(2, int(round(float(ls_cfg.get("shaftStrokePx", 2.0)) * 2)))
            hcx_v, hcy_v = (cx + 0.5) * 2, (cy + 0.5) * 2
            for r0, r1 in ((59.0, r_out), (-r_out, -59.0)):
                sd.line(
                    [(hcx_v + ux * r0 * 2, hcy_v + uy * r0 * 2), (hcx_v + ux * r1 * 2, hcy_v + uy * r1 * 2)],
                    fill=pal_c["lsMagenta"],
                    width=sh_w,
                )
            canvas.alpha_composite(sh_hi.resize((cw, ch), Image.Resampling.LANCZOS))
            if "sym_nd_ls_crossbar" in sprites:
                _paste_rotated_at_polar(canvas, sprites["sym_nd_ls_crossbar"], cx, cy, float(ls_cfg.get("crossbarRadiusPx", 85.33)), ls_crs_rel)

        ls_dot_key = "sym_nd_ls_loc_dot" if "sym_nd_ls_loc_dot" in sprites else "sym_nd_vor_dot"
        if ls_dot_key in sprites:
            dot_sp = sprites[ls_dot_key]
            for off in ls_cfg.get("dotOffsetsPx", [-98.67, -49.33, 49.33, 98.67]):
                dx = cx + px_v * float(off)
                dy = cy + py_v * float(off)
                _paste_subpixel_center(canvas, dot_sp, dx, dy)

    # 6. Fixed yellow lubber line (y=75..102, drawn UNDER bearing pointers — white shaft overlays y=89..102 in ref)
    if not hdg_fail and "sym_nd_lubber" in sprites:
        lb = sprites["sym_nd_lubber"]
        _paste_subpixel_center(canvas, lb, float(lb_cfg.get("cx", cx)), float(lb_cfg.get("topY", 74.3)) + (lb.height - 1) * 0.5)

    # 7. Bearing pointers 1 & 2 (ON TOP of compass ring, lubber & dots; UNDER ROSE LS LOC bar)
    p1 = state.get("p1")
    if p1 and p1.get("type", "OFF").upper() != "OFF" and not hdg_fail and p1.get("relDeg") is not None:
        _draw_nd_bearing_pointer(canvas, cx, cy, float(p1["relDeg"]), 1, str(p1["type"]), r_in, r_out, pal_c, sprites)
    p2 = state.get("p2")
    if p2 and p2.get("type", "OFF").upper() != "OFF" and p2.get("relDeg") is not None:
        _draw_nd_bearing_pointer(canvas, cx, cy, float(p2["relDeg"]), 2, str(p2["type"]), r_in, r_out, pal_c, sprites)

    # 7b. ROSE LS magenta LOC deviation bar (OVER green ADF2 pointer, UNDER yellow aircraft)
    if mode == "ROSE LS" and not hdg_fail and bool(state.get("ilsValid", False)) and bool(state.get("locValid", True)):
        ls_cfg = layout.get("lsCourseAndCdi", {})
        dot_spacing = float(ls_cfg.get("dotSpacingPx", 49.33))
        max_dots = float(ls_cfg.get("cdiMaxDots", 2.0))
        loc_dots = max(-max_dots, min(max_dots, float(state.get("locDots", 0.0))))
        offset_px = loc_dots * dot_spacing
        rad_c = math.radians(ls_crs_rel)
        px_v, py_v = math.cos(rad_c), math.sin(rad_c)
        if "sym_nd_ls_cdi_bar" in sprites:
            bar_rot = sprites["sym_nd_ls_cdi_bar"].rotate(-ls_crs_rel, resample=Image.Resampling.BICUBIC, expand=True)
            _paste_subpixel_center(canvas, bar_rot, cx + px_v * offset_px, cy + py_v * offset_px)

    # 7c. ROSE LS right-side G/S scale (persists in HDG FAIL)
    if mode == "ROSE LS":
        gs_cfg = layout.get("lsGsScale", {})
        gx = float(gs_cfg.get("xCenterPx", 499.5))
        gs_dot_spacing = float(gs_cfg.get("dotSpacingPx", 42.67))
        if "sym_nd_ls_gs_dot" in sprites:
            gdot = sprites["sym_nd_ls_gs_dot"]
            for off_y in gs_cfg.get("dotOffsetsPx", [-85.33, -42.67, 42.67, 85.33]):
                _paste_subpixel_center(canvas, gdot, gx, cy + float(off_y))
        if not bool(state.get("gsFail", False)) and "sym_nd_ls_gs_ref_bar" in sprites:
            _paste_subpixel_center(canvas, sprites["sym_nd_ls_gs_ref_bar"], gx, cy)
        if bool(state.get("ilsValid", False)) and bool(state.get("gsValid", True)):
            max_gs = float(gs_cfg.get("maxDots", 2.0))
            raw_gs = float(state.get("gsDots", 0.0))
            clamped_gs = max(-max_gs, min(max_gs, raw_gs))
            is_peg = abs(raw_gs) >= max_gs - 1e-4
            if is_peg and "sym_nd_ls_gs_diamond_half" in sprites:
                hdia = sprites["sym_nd_ls_gs_diamond_half"]
                if raw_gs > 0.0:
                    # Bottom peg (+2 dots): flip '^' vertically to 'v' with open tips on bottom dot center
                    hdia_flip = hdia.transpose(Image.Transpose.FLIP_TOP_BOTTOM)
                    _paste_subpixel_center(canvas, hdia_flip, gx, cy + max_gs * gs_dot_spacing + 5.25)
                else:
                    # Top peg (-2 dots): '^' with open tips on top dot center
                    _paste_subpixel_center(canvas, hdia, gx, cy - max_gs * gs_dot_spacing - 5.25)
            elif "sym_nd_ls_gs_diamond" in sprites:
                _paste_subpixel_center(canvas, sprites["sym_nd_ls_gs_diamond"], gx, cy + clamped_gs * gs_dot_spacing)

    # 8. Track diamond & cyan HDG bug (ON TOP of compass digits)
    if not hdg_fail:
        if "sym_nd_track_diamond" in sprites:
            _paste_rotated_at_polar(canvas, sprites["sym_nd_track_diamond"], cx, cy, float(td_cfg.get("orbitRadiusPx", r_out - 6.0)), trk_deg - hdg_deg)
        if sel_hdg is not None and "sym_nd_hdg_bug" in sprites:
            _paste_rotated_at_polar(canvas, sprites["sym_nd_hdg_bug"], cx, cy, float(hb_cfg.get("orbitRadiusPx", 181.1)), float(sel_hdg) - hdg_deg)

    # 9. Fixed yellow aircraft OR HDG FAIL red center circle
    if hdg_fail:
        hf_c = layout.get("hdgFailCenterCircle", {})
        yy, xx = np.mgrid[0:ch, 0:cw].astype(np.float32)
        dist = np.hypot(xx - cx, yy - cy)
        ring_a = np.clip(0.5 - (np.abs(dist - float(hf_c.get("radiusPx", 5.9))) - 0.72), 0.0, 1.0)
        rl = np.zeros((ch, cw, 4), dtype=np.uint8)
        rl[..., 0] = pal_c["red"][0]
        rl[..., 1] = pal_c["red"][1]
        rl[..., 2] = pal_c["red"][2]
        rl[..., 3] = np.clip(np.round(ring_a * 255.0), 0, 255).astype(np.uint8)
        canvas.alpha_composite(Image.fromarray(rl, mode="RGBA"))
    elif "sym_nd_aircraft" in sprites:
        _paste_subpixel_center(canvas, sprites["sym_nd_aircraft"], float(ac_cfg.get("cx", cx)), float(ac_cfg.get("cy", cy)))

    # 10. Corner readouts
    _draw_corners()

    if hdg_fail:
        hf = layout.get("hdgRedFlag", {})
        _draw_nd_tracked(draw, float(hf.get("cx", 255.0)), float(hf.get("yBase", 161.0)), "HDG", f_mono_22, pal_c["red"], tracking=float(hf.get("tracking", -0.5)), align="center")
    if mode == "ROSE LS":
        if bool(state.get("locFail", False)):
            lf = layout.get("lsLocFlag", {})
            lx_f = float(lf.get("cx", 255.5))
            ly_f = float(lf.get("yBase", 340.0))
            draw.rectangle([lx_f - 28.0, ly_f - 20.0, lx_f + 28.0, ly_f + 4.0], fill=pal_c["bg"])
            _draw_nd_tracked(draw, lx_f, ly_f, "LOC", f_mono_22, pal_c["red"], tracking=0.0, align="center")
        if bool(state.get("gsFail", False)):
            gf = layout.get("lsGsFlag", {})
            gx_f = float(gf.get("cx", 499.5))
            gy_f = float(gf.get("cy", 255.5))
            step_y = float(gf.get("stepY", 22.0))
            draw.rectangle([gx_f - 10.0, gy_f - step_y - 11.0, gx_f + 10.0, gy_f + step_y + 11.0], fill=pal_c["bg"])
            for idx, ch_s in enumerate(("G", "/", "S")):
                _draw_nd_tracked(draw, gx_f, gy_f + (idx - 1) * step_y + 8.0, ch_s, f_mono_20, pal_c["red"], tracking=0.0, align="center")
    _draw_center_msg()
    return canvas


def _write_nd_dark_sheets(
    textures: dict[str, Image.Image],
    qa_out: Path,
) -> list[Path]:
    outputs: list[Path] = []
    dark_bg = (14, 18, 24, 255)
    for key, fname, max_dim in (
        ("compassRose", "qa_compassrose_dark.png", 512),
        ("arcCompassRose", "qa_arccompassrose_dark.png", 1024),
        ("symbolAtlas", "qa_symbolatlas_dark.png", 512),
    ):
        img = textures.get(key)
        if img is None:
            continue
        show = img
        if max(show.size) > max_dim:
            show = show.resize((max_dim, max_dim), Image.Resampling.LANCZOS)
        bg = Image.new("RGBA", show.size, dark_bg)
        bg.alpha_composite(show)
        p = qa_out / fname
        bg.convert("RGB").save(p)
        outputs.append(p)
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
    spec_id = str(spec.get("id", "")).lower()
    is_pfd = spec_id == "pfd"
    is_nd = str(spec.get("instrument", "")).upper() == "ND" or spec_id == "nd"
    scenarios = spec.get("qaScenarios", [])
    rois = spec.get("qaRois", [])
    report_entries: list[dict] = []
    for sc in scenarios:
        name = sc["name"]
        if is_nd:
            comp = compose_nd_scenario(sc["state"], spec, textures, sprites_by_name, metrics, font_dir=font_dir)
        elif is_pfd:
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

    if is_nd:
        outputs.extend(_write_nd_dark_sheets(textures, qa_out))
    elif is_pfd:
        outputs.extend(_write_pfd_dark_sheets(textures, qa_out))
    return outputs
