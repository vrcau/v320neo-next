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


def _eval_knots(deg: float, knots: list[tuple[float, float]]) -> float:
    if len(knots) < 2:
        return 0.0
    if deg <= knots[0][0]:
        d0, p0 = knots[0]
        d1, p1 = knots[1]
        slope = (p1 - p0) / max(1e-6, abs(d1 - d0)) if d1 >= d0 else (p0 - p1) / max(1e-6, abs(d0 - d1))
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


def _pitch_deg_to_px(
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


def _normalize_knots(raw) -> list[tuple[float, float]] | None:
    if not isinstance(raw, list) or len(raw) < 2:
        return None
    pts = [(float(d), float(p)) for d, p in raw]
    pts.sort(key=lambda item: item[0])
    return pts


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
    knots = _normalize_knots(cfg.get("pitchKnots"))
    pos_knots = _normalize_knots(cfg.get("pitchKnotsPos"))
    neg_knots = _normalize_knots(cfg.get("pitchKnotsNeg"))
    neg_minor_min_deg = float(cfg["negMinorMinDeg"]) if "negMinorMinDeg" in cfg else None
    per_deg_half_len = {str(k): float(v) for k, v in cfg.get("perDegHalfLen", {}).items()}
    per_deg_label_gap = {str(k): float(v) for k, v in cfg.get("perDegLabelGap", {}).items()}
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
        abs_k = abs(k)
        if neg_minor_min_deg is not None and deg < neg_minor_min_deg:
            if deg != -15.0 and abs_k % 4 != 0:
                continue
        y = cy_zero - _pitch_deg_to_px(deg, knots, px_per_deg, pos_knots, neg_knots) * s

        abs_deg_int = int(round(abs(deg)))
        if abs_k % 4 == 0:  # 10 deg
            half_len = per_deg_half_len.get(str(abs_deg_int), half_len_10) * s
            lw = max(1, int(round(stroke_10 * s)))
        elif abs_k % 2 == 0:  # 5 deg
            half_len = half_len_5 * s
            lw = max(1, int(round(stroke_5 * s)))
        else:  # 2.5 deg
            half_len = half_len_25 * s
            lw = max(1, int(round(stroke_25 * s)))

        draw.line([(cx - half_len, y), (cx + half_len, y)], fill=white, width=lw)

        if abs_k % 4 == 0 and abs_deg_int % label_step == 0 and label_sides != "none":
            label_text = str(abs_deg_int)
            gap_px = per_deg_label_gap.get(str(abs_deg_int), label_gap) * s
            if label_sides in ("left", "both"):
                _draw_outlined_text(
                    draw,
                    (cx - half_len - gap_px, y),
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
                    (cx + half_len + gap_px, y),
                    label_text,
                    font,
                    white,
                    outline_col,
                    outline_px * s,
                    anchor="lm",
                )

    extra_major_degrees = [float(d) for d in cfg.get("extraMajorDegrees", [])]
    for mag in extra_major_degrees:
        abs_deg_int = int(round(abs(mag)))
        gap_px = per_deg_label_gap.get(str(abs_deg_int), label_gap) * s
        for sign in (1.0, -1.0):
            deg = sign * mag
            if deg < min_deg or deg > max_deg:
                continue
            y = cy_zero - _pitch_deg_to_px(deg, knots, px_per_deg, pos_knots, neg_knots) * s
            half_len = per_deg_half_len.get(str(abs_deg_int), half_len_10) * s
            lw = max(1, int(round(stroke_10 * s)))
            draw.line([(cx - half_len, y), (cx + half_len, y)], fill=white, width=lw)
            if label_sides != "none":
                label_text = str(abs_deg_int)
                if label_sides in ("left", "both"):
                    _draw_outlined_text(
                        draw,
                        (cx - half_len - gap_px, y),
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
                        (cx + half_len + gap_px, y),
                        label_text,
                        font,
                        white,
                        outline_col,
                        outline_px * s,
                        anchor="lm",
                    )

    # Excessive-attitude hollow chevrons & optional notched-base triangle beyond +/-30 deg
    default_chevron_half_w = float(cfg.get("chevronHalfWidthPx", 34.0))
    default_chevron_height = float(cfg.get("chevronHeightPx", 26.0))
    default_chevron_thickness = float(cfg.get("chevronThicknessPx", 12.0))
    default_chevron_stroke = float(cfg.get("chevronStrokePx", 2.8))

    chevron_specs: list[dict]
    if isinstance(cfg.get("chevrons"), list):
        chevron_specs = list(cfg["chevrons"])
    else:
        chevron_specs = [
            {
                "deg": float(d),
                "shape": "chevron",
                "halfWidthPx": default_chevron_half_w,
                "heightPx": default_chevron_height,
                "apexThicknessPx": default_chevron_thickness,
                "strokePx": default_chevron_stroke,
            }
            for d in cfg.get("chevronDegrees", [35, 50, 70])
        ]

    for entry in chevron_specs:
        mag = float(entry["deg"])
        shape = str(entry.get("shape", "chevron")).lower()
        cw = float(entry.get("halfWidthPx", default_chevron_half_w)) * s
        ch = float(entry.get("heightPx", default_chevron_height)) * s
        at = min(float(entry.get("apexThicknessPx", entry.get("thicknessPx", default_chevron_thickness))) * s, ch * 0.85)
        clw = max(2, int(round(float(entry.get("strokePx", default_chevron_stroke)) * s)))

        for sign in (1.0, -1.0):
            deg = sign * mag
            if deg < min_deg or deg > max_deg:
                continue
            y = cy_zero - _pitch_deg_to_px(deg, knots, px_per_deg, pos_knots, neg_knots) * s

            if shape == "notched_triangle":
                bt = float(entry.get("baseThicknessPx", 12.0)) * s
                nw = float(entry.get("notchHalfWidthPx", 10.5)) * s
                inner_base_x = cw * max(0.0, (ch - bt - at) / max(ch, 1.0))
                if inner_base_x <= nw:
                    raise ValueError(
                        f"notched_triangle at deg={mag} folds over: inner_base_x={inner_base_x/s:.1f} <= notchHalfWidthPx={nw/s:.1f}"
                    )
                if sign > 0:
                    # Nose too high -> notched triangle pointing DOWN toward horizon (+y)
                    y_apex = y + ch * 0.5
                    y_base = y - ch * 0.5
                    pts = [
                        (cx, y_apex),
                        (cx + cw, y_base),
                        (cx + nw, y_base),
                        (cx + nw, y_base + bt),
                        (cx + inner_base_x, y_base + bt),
                        (cx, y_apex - at),
                        (cx - inner_base_x, y_base + bt),
                        (cx - nw, y_base + bt),
                        (cx - nw, y_base),
                        (cx - cw, y_base),
                    ]
                else:
                    # Nose too low -> notched triangle pointing UP toward horizon (-y)
                    y_apex = y - ch * 0.5
                    y_base = y + ch * 0.5
                    pts = [
                        (cx, y_apex),
                        (cx + cw, y_base),
                        (cx + nw, y_base),
                        (cx + nw, y_base - bt),
                        (cx + inner_base_x, y_base - bt),
                        (cx, y_apex + at),
                        (cx - inner_base_x, y_base - bt),
                        (cx - nw, y_base - bt),
                        (cx - nw, y_base),
                        (cx - cw, y_base),
                    ]
            else:
                # Parallel-walled fat hollow V-arrowhead
                arm_w = at * (cw / max(ch, 1.0))
                if sign > 0:
                    # Nose too high -> chevron pointing DOWN toward horizon (+y)
                    pts = [
                        (cx, y + ch * 0.5),
                        (cx + cw, y - ch * 0.5),
                        (cx + cw - arm_w, y - ch * 0.5),
                        (cx, y + ch * 0.5 - at),
                        (cx - cw + arm_w, y - ch * 0.5),
                        (cx - cw, y - ch * 0.5),
                    ]
                else:
                    # Nose too low -> chevron pointing UP toward horizon (-y)
                    pts = [
                        (cx, y - ch * 0.5),
                        (cx + cw, y + ch * 0.5),
                        (cx + cw - arm_w, y + ch * 0.5),
                        (cx, y - ch * 0.5 + at),
                        (cx - cw + arm_w, y + ch * 0.5),
                        (cx - cw, y + ch * 0.5),
                    ]

            draw.polygon(pts, fill=(0, 0, 0, 0))
            draw.line(pts + [pts[0]], fill=red, width=clw, joint="curve")

    img = finalize_rgba(img_hi, s, bleed_iterations=bleed_iterations)

    uv_per_deg = px_per_deg / float(height)
    metrics: dict[str, int | float] = {
        "PitchTexWidth": width,
        "PitchTexHeight": height,
        "PitchMinDeg": min_deg,
        "PitchMaxDeg": max_deg,
        "PitchUvAtZero": 0.5,
        "PitchUvPerDeg": uv_per_deg,
        "PitchVisibleTopDeg": float(cfg.get("visibleTopDeg", 15.0)),
        "PitchVisibleBottomDeg": float(cfg.get("visibleBottomDeg", -17.5)),
    }
    if pos_knots:
        metrics["PitchPosKnotCount"] = len(pos_knots)
        for idx, (kd, kp) in enumerate(pos_knots):
            metrics[f"PitchPosKnotDeg{idx}"] = kd
            metrics[f"PitchPosKnotPx{idx}"] = kp
    if neg_knots:
        metrics["PitchNegKnotCount"] = len(neg_knots)
        for idx, (kd, kp) in enumerate(neg_knots):
            metrics[f"PitchNegKnotDeg{idx}"] = kd
            metrics[f"PitchNegKnotPx{idx}"] = kp
    if knots:
        metrics["PitchKnotCount"] = len(knots)
        for idx, (kd, kp) in enumerate(knots):
            metrics[f"PitchKnotDeg{idx}"] = kd
            metrics[f"PitchKnotPx{idx}"] = kp
    return img, metrics
