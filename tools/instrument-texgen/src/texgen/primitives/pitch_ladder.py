"""Pitch ladder texture generator (transparent RGBA, -90..+90 deg, Unity UV metrics)."""

from __future__ import annotations

from pathlib import Path
from PIL import Image, ImageDraw

from texgen.fonts import load_font
from texgen.postprocess import finalize_rgba, parse_hex_color


def _draw_outlined_text(
    draw: ImageDraw.ImageDraw,
    pos: tuple[float, float],
    text: str,
    font,
    fill: tuple[int, int, int, int],
    outline: tuple[int, int, int, int],
    outline_px: int,
    anchor: str = "rm",
) -> None:
    x, y = pos
    draw.text(
        (x, y),
        text,
        font=font,
        fill=fill,
        anchor=anchor,
        stroke_width=outline_px,
        stroke_fill=outline,
    )


def generate_pitch_ladder(
    cfg: dict,
    palette: dict[str, str],
    supersample: int,
    bleed_iterations: int,
    font_dir: Path | None = None,
) -> tuple[Image.Image, dict]:
    """Generate a transparent pitch ladder texture centered at 0 deg (v = 0.5)."""
    width = int(cfg.get("width", 512))
    height = int(cfg.get("height", 2048))
    min_deg = float(cfg.get("minDeg", -90.0))
    max_deg = float(cfg.get("maxDeg", 90.0))
    normal_max_deg = float(cfg.get("normalMaxDeg", 30.0))
    px_per_deg = float(cfg.get("pxPerDeg", 9.2))
    label_sides = str(cfg.get("labelSides", "left")).lower()  # "left", "both", "none"
    label_step = int(cfg.get("labelStepDeg", 10))
    font_size = int(cfg.get("fontSizePx", 22))
    font_style = str(cfg.get("fontStyle", "regular"))
    stroke_10 = float(cfg.get("strokeMajorPx", 3.0))
    stroke_5 = float(cfg.get("strokeMidPx", 2.5))
    stroke_25 = float(cfg.get("strokeMinorPx", 2.5))
    half_len_10 = float(cfg.get("halfLenMajorPx", 34.0))
    half_len_5 = float(cfg.get("halfLenMidPx", 18.0))
    half_len_25 = float(cfg.get("halfLenMinorPx", 9.5))
    label_gap = float(cfg.get("labelGapPx", 12.0))
    outline_px = int(cfg.get("textOutlinePx", 1))
    chevron_degrees = [float(d) for d in cfg.get("chevronDegrees", [40, 55, 70])]
    chevron_half_w = float(cfg.get("chevronHalfWidthPx", 36.0))
    chevron_height = float(cfg.get("chevronHeightPx", 28.0))
    chevron_thickness = float(cfg.get("chevronThicknessPx", 12.0))
    chevron_stroke = float(cfg.get("chevronStrokePx", 2.8))

    s = supersample
    w_hi, h_hi = width * s, height * s
    cx = w_hi * 0.5
    cy_zero = h_hi * 0.5

    img_hi = Image.new("RGBA", (w_hi, h_hi), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img_hi)

    white = parse_hex_color(palette.get("white", "#FFFFFF"))
    red = parse_hex_color(palette.get("red", "#FC0019"))
    outline_col = (0, 0, 0, 210)
    font = load_font(font_style, font_size * s, font_dir=font_dir)

    # Draw 2.5 deg increments from -normalMaxDeg to +normalMaxDeg (skip 0; horizon is drawn in shader)
    total_steps = int(round(normal_max_deg / 2.5))
    for k in range(-total_steps, total_steps + 1):
        if k == 0:
            continue
        deg = k * 2.5
        if deg < min_deg or deg > max_deg:
            continue
        y = cy_zero - deg * px_per_deg * s

        abs_k = abs(k)
        if abs_k % 4 == 0:  # 10 deg
            half_len = half_len_10 * s
            lw = max(1, int(round(stroke_10 * s)))
        elif abs_k % 2 == 0:  # 5 deg
            half_len = half_len_5 * s
            lw = max(1, int(round(stroke_5 * s)))
        else:  # 2.5 deg
            half_len = half_len_25 * s
            lw = max(1, int(round(stroke_25 * s)))

        draw.line([(cx - half_len, y), (cx + half_len, y)], fill=white, width=lw)

        # Draw subtle dark halo behind white tick for high contrast? Keep crisp clean line matching EIS2.
        abs_deg_int = int(round(abs(deg)))
        if abs_k % 4 == 0 and abs_deg_int % label_step == 0 and label_sides != "none":
            label_text = str(abs_deg_int)
            if label_sides in ("left", "both"):
                _draw_outlined_text(
                    draw,
                    (cx - half_len - label_gap * s, y),
                    label_text,
                    font,
                    white,
                    outline_col,
                    outline_px * s,
                    anchor="rm",
                )
            if label_sides == "both":
                _draw_outlined_text(
                    draw,
                    (cx + half_len + label_gap * s, y),
                    label_text,
                    font,
                    white,
                    outline_col,
                    outline_px * s,
                    anchor="lm",
                )

    # Hollow red-outlined broad V-arrowheads beyond +/-30 deg pointing toward horizon
    cw = chevron_half_w * s
    ch = chevron_height * s
    ct = min(chevron_thickness * s, ch * 0.85)
    # Horizontal top-cap width matched to wall slope so inner & outer walls stay parallel
    arm_w = ct * (cw / max(ch, 1.0))
    clw = max(2, int(round(chevron_stroke * s)))
    for mag in chevron_degrees:
        for sign in (1.0, -1.0):
            deg = sign * mag
            if deg < min_deg or deg > max_deg:
                continue
            y = cy_zero - deg * px_per_deg * s
            if sign > 0:
                # Nose too high -> broad chevron pointing DOWN toward horizon (+y)
                pts = [
                    (cx, y + ch * 0.5),
                    (cx + cw, y - ch * 0.5),
                    (cx + cw - arm_w, y - ch * 0.5),
                    (cx, y + ch * 0.5 - ct),
                    (cx - cw + arm_w, y - ch * 0.5),
                    (cx - cw, y - ch * 0.5),
                ]
            else:
                # Nose too low -> broad chevron pointing UP toward horizon (-y)
                pts = [
                    (cx, y - ch * 0.5),
                    (cx + cw, y + ch * 0.5),
                    (cx + cw - arm_w, y + ch * 0.5),
                    (cx, y - ch * 0.5 + ct),
                    (cx - cw + arm_w, y + ch * 0.5),
                    (cx - cw, y + ch * 0.5),
                ]
            draw.polygon(pts, fill=(0, 0, 0, 0))
            draw.line(pts + [pts[0]], fill=red, width=clw, joint="curve")

    img = finalize_rgba(img_hi, s, bleed_iterations=bleed_iterations)

    uv_per_deg = px_per_deg / float(height)
    metrics = {
        "PitchTexWidth": width,
        "PitchTexHeight": height,
        "PitchMinDeg": min_deg,
        "PitchMaxDeg": max_deg,
        "PitchUvAtZero": 0.5,
        "PitchUvPerDeg": uv_per_deg,
        "PitchVisibleTopDeg": float(cfg.get("visibleTopDeg", 15.0)),
        "PitchVisibleBottomDeg": float(cfg.get("visibleBottomDeg", -17.5)),
    }
    return img, metrics
