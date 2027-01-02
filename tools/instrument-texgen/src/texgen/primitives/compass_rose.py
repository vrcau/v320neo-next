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
