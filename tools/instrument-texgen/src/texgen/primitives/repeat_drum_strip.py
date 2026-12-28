"""3-strip Repeat-V drum texture generator (ticks + 20ft drum + 0-9 drum)."""

from __future__ import annotations

from pathlib import Path
from PIL import Image, ImageDraw
import numpy as np

from texgen.fonts import load_font
from texgen.postprocess import (
    finalize_rgba,
    parse_hex_color,
    verify_repeat_v_seam,
    verify_strip_gutters,
)


def _draw_wrapped_text(
    draw: ImageDraw.ImageDraw,
    cx: float,
    cy: float,
    h_hi: float,
    text: str,
    font,
    fill: tuple[int, int, int, int],
    anchor: str = "mm",
) -> None:
    """Draw text at cy and modulo offsets (+/- H) so Repeat-V wraps seamlessly."""
    for offset in (-h_hi, 0.0, h_hi):
        draw.text((cx, cy + offset), text, font=font, fill=fill, anchor=anchor)


def _draw_wrapped_rect(
    draw: ImageDraw.ImageDraw,
    x0: float,
    y0: float,
    x1: float,
    y1: float,
    h_hi: float,
    fill: tuple[int, int, int, int],
) -> None:
    for offset in (-h_hi, 0.0, h_hi):
        draw.rectangle([x0, y0 + offset, x1, y1 + offset], fill=fill)


def _draw_wrapped_line(
    draw: ImageDraw.ImageDraw,
    x0: float,
    x1: float,
    y: float,
    h_hi: float,
    fill: tuple[int, int, int, int],
    width: int,
) -> None:
    for offset in (-h_hi, 0.0, h_hi):
        draw.line([(x0, y + offset), (x1, y + offset)], fill=fill, width=width)


def generate_alt_tape_drum(
    cfg: dict,
    palette: dict[str, str],
    supersample: int,
    bleed_iterations: int,
    font_dir: Path | None = None,
) -> tuple[Image.Image, dict]:
    """Generate a 3-strip Repeat-V texture with >= 8px transparent gutters.

    Strip 0 (left):   500ft repeating altitude ticks (0=dot, 100/200/300/400=ticks).
    Strip 1 (middle): 20ft rolling green drum (00, 20, 40, 60, 80 at v = 0.0, 0.2, ...).
    Strip 2 (right):  0..9 single-digit rolling green drum (at v = 0.0, 0.1, ..., 0.9).
    """
    width = int(cfg.get("width", 256))
    height = int(cfg.get("height", 512))
    feet_per_repeat = float(cfg.get("feetPerRepeat", 500.0))
    px_per_100ft = float(cfg.get("pxPer100Ft", 30.0))
    visible_height_px = float(cfg.get("visibleHeightPx", 332.0))
    gutter_px = int(cfg.get("minGutterPx", 12))

    # Strip pixel x ranges [start, end)
    strip0 = tuple(int(v) for v in cfg.get("strip0RangeX", [0, 68]))
    strip1 = tuple(int(v) for v in cfg.get("strip1RangeX", [84, 168]))
    strip2 = tuple(int(v) for v in cfg.get("strip2RangeX", [184, 256]))

    tick_align = str(cfg.get("tickAlign", "left")).lower()
    major_tick_style = str(cfg.get("majorTickStyle", "dot")).lower()
    drum_color_key = str(cfg.get("drumColor", "green")).lower()

    tick_left_pad = float(cfg.get("tickLeftPadPx", 4.0))
    tick_right_pad = float(cfg.get("tickRightPadPx", 0.0))
    tick_width = float(cfg.get("tickWidthPx", 22.0))
    major_tick_width = float(cfg.get("majorTickWidthPx", tick_width))
    tick_thickness = float(cfg.get("tickThicknessPx", 3.0))
    dot_size = float(cfg.get("majorDotSizePx", 6.0))
    dot_w = float(cfg.get("majorDotWidthPx", dot_size))
    dot_h = float(cfg.get("majorDotHeightPx", dot_size))

    drum20_font_px = int(cfg.get("drum20FontSizePx", 48))
    drum100_font_px = int(cfg.get("drum100FontSizePx", 40))
    font_style = str(cfg.get("fontStyle", "mono"))

    s = supersample
    w_hi, h_hi = width * s, height * s
    img_hi = Image.new("RGBA", (w_hi, h_hi), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img_hi)

    white = parse_hex_color(palette.get("white", "#FFFFFF"))
    drum_rgba = parse_hex_color(palette.get(drum_color_key, "#FFFFFF" if drum_color_key == "white" else "#3FFF43"))

    font20 = load_font(font_style, drum20_font_px * s, font_dir=font_dir)
    font100 = load_font(font_style, drum100_font_px * s, font_dir=font_dir)

    if tick_align == "right":
        s0_x1 = (strip0[1] - tick_right_pad) * s
        s0_x0 = s0_x1 - tick_width * s
        s0_maj_x0 = s0_x1 - major_tick_width * s
    else:
        s0_x0 = (strip0[0] + tick_left_pad) * s
        s0_x1 = s0_x0 + tick_width * s
        s0_maj_x0 = s0_x0

    half_t = tick_thickness * 0.5 * s
    for k in range(5):
        v = k / 5.0
        y = (1.0 - v) * h_hi
        if k == 0 and major_tick_style == "dot":
            hw = dot_w * 0.5 * s
            hh = dot_h * 0.5 * s
            dot_cx = (s0_x1 - hw) if tick_align == "right" else (s0_x0 + hw)
            _draw_wrapped_rect(draw, dot_cx - hw, y - hh, dot_cx + hw, y + hh, h_hi, white)
        elif k == 0:
            maj_x1 = s0_x1 if tick_align == "right" else (s0_x0 + major_tick_width * s)
            _draw_wrapped_rect(draw, s0_maj_x0, y - half_t, maj_x1, y + half_t, h_hi, white)
        else:
            _draw_wrapped_rect(draw, s0_x0, y - half_t, s0_x1, y + half_t, h_hi, white)

    s1_cx = (strip1[0] + strip1[1]) * 0.5 * s
    for k, label in enumerate(("00", "20", "40", "60", "80")):
        v = k / 5.0
        y = (1.0 - v) * h_hi
        _draw_wrapped_text(draw, s1_cx, y, h_hi, label, font20, drum_rgba, anchor="mm")

    s2_cx = (strip2[0] + strip2[1]) * 0.5 * s
    for d in range(10):
        v = d / 10.0
        y = (1.0 - v) * h_hi
        _draw_wrapped_text(draw, s2_cx, y, h_hi, str(d), font100, drum_rgba, anchor="mm")

    # IMPORTANT: verify gutters on the raw alpha BEFORE bleed, and run bleed PER STRIP so strips never bleed across gutters!
    from texgen.postprocess import alpha_bleed, downsample_premultiplied

    small = downsample_premultiplied(img_hi, s)
    arr = np.asarray(small, dtype=np.uint8).copy()

    # Enforce strict zero alpha inside gutters (removes microscopic Lanczos ringing)
    all_strips = [strip0, strip1, strip2]
    gutter_mask = np.ones(width, dtype=bool)
    for x0, x1 in all_strips:
        gutter_mask[x0:x1] = False
    arr[:, gutter_mask, 3] = 0

    verify_strip_gutters(arr, all_strips, min_gutter_px=max(8, gutter_px))

    # Per-strip RGB alpha-bleed dilation (isolated inside each strip's columns)
    for x0, x1 in all_strips:
        arr[:, x0:x1, :] = alpha_bleed(arr[:, x0:x1, :], iterations=bleed_iterations)

    seam_info = verify_repeat_v_seam(arr)
    img = Image.fromarray(arr, mode="RGBA")

    # Visible span in Repeat-V cycles: visibleHeightPx / (5 * pxPer100Ft)
    visible_span_repeat = visible_height_px / (5.0 * px_per_100ft)

    inv_w = 1.0 / float(width)
    metrics = {
        "AltTexWidth": width,
        "AltTexHeight": height,
        "AltTexInvW": inv_w,
        "AltFeetPerRepeat": feet_per_repeat,
        "AltPxPer100Ft": px_per_100ft,
        "AltVisibleSpanRepeat": visible_span_repeat,
        "AltStrip0MinU": strip0[0] * inv_w,
        "AltStrip0MaxU": strip0[1] * inv_w,
        "AltDrum20MinU": strip1[0] * inv_w,
        "AltDrum20MaxU": strip1[1] * inv_w,
        "AltDrum100MinU": strip2[0] * inv_w,
        "AltDrum100MaxU": strip2[1] * inv_w,
        "_seamCheck": seam_info,
    }
    return img, metrics
