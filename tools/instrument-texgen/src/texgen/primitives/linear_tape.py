"""Linear vertical tape generator (e.g., ISIS/PFD speed tape) with safe margins."""

from __future__ import annotations

from pathlib import Path
from PIL import Image, ImageDraw

from texgen.fonts import load_font
from texgen.postprocess import finalize_rgba, parse_hex_color


def generate_linear_tape(
    cfg: dict,
    palette: dict[str, str],
    supersample: int,
    bleed_iterations: int,
    font_dir: Path | None = None,
) -> tuple[Image.Image, dict]:
    """Generate a vertical linear tape texture with configurable ticks, dots, and labels."""
    width = int(cfg.get("width", 256))
    height = int(cfg.get("height", 2048))
    min_val = float(cfg.get("minVal", 30.0))
    max_val = float(cfg.get("maxVal", 520.0))
    px_per_unit = float(cfg.get("pxPerUnit", 3.633))
    bottom_pad_px = float(cfg.get("bottomPadPx", 130.0))
    visible_height_px = float(cfg.get("visibleHeightPx", 332.0))

    label_step = int(cfg.get("labelStep", 20))
    major_tick_step = int(cfg.get("majorTickStep", 10))
    minor_dot_step = int(cfg.get("minorDotStep", 5))
    minor_dot_max_val = float(cfg.get("minorDotMaxVal", 250.0))
    label_dot_enabled = bool(cfg.get("labelDotEnabled", True))
    label_tick_enabled = bool(cfg.get("labelTickEnabled", False))
    zero_pad_digits = int(cfg.get("zeroPadDigits", 0))

    font_size = int(cfg.get("fontSizePx", 28))
    font_style = str(cfg.get("fontStyle", "mono"))
    tick_right_pad = float(cfg.get("rightEdgePadPx", 4.0))
    tick_width = float(cfg.get("majorTickWidthPx", 14.0))
    tick_thickness = float(cfg.get("majorTickThicknessPx", 3.2))
    dot_size = float(cfg.get("dotSizePx", 5.5))
    label_gap = float(cfg.get("labelGapPx", 6.0))
    default_edge_offset = tick_width if (label_tick_enabled and not label_dot_enabled) else dot_size
    text_right_edge = float(cfg.get("textRightEdgePx", width - tick_right_pad - default_edge_offset - label_gap))

    # Validate span fits cleanly inside texture with top safety padding
    needed_h = (max_val - min_val) * px_per_unit + bottom_pad_px + 80.0
    if needed_h > height:
        raise ValueError(
            f"Linear tape range [{min_val}, {max_val}] at {px_per_unit} px/unit requires >= {needed_h:.0f}px "
            f"(texture height is {height}px)"
        )

    s = supersample
    w_hi, h_hi = width * s, height * s
    img_hi = Image.new("RGBA", (w_hi, h_hi), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img_hi)

    white = parse_hex_color(palette.get("white", "#FFFFFF"))
    font = load_font(font_style, font_size * s, font_dir=font_dir)

    y_at_min = float(height) - bottom_pad_px
    right_x = (float(width) - tick_right_pad) * s

    dots_enabled = minor_dot_step > 0 and minor_dot_max_val > min_val
    step_i = minor_dot_step if minor_dot_step > 0 else max(1, major_tick_step)
    start_i = int(round(min_val))
    end_i = int(round(max_val))
    lw = max(1, int(round(tick_thickness * s)))

    for v in range(start_i, end_i + 1, step_i):
        y = (y_at_min - (float(v) - min_val) * px_per_unit) * s

        if v % label_step == 0:
            label_str = f"{v:0{zero_pad_digits}d}" if zero_pad_digits > 0 else str(v)
            draw.text(
                (text_right_edge * s, y),
                label_str,
                font=font,
                fill=white,
                anchor="rm",
            )
            if label_tick_enabled:
                draw.line([(right_x - tick_width * s, y), (right_x, y)], fill=white, width=lw)
            elif label_dot_enabled:
                hs = dot_size * 0.5 * s
                dot_cx = right_x - hs
                draw.rectangle([dot_cx - hs, y - hs, dot_cx + hs, y + hs], fill=white)
        elif v % major_tick_step == 0:
            draw.line([(right_x - tick_width * s, y), (right_x, y)], fill=white, width=lw)
        elif dots_enabled and float(v) <= minor_dot_max_val:
            hs = dot_size * 0.5 * s
            dot_cx = right_x - hs
            draw.rectangle([dot_cx - hs, y - hs, dot_cx + hs, y + hs], fill=white)

    img = finalize_rgba(img_hi, s, bleed_iterations=bleed_iterations)

    uv_at_min = bottom_pad_px / float(height)
    uv_per_unit = px_per_unit / float(height)
    visible_span_uv = visible_height_px / float(height)

    metrics = {
        "SpdTexWidth": width,
        "SpdTexHeight": height,
        "SpdVisibleWidthPx": int(cfg.get("visibleWidthPx", 101)),
        "SpdMinKt": min_val,
        "SpdMaxKt": max_val,
        "SpdDotMaxKt": minor_dot_max_val,
        "SpdUvAtMin": uv_at_min,
        "SpdUvPerKt": uv_per_unit,
        "SpdVisibleSpanUv": visible_span_uv,
    }
    return img, metrics
