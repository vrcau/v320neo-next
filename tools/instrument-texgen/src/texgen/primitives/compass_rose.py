"""Clean-room 360-degree rotating compass rose texture generator for ND."""

from __future__ import annotations

import math
from pathlib import Path
from PIL import Image, ImageDraw
import numpy as np

from texgen.fonts import load_font
from texgen.postprocess import finalize_rgba, parse_hex_color


def generate_compass_rose(
    cfg: dict,
    palette: dict[str, str],
    supersample: int,
    bleed_iterations: int,
    font_dir: Path | None = None,
) -> tuple[Image.Image, dict[str, int | float]]:
    """Render a transparent-background 360-degree white compass rose with 5/10 deg outward ticks and tangent digits."""
    width = int(cfg.get("width", 1024))
    height = int(cfg.get("height", 1024))
    logical_size = float(cfg.get("logicalSize", 512.0))
    scale = width / logical_size
    s = max(1, int(cfg.get("supersample", min(supersample, 2))))

    ws, hs = width * s, height * s
    cx, cy = ws * 0.5, hs * 0.5
    px_scale = scale * s

    outer_r_logical = float(cfg.get("outerRadiusPx", 166.5))
    inner_r_logical = float(cfg.get("innerRingRadiusPx", 83.25))
    ring_stroke_logical = float(cfg.get("ringStrokePx", 1.5))
    tick5_len_logical = float(cfg.get("tick5LenPx", 3.8))
    tick5_stroke_logical = float(cfg.get("tick5StrokePx", 1.35))
    tick10_len_logical = float(cfg.get("tick10LenPx", 7.5))
    tick10_stroke_logical = float(cfg.get("tick10StrokePx", 1.5))
    digit_r_logical = float(cfg.get("digitRadiusPx", 187.5))
    digit_font_logical = float(cfg.get("digitFontSizePx", 15.5))
    digit_style = str(cfg.get("digitFontStyle", "regular"))

    white = parse_hex_color(palette.get("white", "#FFFFFF"))

    img = Image.new("RGBA", (ws, hs), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)

    r_out = outer_r_logical * px_scale
    ring_w = ring_stroke_logical * px_scale
    yy, xx = np.mgrid[0:hs, 0:ws].astype(np.float32)
    dist = np.hypot(xx - (cx - 0.5), yy - (cy - 0.5))
    ring_a = np.clip(0.5 - (np.abs(dist - r_out) - ring_w * 0.5), 0.0, 1.0)
    ring_layer = np.zeros((hs, ws, 4), dtype=np.uint8)
    ring_layer[..., 0] = white[0]
    ring_layer[..., 1] = white[1]
    ring_layer[..., 2] = white[2]
    ring_layer[..., 3] = np.clip(np.round(ring_a * white[3]), 0, 255).astype(np.uint8)
    img.alpha_composite(Image.fromarray(ring_layer, mode="RGBA"))

    t5_w = max(1, int(round(tick5_stroke_logical * px_scale)))
    t10_w = max(1, int(round(tick10_stroke_logical * px_scale)))
    for deg in range(0, 360, 5):
        rad = math.radians(deg)
        sin_a, cos_a = math.sin(rad), math.cos(rad)
        is_major = (deg % 10) == 0
        t_len = (tick10_len_logical if is_major else tick5_len_logical) * px_scale
        t_w = t10_w if is_major else t5_w
        r0 = r_out - 0.3 * px_scale
        r1 = r_out + t_len
        draw.line(
            [(cx + sin_a * r0, cy - cos_a * r0), (cx + sin_a * r1, cy - cos_a * r1)],
            fill=white,
            width=t_w,
        )

    font_hi = load_font(digit_style, int(round(digit_font_logical * px_scale)), font_dir=font_dir)
    digit_r = digit_r_logical * px_scale
    for deg in range(0, 360, 30):
        label = str(deg // 10)
        pad_box = int(round(digit_font_logical * px_scale * 2.8))
        if pad_box % 2 != 0:
            pad_box += 1
        tile = Image.new("RGBA", (pad_box, pad_box), (0, 0, 0, 0))
        td = ImageDraw.Draw(tile)
        td.text((pad_box * 0.5, pad_box * 0.5), label, font=font_hi, fill=white, anchor="mm")
        rot = tile.rotate(-deg, resample=Image.Resampling.BICUBIC, expand=False)
        rad = math.radians(deg)
        dx = cx + math.sin(rad) * digit_r - pad_box * 0.5
        dy = cy - math.cos(rad) * digit_r - pad_box * 0.5
        img.alpha_composite(rot, (int(round(dx)), int(round(dy))))

    out = finalize_rgba(img, s, bleed_iterations=bleed_iterations)

    metrics: dict[str, int | float] = {
        "CompassTexWidth": width,
        "CompassTexHeight": height,
        "CompassCenterX": width * 0.5,
        "CompassCenterY": height * 0.5,
        "CompassOuterRadiusPx": outer_r_logical,
        "CompassInnerRadiusPx": inner_r_logical,
        "CompassRingStrokePx": ring_stroke_logical,
        "CompassTick5LenPx": tick5_len_logical,
        "CompassTick10LenPx": tick10_len_logical,
        "CompassDigitRadiusPx": digit_r_logical,
        "CompassDigitFontSizePx": digit_font_logical,
    }
    return out, metrics


def generate_arc_compass_rose(
    cfg: dict,
    palette: dict[str, str],
    supersample: int,
    bleed_iterations: int,
    font_dir: Path | None = None,
) -> tuple[Image.Image, dict[str, int | float]]:
    """Render a full 360-degree enlarged white ARC compass rose with 5/10 deg ticks and dual-size tangent digits.

    All 10-degree digits align their bottom edges along digitRadiusPx so cardinal 30-degree
    multiples sit taller than minor 10-degree digits, matching EIS2 ARC geometry.
    """
    width = int(cfg.get("width", 2048))
    height = int(cfg.get("height", 2048))
    logical_size = float(cfg.get("logicalSize", 820.0))
    scale = width / logical_size
    s = max(1, int(cfg.get("supersample", 1)))

    ws, hs = width * s, height * s
    cx, cy = ws * 0.5, hs * 0.5
    px_scale = scale * s

    outer_r_logical = float(cfg.get("outerRadiusPx", 327.85))
    ring_stroke_logical = float(cfg.get("ringStrokePx", 1.33))
    tick5_len_logical = float(cfg.get("tick5LenPx", 9.71))
    tick5_stroke_logical = float(cfg.get("tick5StrokePx", 1.33))
    tick10_len_logical = float(cfg.get("tick10LenPx", 16.28))
    tick10_stroke_logical = float(cfg.get("tick10StrokePx", 1.33))
    digit_r_logical = float(cfg.get("digitRadiusPx", 352.6))
    cardinal_font_logical = float(cfg.get("digitCardinalFontPx", 22.0))
    minor_font_logical = float(cfg.get("digitMinorFontPx", 14.5))
    digit_style = str(cfg.get("digitFontStyle", "regular"))

    white = parse_hex_color(palette.get("white", "#FFFFFF"))

    img = Image.new("RGBA", (ws, hs), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)

    # Anti-aliased SDF outer circle computed row-band-wise to stay memory-light even at 4096x4096
    r_out = outer_r_logical * px_scale
    ring_w = ring_stroke_logical * px_scale
    ring_layer = np.zeros((hs, ws, 4), dtype=np.uint8)
    x_coord = (np.arange(ws, dtype=np.float32) - (cx - 0.5))[None, :]
    band = 256
    for y0 in range(0, hs, band):
        y1 = min(hs, y0 + band)
        y_coord = (np.arange(y0, y1, dtype=np.float32) - (cy - 0.5))[:, None]
        dist = np.hypot(x_coord, y_coord)
        ring_a = np.clip(0.5 - (np.abs(dist - r_out) - ring_w * 0.5), 0.0, 1.0)
        if np.any(ring_a > 0.0):
            chunk = ring_layer[y0:y1]
            chunk[..., 0] = white[0]
            chunk[..., 1] = white[1]
            chunk[..., 2] = white[2]
            chunk[..., 3] = np.clip(np.round(ring_a * white[3]), 0, 255).astype(np.uint8)
    img.alpha_composite(Image.fromarray(ring_layer, mode="RGBA"))

    # 5-degree minor and 10-degree major outward radial ticks
    t5_w = max(1, int(round(tick5_stroke_logical * px_scale)))
    t10_w = max(1, int(round(tick10_stroke_logical * px_scale)))
    for deg in range(0, 360, 5):
        rad = math.radians(deg)
        sin_a, cos_a = math.sin(rad), math.cos(rad)
        is_major = (deg % 10) == 0
        t_len = (tick10_len_logical if is_major else tick5_len_logical) * px_scale
        t_w = t10_w if is_major else t5_w
        r0 = r_out - 0.3 * px_scale
        r1 = r_out + t_len
        draw.line(
            [(cx + sin_a * r0, cy - cos_a * r0), (cx + sin_a * r1, cy - cos_a * r1)],
            fill=white,
            width=t_w,
        )

    # Every-10-degree tangent digits with bottom edges aligned on digitRadiusPx
    font_card = load_font(digit_style, int(round(cardinal_font_logical * px_scale)), font_dir=font_dir)
    font_minor = load_font(digit_style, int(round(minor_font_logical * px_scale)), font_dir=font_dir)
    digit_r = digit_r_logical * px_scale
    for deg in range(0, 360, 10):
        label = str(deg // 10)
        is_card = (deg % 30) == 0
        f_use = font_card if is_card else font_minor
        f_sz_px = (cardinal_font_logical if is_card else minor_font_logical) * px_scale
        pad_box = int(round(f_sz_px * 3.4))
        if pad_box % 2 != 0:
            pad_box += 1
        half_box = pad_box * 0.5
        tile = Image.new("RGBA", (pad_box, pad_box), (0, 0, 0, 0))
        td = ImageDraw.Draw(tile)
        # Anchor baseline bottom at tile center so rotation pivots around the bottom-edge midpoint
        bb = f_use.getbbox(label, anchor="ms")
        ink_h = float(bb[3] - bb[1])
        td.text((half_box, half_box), label, font=f_use, fill=white, anchor="ms")
        rot = tile.rotate(-deg, resample=Image.Resampling.BICUBIC, expand=False)
        rad = math.radians(deg)
        # Center of tile sits on digit_r so bottom edge aligns radially at digit_r_logical
        _ = ink_h
        dx = cx + math.sin(rad) * digit_r - half_box
        dy = cy - math.cos(rad) * digit_r - half_box
        img.alpha_composite(rot, (int(round(dx)), int(round(dy))))

    out = finalize_rgba(img, s, bleed_iterations=bleed_iterations)

    metrics: dict[str, int | float] = {
        "ArcCompassTexWidth": width,
        "ArcCompassTexHeight": height,
        "ArcCompassLogicalSize": logical_size,
        "ArcCompassCenterX": width * 0.5,
        "ArcCompassCenterY": height * 0.5,
        "ArcCompassOuterRadiusPx": outer_r_logical,
        "ArcCompassRingStrokePx": ring_stroke_logical,
        "ArcCompassTick5LenPx": tick5_len_logical,
        "ArcCompassTick10LenPx": tick10_len_logical,
        "ArcCompassDigitRadiusPx": digit_r_logical,
        "ArcCompassDigitCardinalFontPx": cardinal_font_logical,
        "ArcCompassDigitMinorFontPx": minor_font_logical,
    }
    return out, metrics
