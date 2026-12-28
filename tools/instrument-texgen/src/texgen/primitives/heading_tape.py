from __future__ import annotations

from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw

from texgen.fonts import load_font
from texgen.postprocess import finalize_rgba, parse_hex_color, verify_repeat_u_seam


def _draw_wrapped_rect_v(
    draw: ImageDraw.ImageDraw,
    x: float,
    y0: float,
    y1: float,
    half_w: float,
    w_hi: float,
    fill: tuple[int, int, int, int],
) -> None:
    for offset in (-w_hi, 0.0, w_hi):
        draw.rectangle([x + offset - half_w, y0, x + offset + half_w, y1], fill=fill)


def _draw_wrapped_text_h(
    draw: ImageDraw.ImageDraw,
    cx: float,
    cy: float,
    w_hi: float,
    text: str,
    font,
    fill: tuple[int, int, int, int],
    anchor: str = "mm",
) -> None:
    for offset in (-w_hi, 0.0, w_hi):
        draw.text((cx + offset, cy), text, font=font, fill=fill, anchor=anchor)


def generate_heading_tape(
    cfg: dict,
    palette: dict[str, str],
    supersample: int,
    bleed_iterations: int,
    font_dir: Path | None = None,
) -> tuple[Image.Image, dict]:
    width = int(cfg.get("width", 4096))
    height = int(cfg.get("height", 64))
    display_px_per_deg = float(cfg.get("pxPerDeg", 9.7333))
    visible_width_px = float(cfg.get("visibleWidthPx", 239.33))

    major_tick_step = int(cfg.get("majorTickStepDeg", 10))
    minor_tick_step = int(cfg.get("minorTickStepDeg", 5))
    big_label_step = int(cfg.get("bigLabelStepDeg", 30))

    top_line_enabled = bool(cfg.get("topLineEnabled", True))
    top_line_thickness = float(cfg.get("topLineThicknessPx", 4.0))
    major_tick_len = float(cfg.get("majorTickLenPx", 20.0))
    minor_tick_len = float(cfg.get("minorTickLenPx", 10.0))
    tick_thickness = float(cfg.get("tickThicknessPx", 4.0))

    major_font_px = int(cfg.get("majorFontSizePx", 38))
    minor_font_px = int(cfg.get("minorFontSizePx", 28))
    font_style = str(cfg.get("fontStyle", "regular"))
    label_center_y = float(cfg.get("labelCenterYPx", height * 0.68))

    s = supersample
    w_hi, h_hi = width * s, height * s
    img_hi = Image.new("RGBA", (w_hi, h_hi), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img_hi)

    white = parse_hex_color(palette.get("white", "#FFFFFF"))
    font_big = load_font(font_style, major_font_px * s, font_dir=font_dir)
    font_small = load_font(font_style, minor_font_px * s, font_dir=font_dir)

    if top_line_enabled:
        draw.rectangle([0, 0, w_hi, top_line_thickness * s], fill=white)

    half_w = tick_thickness * 0.5 * s
    px_per_deg_hi = w_hi / 360.0

    for deg in range(0, 360, minor_tick_step):
        x = deg * px_per_deg_hi
        if deg % major_tick_step == 0:
            _draw_wrapped_rect_v(draw, x, 0.0, major_tick_len * s, half_w, w_hi, white)
            label = str(deg // 10)
            use_font = font_big if (deg % big_label_step == 0) else font_small
            _draw_wrapped_text_h(draw, x, label_center_y * s, w_hi, label, use_font, white, anchor="mm")
        else:
            _draw_wrapped_rect_v(draw, x, 0.0, minor_tick_len * s, half_w, w_hi, white)

    img = finalize_rgba(img_hi, s, bleed_iterations=bleed_iterations)
    arr = np.asarray(img, dtype=np.uint8)
    seam_info = verify_repeat_u_seam(arr)

    visible_span_u = (visible_width_px / display_px_per_deg) / 360.0
    metrics = {
        "HdgTexWidth": width,
        "HdgTexHeight": height,
        "HdgPxPerDeg": display_px_per_deg,
        "HdgVisibleWidthPx": visible_width_px,
        "HdgVisibleSpanU": visible_span_u,
        "_seamCheck": seam_info,
    }
    return img, metrics
