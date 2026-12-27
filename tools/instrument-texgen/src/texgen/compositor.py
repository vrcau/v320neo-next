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

    # Rotate by roll angle
    rad = math.radians(roll_deg)
    s, c = math.sin(rad), math.cos(rad)
    rx = px * c - py * s
    ry = px * s + py * c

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

    # Sample pitch ladder texture (nearest/bilinear simple index)
    pl_arr = np.asarray(pitch_ladder, dtype=np.float32)
    pl_h, pl_w, _ = pl_arr.shape
    pl_u = (rx / float(pl_w)) + 0.5
    # Unity v = 0.5 + (deg_at_pixel) * uvPerDeg where deg_at_pixel = pitch_deg + ry / px_per_deg
    pl_v = 0.5 + (pitch_deg + ry / px_per_deg) * float(pitch_metrics["PitchUvPerDeg"])
    in_bounds = (pl_u >= 0.0) & (pl_u <= 1.0) & (pl_v >= 0.0) & (pl_v <= 1.0)
    sx = np.clip(np.round(pl_u * (pl_w - 1)).astype(np.int32), 0, pl_w - 1)
    sy = np.clip(np.round((1.0 - pl_v) * (pl_h - 1)).astype(np.int32), 0, pl_h - 1)
    sampled = pl_arr[sy, sx]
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
    th, tw, _ = drum_arr.shape
    u_lin = np.linspace(strip_min_u + 0.5 / tw, strip_max_u - 0.5 / tw, out_w, dtype=np.float32)
    v_lin = center_phase + np.linspace(0.5, -0.5, out_h, dtype=np.float32) * visible_span_repeat
    v_mod = np.mod(v_lin, 1.0)
    sx = np.clip(np.round(u_lin * (tw - 1)).astype(np.int32), 0, tw - 1)
    sy = np.clip(np.round((1.0 - v_mod) * (th - 1)).astype(np.int32), 0, th - 1)
    out = drum_arr[sy[:, None], sx[None, :]]
    return Image.fromarray(out, mode="RGBA")


def compose_isis_scenario(
    state: dict,
    spec: dict,
    textures: dict[str, Image.Image],
    sprites_by_name: dict[str, dict],
    metrics: dict,
    font_dir: Path | None = None,
) -> Image.Image:
    """Compose a 512x512 ISIS frame from generated textures matching the Unity shader design."""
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

    # 1) ADI barrel
    adi_l = layout["adi"]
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
    )
    _alpha_composite_into(canvas, adi_img, adi_l["x"], adi_l["y"])

    atlas = textures["symbolAtlas"]

    # 2) Roll scale arc (fixed) & roll index/slip
    if "sym_roll_scale_arc" in sprites_by_name:
        arc = _sprite_from_atlas(atlas, sprites_by_name["sym_roll_scale_arc"])
        adi_cx = adi_l["x"] + adi_l["w"] * 0.5
        _alpha_composite_into(canvas, arc, adi_cx - arc.width * 0.5, adi_l["y"] + 4)

    if "sym_roll_index" in sprites_by_name:
        ri = _sprite_from_atlas(atlas, sprites_by_name["sym_roll_index"])
        adi_cx = adi_l["x"] + adi_l["w"] * 0.5
        _alpha_composite_into(canvas, ri, adi_cx - ri.width * 0.5, adi_l["y"] + 28)

    # 3) Speed tape slice
    spd_l = layout["speedTape"]
    st_arr = np.asarray(textures["speedTape"], dtype=np.uint8)
    st_h, st_w, _ = st_arr.shape
    v_center = float(metrics["SpdUvAtMin"]) + (ias_kt - float(metrics["SpdMinKt"])) * float(metrics["SpdUvPerKt"])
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
        _alpha_composite_into(canvas, tri, adi_l["x"], adi_l["y"] + adi_l["h"] * 0.5 - tri.height * 0.5 + 14)

    # 4) Altitude tape ticks (Strip 0) + pooled 500ft labels
    alt_l = layout["altTape"]
    drum_arr = np.asarray(textures["altTapeDrum"], dtype=np.uint8)
    alt_phase = (alt_ft / float(metrics["AltFeetPerRepeat"]))
    vis_rep = float(alt_l["h"]) / (5.0 * float(metrics["AltPxPer100Ft"]))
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

    # 500ft labels (e.g. 355, 360, 365)
    alt_font = load_font("mono", 25, font_dir=font_dir)
    white = parse_hex_color(pal["white"])
    alt_center_y = alt_l["y"] + alt_l["h"] * 0.5 + 14
    base_500 = int(math.floor(alt_ft / 500.0)) * 500
    px_per_ft = float(metrics["AltPxPer100Ft"]) / 100.0
    for off in range(-2, 3):
        val = base_500 + off * 500
        ly = alt_center_y - (val - alt_ft) * px_per_ft
        if alt_l["y"] + 8 <= ly <= alt_l["y"] + alt_l["h"] - 8:
            lbl = f"{abs(val) // 100:03d}"
            draw.text((alt_l["x"] + 28, ly), lbl, font=alt_font, fill=white, anchor="lm")

    # 5) Optional LS LOC/GS bars + magenta diamonds
    if ls_on:
        adi_cx = adi_l["x"] + adi_l["w"] * 0.5
        if "sym_ls_loc_bar" in sprites_by_name:
            lbar = _sprite_from_atlas(atlas, sprites_by_name["sym_ls_loc_bar"])
            lx = adi_cx - lbar.width * 0.5
            ly = adi_l["y"] + adi_l["h"] - 36
            _alpha_composite_into(canvas, lbar, lx, ly)
            if "sym_ls_diamond_full" in sprites_by_name:
                dia = _sprite_from_atlas(atlas, sprites_by_name["sym_ls_diamond_full"])
                dx = adi_cx + max(-2.0, min(2.0, loc_dots)) * 40.0 - dia.width * 0.5
                dy = ly + lbar.height * 0.5 - dia.height * 0.5
                _alpha_composite_into(canvas, dia, dx, dy)
        if "sym_ls_gs_bar" in sprites_by_name:
            gbar = _sprite_from_atlas(atlas, sprites_by_name["sym_ls_gs_bar"])
            gx = adi_l["x"] + adi_l["w"] - 78
            gy = adi_center_y = adi_l["y"] + adi_l["h"] * 0.5 - gbar.height * 0.5 + 14
            _alpha_composite_into(canvas, gbar, gx, gy)
            if "sym_ls_diamond_full" in sprites_by_name:
                dia = _sprite_from_atlas(atlas, sprites_by_name["sym_ls_diamond_full"])
                dx = gx + gbar.width * 0.5 - dia.width * 0.5
                dy = gy + gbar.height * 0.5 - max(-2.0, min(2.0, gs_dots)) * 40.0 - dia.height * 0.5
                _alpha_composite_into(canvas, dia, dx, dy)

    # 6) Fixed aircraft symbol
    if "sym_aircraft_fixed" in sprites_by_name:
        ac = _sprite_from_atlas(atlas, sprites_by_name["sym_aircraft_fixed"])
        adi_cx = adi_l["x"] + adi_l["w"] * 0.5
        _alpha_composite_into(canvas, ac, adi_cx - ac.width * 0.5, alt_center_y - 10)

    # 7) Stepped yellow altitude readout box + high digits + 20ft rolling drum
    if "sym_alt_box_yellow" in sprites_by_name:
        abox = _sprite_from_atlas(atlas, sprites_by_name["sym_alt_box_yellow"])
        bx = alt_l["x"] - 62
        by = alt_center_y - abox.height * 0.5
        _alpha_composite_into(canvas, abox, bx, by)

        green = parse_hex_color(pal["green"])
        big_font = load_font("mono", 38, font_dir=font_dir)
        hi_val = int(math.floor(abs(alt_ft) / 100.0))
        hi_text = str(hi_val)
        draw.text((bx + 80, alt_center_y), hi_text, font=big_font, fill=green, anchor="rm")

        drum_phase = (alt_ft % 100.0) / 100.0
        drum_img = _sample_repeat_v_strip(
            drum_arr,
            float(metrics["AltDrum20MinU"]),
            float(metrics["AltDrum20MaxU"]),
            drum_phase,
            0.38,
            48,
            46,
        )
        _alpha_composite_into(canvas, drum_img, bx + 88, by + 6)

    # 8) Bottom Mach & Baro text
    cyan = parse_hex_color(pal["cyan"])
    green = parse_hex_color(pal["green"])
    bot_font = load_font("mono", 34, font_dir=font_dir)
    if mach is not None and float(mach) > 0.50:
        draw.text((44, 466), f".{int(round(float(mach) * 100)):02d}", font=bot_font, fill=green, anchor="lm")
    draw.text((246, 466), baro, font=bot_font, fill=cyan, anchor="mm")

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
