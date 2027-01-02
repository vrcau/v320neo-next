"""Clean-room vector symbol atlas generator with shelf packing and Unity bottom-left sprite rects."""

from __future__ import annotations

import math
from pathlib import Path
from PIL import Image, ImageDraw
import numpy as np

from texgen.fonts import load_font
from texgen.postprocess import alpha_bleed, downsample_premultiplied, parse_hex_color


def _paint_roll_scale_arc(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    """Fixed bank scale: white +/-30 deg arc + 10/20/30 ticks + detached 45/60 ticks + yellow 0 deg triangle."""
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    # Arc top sits at y = 24*s (yellow inverted triangle sits above tip at y = 2..24*s)
    r = 152.0 * s
    cy = 24.0 * s + r
    lw_arc = max(2, int(round(3.0 * s)))
    lw_tick = max(2, int(round(3.2 * s)))

    # Arc from -30 deg to +30 deg around straight up (-90 deg in PIL)
    bbox = [cx - r, cy - r, cx + r, cy + r]
    draw.arc(bbox, start=240, end=300, fill=pal["white"], width=lw_arc)

    # Radial ticks at +/-10, +/-20, +/-30, +/-45, +/-60 deg
    for deg, length, detached in (
        (-60, 17, True),
        (-45, 17, True),
        (-30, 17, False),
        (-20, 17, False),
        (-10, 17, False),
        (10, 17, False),
        (20, 17, False),
        (30, 17, False),
        (45, 17, True),
        (60, 17, True),
    ):
        rad = math.radians(deg)
        r0 = r + (3.0 * s if detached else -1.0 * s)
        r1 = r0 + length * s
        x0 = cx + math.sin(rad) * r0
        y0 = cy - math.cos(rad) * r0
        x1 = cx + math.sin(rad) * r1
        y1 = cy - math.cos(rad) * r1
        draw.line([(x0, y0), (x1, y1)], fill=pal["white"], width=lw_tick)

    # Fixed yellow inverted triangle at 0 deg (tip touching arc top)
    tip_y = 24.0 * s
    tri_h = 22.0 * s
    tri_hw = 15.0 * s
    draw.polygon([(cx, tip_y), (cx - tri_hw, tip_y - tri_h), (cx + tri_hw, tip_y - tri_h)], fill=pal["yellow"])
    return img


def _paint_roll_index(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    """White-outlined black upward triangle for active roll angle."""
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    pts = [(cx, 2.5 * s), (cx - 14.0 * s, (h - 2.0) * s), (cx + 14.0 * s, (h - 2.0) * s)]
    draw.polygon(pts, fill=pal["black"])
    draw.line(pts + [pts[0]], fill=pal["white"], width=max(2, int(round(3.2 * s))), joint="curve")
    return img


def _paint_slip_trapezoid(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    """White-outlined black trapezoid sitting flush below roll index."""
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    pts = [
        (cx - 14.0 * s, 2.0 * s),
        (cx + 14.0 * s, 2.0 * s),
        (cx + 18.5 * s, (h - 2.0) * s),
        (cx - 18.5 * s, (h - 2.0) * s),
    ]
    draw.polygon(pts, fill=pal["black"])
    draw.line(pts + [pts[0]], fill=pal["white"], width=max(2, int(round(3.0 * s))), joint="curve")
    return img


def _paint_aircraft_fixed(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    """Fixed aircraft symbol: yellow-outlined black center square + left/right inverted-L wings."""
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    cy = 10.5 * s
    ow = max(2, int(round(3.8 * s)))

    # Center square
    sq = 8.0 * s
    draw.rectangle([cx - sq, cy - sq, cx + sq, cy + sq], fill=pal["black"], outline=pal["yellow"], width=ow)

    # Left inverted-L wing
    lw_pts = [
        (cx - 89 * s, cy - 8 * s),
        (cx - 35 * s, cy - 8 * s),
        (cx - 35 * s, cy + 13 * s),
        (cx - 48 * s, cy + 13 * s),
        (cx - 48 * s, cy + 4 * s),
        (cx - 89 * s, cy + 4 * s),
    ]
    draw.polygon(lw_pts, fill=pal["black"])
    draw.line(lw_pts + [lw_pts[0]], fill=pal["yellow"], width=ow, joint="curve")

    # Right inverted-L wing (mirror)
    rw_pts = [(w * s - x, y) for (x, y) in lw_pts]
    draw.polygon(rw_pts, fill=pal["black"])
    draw.line(rw_pts + [rw_pts[0]], fill=pal["yellow"], width=ow, joint="curve")
    return img


def _paint_spd_ref_tri(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    """Black square backdrop with left-pointing yellow airspeed index triangle."""
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    draw.rectangle([0, 0, w * s, h * s], fill=pal["black"])
    pts = [(2.0 * s, h * 0.5 * s), ((w - 2.0) * s, 3.0 * s), ((w - 2.0) * s, (h - 3.0) * s)]
    draw.polygon(pts, fill=pal["yellow"])
    return img


def _paint_alt_box(
    w: int,
    h: int,
    s: int,
    pal: dict[str, tuple[int, int, int, int]],
    border_key: str,
) -> Image.Image:
    """Airbus stepped keyhole altitude readout box (black fill, yellow/cyan border, open right)."""
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    border = pal[border_key]
    bw = max(2, int(round(3.8 * s)))
    step_x = 104.0 * s
    main_y0 = 10.5 * s
    main_y1 = (h - 10.5) * s
    drum_y0 = 2.0 * s
    drum_y1 = (h - 2.0) * s
    x_right = (w - 1.0) * s
    x_left = 2.0 * s

    poly = [
        (x_right, drum_y0),
        (step_x, drum_y0),
        (step_x, main_y0),
        (x_left, main_y0),
        (x_left, main_y1),
        (step_x, main_y1),
        (step_x, drum_y1),
        (x_right, drum_y1),
    ]
    draw.polygon(poly, fill=pal["black"])
    draw.line(poly, fill=border, width=bw, joint="curve")
    return img


def _paint_ls_loc_bar(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    """Horizontal LOC deviation scale: black bar + yellow center tick + 4 white hollow circles."""
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    draw.rectangle([0, 0, w * s, h * s], fill=pal["black"])
    cy = h * 0.5 * s
    cx = w * 0.5 * s
    dot_spacing = 41.5 * s
    r = 4.6 * s
    ow = max(2, int(round(2.4 * s)))

    for idx in (-2, -1, 1, 2):
        dx = cx + idx * dot_spacing
        draw.ellipse([dx - r, cy - r, dx + r, cy + r], outline=pal["white"], width=ow)

    # Center yellow vertical bar
    draw.line([(cx, 3.0 * s), (cx, (h - 3.0) * s)], fill=pal["yellow"], width=max(2, int(round(3.2 * s))))
    return img


def _paint_ls_gs_bar(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    """Vertical G/S deviation scale: black bar + yellow center tick + 4 white hollow circles."""
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    draw.rectangle([0, 0, w * s, h * s], fill=pal["black"])
    cx = w * 0.5 * s
    cy = h * 0.5 * s
    dot_spacing = 41.5 * s
    r = 4.6 * s
    ow = max(2, int(round(2.4 * s)))

    for idx in (-2, -1, 1, 2):
        dy = cy + idx * dot_spacing
        draw.ellipse([cx - r, dy - r, cx + r, dy + r], outline=pal["white"], width=ow)

    # Center yellow horizontal bar
    draw.line([(3.0 * s, cy), ((w - 3.0) * s, cy)], fill=pal["yellow"], width=max(2, int(round(3.2 * s))))
    return img


def _paint_ls_diamond(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]], half: bool = False) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    cy = h * 0.5 * s
    hw = (w * 0.5 - 2.0) * s
    hh = (h * 0.5 - 2.0) * s
    if half:
        pts = [(cx, cy - hh), (cx + hw, cy), (cx, cy + hh)]
    else:
        pts = [(cx, cy - hh), (cx + hw, cy), (cx, cy + hh), (cx - hw, cy)]
    draw.polygon(pts, fill=pal["magenta"])
    return img


def _paint_bug_cyan_dash(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    draw.rectangle([2 * s, 2 * s, (w - 2) * s, (h - 2) * s], fill=pal["cyan"])
    return img


def _paint_hollow_rect(
    w: int,
    h: int,
    s: int,
    pal: dict[str, tuple[int, int, int, int]],
    color_key: str,
    stroke_px: float,
) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    lw = max(1, int(round(stroke_px * s)))
    draw.rectangle([0, 0, w * s - 1, h * s - 1], outline=pal[color_key], width=lw)
    return img


def _paint_bugs_arrow_up(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    lw = max(2, int(round(2.5 * s)))
    apex_y = 2.5 * s
    wing_y = 9.8 * s
    wing_hw = 6.8 * s
    draw.line([(cx, (h - 1.5) * s), (cx, apex_y)], fill=pal["cyan"], width=lw)
    draw.line([(cx - wing_hw, wing_y), (cx, apex_y), (cx + wing_hw, wing_y)], fill=pal["cyan"], width=lw, joint="curve")
    return img


def _paint_bugs_arrow_right(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cy = h * 0.5 * s
    lw = max(2, int(round(2.5 * s)))
    apex_x = (w - 2.5) * s
    wing_x = (w - 9.8) * s
    wing_hh = 6.8 * s
    draw.line([(1.5 * s, cy), (apex_x, cy)], fill=pal["cyan"], width=lw)
    draw.line([(wing_x, cy - wing_hh), (apex_x, cy), (wing_x, cy + wing_hh)], fill=pal["cyan"], width=lw, joint="curve")
    return img


def _paint_pfd_roll_scale(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    r_inner = 135.0 * s
    cy = 15.33 * s + r_inner

    for deg in (-30, -20, -10, 10, 20, 30):
        rad = math.radians(deg)
        sin_a, cos_a = math.sin(rad), math.cos(rad)
        tx, ty = cos_a, sin_a
        half_w = 3.0 * s
        r0 = r_inner + 0.5 * s
        r1 = r_inner + 10.5 * s
        p0 = (cx + sin_a * r0 - tx * half_w, cy - cos_a * r0 - ty * half_w)
        p1 = (cx + sin_a * r0 + tx * half_w, cy - cos_a * r0 + ty * half_w)
        p2 = (cx + sin_a * r1 + tx * half_w, cy - cos_a * r1 + ty * half_w)
        p3 = (cx + sin_a * r1 - tx * half_w, cy - cos_a * r1 - ty * half_w)
        draw.line([p0, p1, p2, p3, p0], fill=pal["white"], width=max(1, int(round(1.6 * s))), joint="curve")

    for deg in (-45, 45):
        rad = math.radians(deg)
        r0 = r_inner + 0.5 * s
        r1 = r_inner + 15.0 * s
        draw.line(
            [(cx + math.sin(rad) * r0, cy - math.cos(rad) * r0), (cx + math.sin(rad) * r1, cy - math.cos(rad) * r1)],
            fill=pal["white"],
            width=max(2, int(round(2.0 * s))),
        )

    tip_y = 15.33 * s
    tri_h = 12.5 * s
    tri_hw = 8.2 * s
    pts = [(cx, tip_y), (cx - tri_hw, tip_y - tri_h), (cx + tri_hw, tip_y - tri_h)]
    draw.line(pts + [pts[0]], fill=pal["yellow"], width=max(2, int(round(2.2 * s))), joint="curve")
    return img


def _paint_pfd_roll_index(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    pts = [(cx, 1.5 * s), (cx - 9.8 * s, (h - 1.5) * s), (cx + 9.8 * s, (h - 1.5) * s)]
    draw.line(pts + [pts[0]], fill=pal["yellow"], width=max(2, int(round(2.0 * s))), joint="curve")
    return img


def _paint_pfd_trapezoid(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]], color_key: str) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    pts = [
        (cx - 11.8 * s, 1.5 * s),
        (cx + 11.8 * s, 1.5 * s),
        (cx + 16.2 * s, (h - 1.5) * s),
        (cx - 16.2 * s, (h - 1.5) * s),
    ]
    draw.line(pts + [pts[0]], fill=pal[color_key], width=max(2, int(round(2.0 * s))), joint="curve")
    return img


def _paint_pfd_aircraft_wings(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    cy = 6.5 * s
    ow = max(2, int(round(2.0 * s)))
    lw_pts = [
        (cx - 112.0 * s, cy - 4.0 * s),
        (cx - 63.0 * s, cy - 4.0 * s),
        (cx - 63.0 * s, cy + 17.5 * s),
        (cx - 71.0 * s, cy + 17.5 * s),
        (cx - 71.0 * s, cy + 4.0 * s),
        (cx - 112.0 * s, cy + 4.0 * s),
    ]
    draw.polygon(lw_pts, fill=pal["black"])
    draw.line(lw_pts + [lw_pts[0]], fill=pal["yellow"], width=ow, joint="curve")
    rw_pts = [(w * s - x, y) for (x, y) in lw_pts]
    draw.polygon(rw_pts, fill=pal["black"])
    draw.line(rw_pts + [rw_pts[0]], fill=pal["yellow"], width=ow, joint="curve")
    return img


def _paint_pfd_aircraft_center_bg(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx, cy = w * 0.5 * s, h * 0.5 * s
    sq = 4.6 * s
    draw.rectangle([cx - sq, cy - sq, cx + sq, cy + sq], fill=pal["black"])
    return img


def _paint_pfd_aircraft_center_frame(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx, cy = w * 0.5 * s, h * 0.5 * s
    sq = 4.6 * s
    draw.rectangle([cx - sq, cy - sq, cx + sq, cy + sq], outline=pal["yellow"], width=max(2, int(round(2.0 * s))))
    return img


def _paint_pfd_fd_bar_h(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cy = h * 0.5 * s
    shadow = (0, 0, 0, 130)
    draw.rectangle([1.0 * s, cy - 2.1 * s, (w - 1.0) * s, cy + 2.1 * s], fill=shadow)
    draw.rectangle([1.8 * s, cy - 1.3 * s, (w - 1.8) * s, cy + 1.3 * s], fill=pal["green"])
    return img


def _paint_pfd_fd_bar_v(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    shadow = (0, 0, 0, 130)
    draw.rectangle([cx - 2.1 * s, 1.0 * s, cx + 2.1 * s, (h - 1.0) * s], fill=shadow)
    draw.rectangle([cx - 1.3 * s, 1.8 * s, cx + 1.3 * s, (h - 1.8) * s], fill=pal["green"])
    return img


def _paint_pfd_yaw_bar(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    shadow = (0, 0, 0, 130)
    draw.rectangle([cx - 2.3 * s, 1.0 * s, cx + 2.3 * s, (h - 1.0) * s], fill=shadow)
    draw.rectangle([cx - 1.5 * s, 1.8 * s, cx + 1.5 * s, (h - 1.8) * s], fill=pal["green"])
    return img


def _paint_pfd_aircraft_fixed(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]], dim: bool = False) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    cy = 6.5 * s
    ow = max(2, int(round(2.0 * s)))
    edge = (210, 210, 210, 175) if dim else pal["yellow"]
    fill = (0, 0, 0, 0) if dim else pal["black"]

    sq = 4.6 * s
    draw.rectangle([cx - sq, cy - sq, cx + sq, cy + sq], fill=fill, outline=edge, width=ow)

    lw_pts = [
        (cx - 112.0 * s, cy - 4.0 * s),
        (cx - 63.0 * s, cy - 4.0 * s),
        (cx - 63.0 * s, cy + 17.5 * s),
        (cx - 71.0 * s, cy + 17.5 * s),
        (cx - 71.0 * s, cy + 4.0 * s),
        (cx - 112.0 * s, cy + 4.0 * s),
    ]
    draw.polygon(lw_pts, fill=fill)
    draw.line(lw_pts + [lw_pts[0]], fill=edge, width=ow, joint="curve")

    rw_pts = [(w * s - x, y) for (x, y) in lw_pts]
    draw.polygon(rw_pts, fill=fill)
    draw.line(rw_pts + [rw_pts[0]], fill=edge, width=ow, joint="curve")
    return img


def _paint_pfd_eq(
    w: int,
    h: int,
    s: int,
    pal: dict[str, tuple[int, int, int, int]],
    color_key: str,
    thickness: float = 1.8,
    pad_x: float = 1.0,
) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    half_t = thickness * 0.5 * s
    px0 = pad_x * s
    px1 = (w - pad_x) * s
    y0 = h * 0.24 * s
    y1 = h * 0.76 * s
    draw.rectangle([px0, y0 - half_t, px1, y0 + half_t], fill=pal[color_key])
    draw.rectangle([px0, y1 - half_t, px1, y1 + half_t], fill=pal[color_key])
    return img


def _paint_pfd_x_amber(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    p = 2.5 * s
    lw = max(2, int(round(2.4 * s)))
    draw.line([(p, p), (w * s - p, h * s - p)], fill=pal["amber"], width=lw)
    draw.line([(w * s - p, p), (p, h * s - p)], fill=pal["amber"], width=lw)
    return img


def _paint_pfd_fpv_bird(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    cy = h * 0.62 * s
    r = 6.8 * s
    lw_g = max(2, int(round(2.0 * s)))
    lw_sh = lw_g + max(1, int(round(1.4 * s)))
    shadow = (0, 0, 0, 130)
    for col, lw in ((shadow, lw_sh), (pal["green"], lw_g)):
        draw.line([(cx - r, cy), (cx - 24.0 * s, cy)], fill=col, width=lw)
        draw.line([(cx + r, cy), (cx + 24.0 * s, cy)], fill=col, width=lw)
        draw.line([(cx, cy - r), (cx, 2.5 * s)], fill=col, width=lw)
    draw.ellipse([cx - r - 0.7 * s, cy - r - 0.7 * s, cx + r + 0.7 * s, cy + r + 0.7 * s], outline=shadow, width=lw_sh)
    draw.ellipse([cx - r, cy - r, cx + r, cy + r], outline=pal["green"], width=lw_g)
    return img


def _paint_pfd_fpd_circle(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    cy = h * 0.5 * s
    r = 3.6 * s
    lw_g = max(2, int(round(1.9 * s)))
    lw_sh = lw_g + max(1, int(round(1.4 * s)))
    shadow = (0, 0, 0, 130)
    lt = [(cx - 26.0 * s, cy), (cx - 48.0 * s, cy - 5.5 * s), (cx - 48.0 * s, cy + 5.5 * s)]
    rt = [(cx + 26.0 * s, cy), (cx + 48.0 * s, cy - 5.5 * s), (cx + 48.0 * s, cy + 5.5 * s)]
    for col, lw in ((shadow, lw_sh), (pal["green"], lw_g)):
        draw.line([(cx - r, cy), (cx - 26.0 * s, cy)], fill=col, width=lw)
        draw.line([(cx + r, cy), (cx + 26.0 * s, cy)], fill=col, width=lw)
        draw.line(lt + [lt[0]], fill=col, width=lw, joint="curve")
        draw.line(rt + [rt[0]], fill=col, width=lw, joint="curve")
    draw.ellipse([cx - r - 0.7 * s, cy - r - 0.7 * s, cx + r + 0.7 * s, cy + r + 0.7 * s], outline=shadow, width=lw_sh)
    draw.ellipse([cx - r, cy - r, cx + r, cy + r], outline=pal["green"], width=lw_g)
    return img


def _paint_pfd_sidestick_corner(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    lw = max(2, int(round(2.2 * s)))
    p = 2.0 * s
    draw.line([(p, (h - 2.0) * s), (p, p), ((w - 2.0) * s, p)], fill=pal["white"], width=lw, joint="curve")
    return img


def _paint_pfd_sidestick_cross(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    cy = h * 0.5 * s
    lw = max(1, int(round(1.6 * s)))
    gap = 3.4 * s
    outer = 16.0 * s
    arm = 5.5 * s
    draw.line([(cx - outer, cy - gap), (cx - arm, cy - gap), (cx - arm, cy - outer)], fill=pal["white"], width=lw)
    draw.line([(cx + arm, cy - outer), (cx + arm, cy - gap), (cx + outer, cy - gap)], fill=pal["white"], width=lw)
    draw.line([(cx - outer, cy + gap), (cx - arm, cy + gap), (cx - arm, cy + outer)], fill=pal["white"], width=lw)
    draw.line([(cx + arm, cy + outer), (cx + arm, cy + gap), (cx + outer, cy + gap)], fill=pal["white"], width=lw)
    return img


def _paint_pfd_spd_ref(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cy = h * 0.5 * s
    shadow = (0, 0, 0, 130)
    sh = 0.8 * s
    tri_sh = [(61.0 * s - sh, cy), ((w - 0.8) * s + sh, 0.5 * s), ((w - 0.8) * s + sh, (h - 0.5) * s)]
    tri_fg = [(61.0 * s, cy), ((w - 0.8) * s, 1.0 * s), ((w - 0.8) * s, (h - 1.0) * s)]
    draw.rectangle([0.0, cy - 0.8 * s - sh, 6.0 * s + sh, cy + 0.8 * s + sh], fill=shadow)
    draw.rectangle([45.0 * s - sh, cy - 0.8 * s - sh, 65.0 * s, cy + 0.8 * s + sh], fill=shadow)
    draw.polygon(tri_sh, fill=shadow)
    draw.rectangle([0.0, cy - 0.8 * s, 6.0 * s, cy + 0.8 * s], fill=pal["yellow"])
    draw.rectangle([45.0 * s, cy - 0.8 * s, 65.0 * s, cy + 0.8 * s], fill=pal["yellow"])
    draw.polygon(tri_fg, fill=pal["yellow"])
    return img


def _paint_pfd_spd_target(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]], color_key: str) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cy = h * 0.5 * s
    pts = [(1.5 * s, cy), ((w - 1.5) * s, 1.5 * s), ((w - 1.5) * s, (h - 1.5) * s)]
    draw.line(pts + [pts[0]], fill=pal[color_key], width=max(2, int(round(2.4 * s))), joint="curve")
    return img


def _paint_pfd_greendot(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]], color_key: str = "green") -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx, cy = w * 0.5 * s, h * 0.5 * s
    r = 4.2 * s
    lw_g = max(2, int(round(2.0 * s)))
    lw_sh = lw_g + max(1, int(round(1.4 * s)))
    shadow = (0, 0, 0, 130)
    draw.ellipse([cx - r - 0.7 * s, cy - r - 0.7 * s, cx + r + 0.7 * s, cy + r + 0.7 * s], outline=shadow, width=lw_sh)
    draw.ellipse([cx - r, cy - r, cx + r, cy + r], outline=pal[color_key], width=lw_g)
    return img


def _paint_pfd_trend_head(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    pts = [(1.5 * s, (h - 1.5) * s), (cx, 1.5 * s), ((w - 1.5) * s, (h - 1.5) * s)]
    draw.line(pts, fill=pal["yellow"], width=max(2, int(round(1.9 * s))), joint="curve")
    return img


def _paint_pfd_alt_box_bg(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    step_x = 42.0 * s
    main_y0 = 10.0 * s
    main_y1 = (h - 10.0) * s
    drum_y0 = 1.0 * s
    drum_y1 = (h - 1.0) * s
    x_right = (w - 1.0) * s
    x_left = 1.0 * s
    poly = [
        (x_left, main_y0),
        (step_x, main_y0),
        (step_x, drum_y0),
        (x_right, drum_y0),
        (x_right, drum_y1),
        (step_x, drum_y1),
        (step_x, main_y1),
        (x_left, main_y1),
    ]
    draw.polygon(poly, fill=pal["black"])
    return img


def _paint_pfd_alt_box(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]], border_key: str) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    bw = max(2, int(round(2.0 * s)))
    step_x = 42.0 * s
    main_y0 = 10.0 * s
    main_y1 = (h - 10.0) * s
    drum_y0 = 1.0 * s
    drum_y1 = (h - 1.0) * s
    x_right = (w - 1.0) * s
    x_left = 1.0 * s

    poly = [
        (x_left, main_y0),
        (step_x, main_y0),
        (step_x, drum_y0),
        (x_right, drum_y0),
        (x_right, drum_y1),
        (step_x, drum_y1),
        (step_x, main_y1),
        (x_left, main_y1),
    ]
    draw.line(poly, fill=pal[border_key], width=bw, joint="curve")
    return img


def _paint_pfd_alt_target(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]], color_key: str) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    lw = max(2, int(round(2.0 * s)))
    x0 = 1.5 * s
    x1 = (w - 1.5) * s
    y0 = 1.5 * s
    y1 = (h - 1.5) * s
    cy = h * 0.5 * s
    notch_h = 6.0 * s
    notch_x = 7.5 * s
    pts = [
        (x0, y0),
        (x1, y0),
        (x1, y1),
        (x0, y1),
        (x0, cy + notch_h),
        (notch_x, cy),
        (x0, cy - notch_h),
    ]
    draw.line(pts + [pts[0]], fill=pal[color_key], width=lw, joint="curve")
    return img


def _paint_pfd_alt_ref_bar(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cy = h * 0.5 * s
    draw.rectangle([1.0 * s, cy - 2.2 * s, (w - 1.0) * s, cy + 2.2 * s], fill=pal["yellow"])
    return img


def _paint_pfd_alt_500_chevron(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cy = h * 0.5 * s
    pts = [(1.2 * s, 1.2 * s), ((w - 1.2) * s, cy), (1.2 * s, (h - 1.2) * s)]
    draw.line(pts, fill=pal["white"], width=max(2, int(round(1.6 * s))), joint="curve")
    return img


def _paint_pfd_hdg_lubber(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    hw = 2.2 * s
    draw.rectangle([cx - hw, 1.0 * s, cx + hw, (h - 1.0) * s], fill=pal["yellow"])
    return img


def _paint_pfd_hdg_bug_cyan(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    pts = [(2.0 * s, 2.0 * s), ((w - 2.0) * s, 2.0 * s), (cx, (h - 2.0) * s)]
    draw.line(pts + [pts[0]], fill=pal["cyan"], width=max(2, int(round(2.4 * s))), joint="curve")
    return img


def _paint_pfd_hdg_track_diamond(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx, cy = w * 0.5 * s, h * 0.5 * s
    hw, hh = (w * 0.5 - 2.2) * s, (h * 0.5 - 2.2) * s
    pts = [(cx, cy - hh), (cx + hw, cy), (cx, cy + hh), (cx - hw, cy)]
    shadow = (0, 0, 0, 130)
    draw.line(pts + [pts[0]], fill=shadow, width=max(2, int(round(3.8 * s))), joint="curve")
    draw.line(pts + [pts[0]], fill=pal["green"], width=max(2, int(round(2.4 * s))), joint="curve")
    return img


def _paint_pfd_hdg_ils_dagger(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    lw = max(2, int(round(2.6 * s)))
    draw.line([(cx, 0.0), (cx, h * s)], fill=pal["magenta"], width=lw)
    cross_y = (h - 9.0) * s
    draw.line([(1.5 * s, cross_y), ((w - 1.5) * s, cross_y)], fill=pal["magenta"], width=lw)
    return img


def _paint_pfd_vsi_bg(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]], font_dir: Path | None = None) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    y_top = 96.67
    poly = [
        (0.0 * s, 0.0 * s),
        (16.67 * s, 0.0 * s),
        (30.0 * s, 46.0 * s),
        (30.0 * s, 281.33 * s),
        (16.67 * s, 327.33 * s),
        (0.0 * s, 327.33 * s),
    ]
    draw.polygon(poly, fill=pal["tapeBg"])

    zero_y = (260.33 - y_top) * s
    draw.rectangle([0.0, zero_y - 2.2 * s, 17.0 * s, zero_y + 2.2 * s], fill=pal["yellow"])

    ticks_y = [
        (107.67, "6"),
        (123.67, None),
        (140.0, "2"),
        (156.33, None),
        (172.67, "1"),
        (216.33, None),
        (304.33, None),
        (348.0, "1"),
        (364.33, None),
        (380.67, "2"),
        (397.0, None),
        (413.0, "6"),
    ]
    font = load_font("regular", int(round(15.5 * s)), font_dir=font_dir)
    for abs_y, label in ticks_y:
        ty = (abs_y - y_top) * s
        if label is not None:
            draw.rectangle([11.5 * s, ty - 2.6 * s, 16.8 * s, ty + 2.6 * s], fill=pal["white"])
            draw.text((10.5 * s, ty), label, font=font, fill=pal["white"], anchor="rm")
        else:
            draw.line([(11.2 * s, ty), (17.2 * s, ty)], fill=pal["white"], width=max(1, int(round(1.4 * s))))
    return img


def _paint_pfd_ls_loc_scale(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    cy = h * 0.5 * s
    spacing = 48.68 * s
    r = 3.8 * s
    ow = max(2, int(round(1.8 * s)))
    for idx in (-2, -1, 1, 2):
        dx = cx + idx * spacing
        draw.ellipse([dx - r, cy - r, dx + r, cy + r], outline=pal["white"], width=ow)
    return img


def _paint_pfd_ls_gs_scale(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    cy = h * 0.5 * s
    spacing = 48.75 * s
    r = 3.8 * s
    ow = max(2, int(round(1.8 * s)))
    for idx in (-2, -1, 1, 2):
        dy = cy + idx * spacing
        draw.ellipse([cx - r, dy - r, cx + r, dy + r], outline=pal["white"], width=ow)
    return img


def _paint_pfd_ls_loc_center_tick(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    draw.rectangle([cx - 2.3 * s, 1.5 * s, cx + 2.3 * s, (h - 1.5) * s], fill=pal["yellow"])
    return img


def _paint_pfd_ls_gs_center_tick(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cy = h * 0.5 * s
    draw.rectangle([1.5 * s, cy - 2.3 * s, (w - 1.5) * s, cy + 2.3 * s], fill=pal["yellow"])
    return img


def _paint_pfd_ls_diamond_hollow(
    w: int,
    h: int,
    s: int,
    pal: dict[str, tuple[int, int, int, int]],
    half: bool = False,
) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    cy = h * 0.5 * s
    hw = (w * 0.5 - 2.0) * s
    hh = (h * 0.5 - 2.0) * s
    lw = max(2, int(round(2.5 * s)))
    if half:
        pts = [(cx, cy - hh), (cx + hw, cy), (cx, cy + hh)]
    else:
        pts = [(cx, cy - hh), (cx + hw, cy), (cx, cy + hh), (cx - hw, cy)]
    draw.line(pts + [pts[0]], fill=pal["magenta"], width=lw, joint="curve")
    return img


def _nd_capsule(
    draw: ImageDraw.ImageDraw,
    x0: float,
    y0: float,
    x1: float,
    y1: float,
    width: float,
    fill: tuple[int, int, int, int],
) -> None:
    r = width * 0.5
    draw.line([(x0, y0), (x1, y1)], fill=fill, width=max(1, int(round(width))))
    for px, py in ((x0, y0), (x1, y1)):
        draw.ellipse([px - r, py - r, px + r, py + r], fill=fill)


def _paint_nd_aircraft(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = (w * s - 1) * 0.5
    cy = (h * s - 1) * 0.5
    col = pal["yellow"]
    _nd_capsule(draw, cx, cy - 19.3 * s, cx, cy + 27.1 * s, 3.3 * s, col)
    _nd_capsule(draw, cx - 27.1 * s, cy, cx + 27.1 * s, cy, 3.3 * s, col)
    _nd_capsule(draw, cx - 7.8 * s, cy + 20.5 * s, cx + 7.8 * s, cy + 20.5 * s, 3.15 * s, col)
    return img


def _paint_nd_lubber(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    ws, hs = w * s, h * s
    cx = (ws - 1) * 0.5
    yy, xx = np.mgrid[0:hs, 0:ws].astype(np.float32)
    ax = np.clip(0.5 - (np.abs(xx - cx) - 1.65 * s), 0.0, 1.0)
    ay = np.clip(yy - (1.0 * s - 0.5), 0.0, 1.0) * np.clip(((hs - 1) - 1.0 * s + 0.5) - yy, 0.0, 1.0)
    layer = np.zeros((hs, ws, 4), dtype=np.uint8)
    layer[..., :3] = pal["yellow"][:3]
    layer[..., 3] = np.clip(np.round(ax * ay * pal["yellow"][3]), 0, 255).astype(np.uint8)
    return Image.fromarray(layer, mode="RGBA")


def _paint_nd_tri_45(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = (w * s - 1) * 0.5
    pts = [(cx, (h * s - 1) - 1.0 * s), (cx - 4.7 * s, 0.9 * s), (cx + 4.7 * s, 0.9 * s)]
    draw.polygon(pts, fill=pal["white"])
    return img


def _paint_nd_hdg_bug(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = (w * s - 1) * 0.5
    pts = [(cx, (h * s - 1) - 2.3 * s), (cx - 8.9 * s, 2.3 * s), (cx + 8.9 * s, 2.3 * s)]
    draw.line(pts + [pts[0]], fill=pal["cyan"], width=max(2, int(round(2.0 * s))), joint="curve")
    return img


def _paint_nd_track_diamond(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx, cy = (w * s - 1) * 0.5, (h * s - 1) * 0.5
    hw, hh = 3.8 * s, 6.2 * s
    pts = [(cx, cy - hh), (cx + hw, cy), (cx, cy + hh), (cx - hw, cy)]
    draw.line(pts + [pts[0]], fill=pal["green"], width=max(2, int(round(1.6 * s))), joint="curve")
    return img


def _paint_nd_wind_arrow(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = (w * s - 1) * 0.5
    lw = max(2, int(round(1.35 * s)))
    draw.line([(cx, (h * s - 1) - 1.5 * s), (cx, 1.5 * s)], fill=pal["green"], width=lw)
    draw.line([(cx - 4.6 * s, 9.2 * s), (cx, 1.5 * s), (cx + 4.6 * s, 9.2 * s)], fill=pal["green"], width=lw, joint="curve")
    return img


def _paint_nd_vor1_icon(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    lw = max(2, int(round(1.5 * s)))
    draw.line([(cx, (h - 1.5) * s), (cx, 16.5 * s)], fill=pal["white"], width=lw)
    pts = [(cx, 1.5 * s), (cx - 7.4 * s, 16.5 * s), (cx + 7.4 * s, 16.5 * s)]
    draw.line(pts + [pts[0]], fill=pal["white"], width=lw, joint="curve")
    return img


def _paint_nd_adf1_icon(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    lw = max(2, int(round(1.35 * s)))
    draw.line([(cx, (h - 1.5) * s), (cx, 1.5 * s)], fill=pal["green"], width=lw)
    draw.line([(cx - 3.3 * s, 8.2 * s), (cx, 1.5 * s), (cx + 3.3 * s, 8.2 * s)], fill=pal["green"], width=lw, joint="curve")
    return img


def _paint_nd_vor2_icon(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    lw = max(2, int(round(1.45 * s)))
    dx = 3.5 * s
    draw.line([(cx - dx, (h - 1.5) * s), (cx - dx, 16.5 * s)], fill=pal["white"], width=lw)
    draw.line([(cx + dx, (h - 1.5) * s), (cx + dx, 16.5 * s)], fill=pal["white"], width=lw)
    pts = [(cx, 1.5 * s), (cx - 7.5 * s, 16.5 * s), (cx + 7.5 * s, 16.5 * s)]
    draw.line(pts + [pts[0]], fill=pal["white"], width=lw, joint="curve")
    return img


def _paint_nd_adf2_icon(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    lw = max(2, int(round(1.35 * s)))
    dx = 3.8 * s
    draw.line([(cx - dx, (h - 1.5) * s), (cx - dx, 12.0 * s), (cx, 6.2 * s), (cx + dx, 12.0 * s), (cx + dx, (h - 1.5) * s)], fill=pal["green"], width=lw, joint="curve")
    draw.line([(cx, 6.2 * s), (cx, 1.5 * s)], fill=pal["green"], width=lw)
    return img


def _paint_nd_hollow_tri_up(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]], color_key: str, hw: float, stroke: float = 1.5) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    pts = [(cx, 2.0 * s), (cx - hw * s, (h - 2.0) * s), (cx + hw * s, (h - 2.0) * s)]
    draw.line(pts + [pts[0]], fill=pal[color_key], width=max(2, int(round(stroke * s))), joint="curve")
    return img


def _paint_nd_open_chevron_down(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]], color_key: str, hw: float, stroke: float = 1.5) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    pts = [(cx - hw * s, 2.0 * s), (cx, (h - 2.0) * s), (cx + hw * s, 2.0 * s)]
    draw.line(pts, fill=pal[color_key], width=max(2, int(round(stroke * s))), joint="curve")
    return img


def _paint_nd_p2_vor_head(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    lw = max(2, int(round(1.5 * s)))
    base_y = 17.0 * s
    dx = 4.8 * s
    pts = [(cx, 2.0 * s), (cx - 9.5 * s, base_y), (cx + 9.5 * s, base_y)]
    draw.line(pts + [pts[0]], fill=pal["white"], width=lw, joint="curve")
    draw.line([(cx - dx, base_y), (cx - dx, (h - 2.0) * s)], fill=pal["white"], width=lw)
    draw.line([(cx + dx, base_y), (cx + dx, (h - 2.0) * s)], fill=pal["white"], width=lw)
    return img


def _paint_nd_p2_vor_tail(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    lw = max(2, int(round(1.5 * s)))
    dx = 4.8 * s
    draw.line([(cx - dx, 2.0 * s), (cx - dx, (h - 2.0) * s), (cx + dx, (h - 2.0) * s), (cx + dx, 2.0 * s)], fill=pal["white"], width=lw, joint="curve")
    return img


def _paint_nd_p2_adf_head(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    lw = max(2, int(round(1.6 * s)))
    dx = 9.4 * s
    knee_y = 19.0 * s
    draw.line([(cx - dx, (h - 2.0) * s), (cx - dx, knee_y), (cx, 2.0 * s), (cx + dx, knee_y), (cx + dx, (h - 2.0) * s)], fill=pal["green"], width=lw, joint="curve")
    return img


def _paint_nd_p2_adf_tail(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = w * 0.5 * s
    lw = max(2, int(round(1.6 * s)))
    dx = 9.4 * s
    draw.line([(cx - dx, 2.0 * s), (cx - dx, (h - 2.0) * s), (cx, (h - 16.0) * s), (cx + dx, (h - 2.0) * s), (cx + dx, 2.0 * s)], fill=pal["green"], width=lw, joint="curve")
    return img


def _paint_nd_vor_dot(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    ws, hs = w * s, h * s
    cx = (ws - 1) * 0.5
    cy = (hs - 1) * 0.5
    yy, xx = np.mgrid[0:hs, 0:ws].astype(np.float32)
    dist = np.hypot(xx - cx, yy - cy)
    r_c = 3.45 * s
    half_stroke = 1.0 * s
    alpha = np.clip(0.5 - (np.abs(dist - r_c) - half_stroke), 0.0, 1.0)
    layer = np.zeros((hs, ws, 4), dtype=np.uint8)
    layer[..., :3] = pal["white"][:3]
    layer[..., 3] = np.clip(np.round(alpha * pal["white"][3]), 0, 255).astype(np.uint8)
    return Image.fromarray(layer, mode="RGBA")


def _paint_nd_vor_crossbar(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cy = (h * s - 1) * 0.5
    _nd_capsule(draw, 2.5 * s, cy, (w * s - 1) - 2.5 * s, cy, 2.6 * s, pal["cyan"])
    return img


def _paint_nd_vor_cdi(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]], is_from: bool = False) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = (w * s - 1) * 0.5
    lw = max(2, int(round(2.3 * s)))
    draw.line([(cx, 2.5 * s), (cx, (h * s - 1) - 2.5 * s)], fill=pal["cyan"], width=lw)
    draw.line([(cx - 8.2 * s, 16.0 * s), (cx, 2.5 * s), (cx + 8.2 * s, 16.0 * s)], fill=pal["cyan"], width=lw, joint="curve")
    if is_from:
        img = img.transpose(Image.Transpose.FLIP_TOP_BOTTOM)
    return img


def _paint_nd_ls_crossbar(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cy = (h * s - 1) * 0.5
    _nd_capsule(draw, 1.33 * s, cy, (w * s - 1) - 1.33 * s, cy, 2.2 * s, pal["lsMagenta"])
    return img


def _nd_sdf_segment(xx: np.ndarray, yy: np.ndarray, x0: float, y0: float, x1: float, y1: float) -> np.ndarray:
    vx, vy = x1 - x0, y1 - y0
    l2 = vx * vx + vy * vy
    if l2 < 1e-6:
        return np.hypot(xx - x0, yy - y0)
    t = np.clip(((xx - x0) * vx + (yy - y0) * vy) / l2, 0.0, 1.0)
    return np.hypot(xx - (x0 + t * vx), yy - (y0 + t * vy))


def _paint_nd_ls_loc_dot(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    ws, hs = w * s, h * s
    cx = (ws - 1) * 0.5
    cy = (hs - 1) * 0.5
    yy, xx = np.mgrid[0:hs, 0:ws].astype(np.float32)
    dist = np.hypot(xx - cx, yy - cy)
    r_c = 3.30 * s
    half_stroke = 0.35 * s
    alpha = np.clip(0.5 - (np.abs(dist - r_c) - half_stroke), 0.0, 1.0)
    layer = np.zeros((hs, ws, 4), dtype=np.uint8)
    layer[..., :3] = pal["white"][:3]
    layer[..., 3] = np.clip(np.round(alpha * pal["white"][3]), 0, 255).astype(np.uint8)
    return Image.fromarray(layer, mode="RGBA")


def _paint_nd_ls_cdi_bar(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    ws, hs = w * s, h * s
    cx = (ws - 1) * 0.5
    cy = (hs - 1) * 0.5
    yy, xx = np.mgrid[0:hs, 0:ws].astype(np.float32)
    half_len = 53.0 * s
    dist = _nd_sdf_segment(xx, yy, cx, cy - half_len, cx, cy + half_len)
    half_w = 1.225 * s
    alpha = np.clip(0.5 - (dist - half_w), 0.0, 1.0)
    layer = np.zeros((hs, ws, 4), dtype=np.uint8)
    layer[..., :3] = pal["lsMagenta"][:3]
    layer[..., 3] = np.clip(np.round(alpha * pal["lsMagenta"][3]), 0, 255).astype(np.uint8)
    return Image.fromarray(layer, mode="RGBA")


def _paint_nd_ls_gs_ref_bar(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    ws, hs = w * s, h * s
    cx = (ws - 1) * 0.5
    cy = (hs - 1) * 0.5
    yy, xx = np.mgrid[0:hs, 0:ws].astype(np.float32)
    ax = np.clip(0.5 - (np.abs(xx - cx) - 7.75 * s), 0.0, 1.0)
    ay = np.clip(0.5 - (np.abs(yy - cy) - 1.65 * s), 0.0, 1.0)
    layer = np.zeros((hs, ws, 4), dtype=np.uint8)
    layer[..., :3] = pal["yellow"][:3]
    layer[..., 3] = np.clip(np.round(ax * ay * pal["yellow"][3]), 0, 255).astype(np.uint8)
    return Image.fromarray(layer, mode="RGBA")


def _paint_nd_ls_gs_diamond(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    ws, hs = w * s, h * s
    cx = (ws - 1) * 0.5
    cy = (hs - 1) * 0.5
    hw = 6.5 * s
    hh = 10.5 * s
    half_stroke = 0.78 * s
    yy, xx = np.mgrid[0:hs, 0:ws].astype(np.float32)
    pts = [(cx, cy - hh), (cx + hw, cy), (cx, cy + hh), (cx - hw, cy)]
    d = np.minimum.reduce([
        _nd_sdf_segment(xx, yy, pts[i][0], pts[i][1], pts[(i + 1) % 4][0], pts[(i + 1) % 4][1])
        for i in range(4)
    ])
    alpha = np.clip(0.5 - (d - half_stroke), 0.0, 1.0)
    layer = np.zeros((hs, ws, 4), dtype=np.uint8)
    layer[..., :3] = pal["lsMagenta"][:3]
    layer[..., 3] = np.clip(np.round(alpha * pal["lsMagenta"][3]), 0, 255).astype(np.uint8)
    return Image.fromarray(layer, mode="RGBA")


def _paint_nd_ls_gs_diamond_half(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    """Hollow open caret '^' half-diamond opening downward (flip vertically for bottom peg 'v')."""
    ws, hs = w * s, h * s
    cx = (ws - 1) * 0.5
    cy = (hs - 1) * 0.5
    hw = 6.5 * s
    half_h = 5.25 * s
    half_stroke = 0.78 * s
    yy, xx = np.mgrid[0:hs, 0:ws].astype(np.float32)
    d1 = _nd_sdf_segment(xx, yy, cx - hw, cy + half_h, cx, cy - half_h)
    d2 = _nd_sdf_segment(xx, yy, cx, cy - half_h, cx + hw, cy + half_h)
    d = np.minimum(d1, d2)
    alpha = np.clip(0.5 - (d - half_stroke), 0.0, 1.0)
    layer = np.zeros((hs, ws, 4), dtype=np.uint8)
    layer[..., :3] = pal["lsMagenta"][:3]
    layer[..., 3] = np.clip(np.round(alpha * pal["lsMagenta"][3]), 0, 255).astype(np.uint8)
    return Image.fromarray(layer, mode="RGBA")


def _paint_nd_ls_gs_dot(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    ws, hs = w * s, h * s
    cx = (ws - 1) * 0.5
    cy = (hs - 1) * 0.5
    yy, xx = np.mgrid[0:hs, 0:ws].astype(np.float32)
    dist = np.hypot(xx - cx, yy - cy)
    r_c = 2.77 * s
    half_stroke = 0.78 * s
    alpha = np.clip(0.5 - (np.abs(dist - r_c) - half_stroke), 0.0, 1.0)
    layer = np.zeros((hs, ws, 4), dtype=np.uint8)
    layer[..., :3] = pal["white"][:3]
    layer[..., 3] = np.clip(np.round(alpha * pal["white"][3]), 0, 255).astype(np.uint8)
    return Image.fromarray(layer, mode="RGBA")


def _paint_nd_map_vor(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    """FCOM DSC-31-45 p.3176 VOR symbol: crisp hollow-centerable white '+' crosshair (tintable)."""
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = (w * s - 1) * 0.5
    cy = (h * s - 1) * 0.5
    arm = 6.5 * s
    lw = max(2, int(round(1.5 * s)))
    draw.line([(cx - arm, cy), (cx + arm, cy)], fill=pal["white"], width=lw)
    draw.line([(cx, cy - arm), (cx, cy + arm)], fill=pal["white"], width=lw)
    return img


def _paint_nd_map_vordme(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    """FCOM DSC-31-45 p.3176 VOR/DME symbol: circle with '+' crosshair extending beyond circle (tintable)."""
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = (w * s - 1) * 0.5
    cy = (h * s - 1) * 0.5
    lw = max(2, int(round(1.4 * s)))
    r = 4.2 * s
    arm = 7.6 * s
    draw.ellipse([cx - r, cy - r, cx + r, cy + r], outline=pal["white"], width=lw)
    draw.line([(cx - arm, cy), (cx - r, cy)], fill=pal["white"], width=lw)
    draw.line([(cx + r, cy), (cx + arm, cy)], fill=pal["white"], width=lw)
    draw.line([(cx, cy - arm), (cx, cy - r)], fill=pal["white"], width=lw)
    draw.line([(cx, cy + r), (cx, cy + arm)], fill=pal["white"], width=lw)
    return img


def _paint_nd_map_dme(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    """FCOM DSC-31-45 p.3176 DME symbol: small hollow circle (tintable)."""
    ws, hs = w * s, h * s
    cx = (ws - 1) * 0.5
    cy = (hs - 1) * 0.5
    yy, xx = np.mgrid[0:hs, 0:ws].astype(np.float32)
    dist = np.hypot(xx - cx, yy - cy)
    alpha = np.clip(0.5 - (np.abs(dist - 3.6 * s) - 0.75 * s), 0.0, 1.0)
    layer = np.zeros((hs, ws, 4), dtype=np.uint8)
    layer[..., :3] = pal["white"][:3]
    layer[..., 3] = np.clip(np.round(alpha * pal["white"][3]), 0, 255).astype(np.uint8)
    return Image.fromarray(layer, mode="RGBA")


def _paint_nd_map_ndb(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    """FCOM DSC-31-45 p.3176 NDB symbol: hollow equilateral triangle (tintable)."""
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = (w * s - 1) * 0.5
    pts = [(cx, 1.8 * s), (cx - 6.0 * s, (h - 2.0) * s), (cx + 6.0 * s, (h - 2.0) * s)]
    draw.line(pts + [pts[0]], fill=pal["white"], width=max(2, int(round(1.4 * s))), joint="curve")
    return img


def _paint_nd_map_wpt(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    """FCOM DSC-31-45 p.3174 WPT symbol: hollow 4-point diamond (tintable)."""
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = (w * s - 1) * 0.5
    cy = (h * s - 1) * 0.5
    r = 6.2 * s
    pts = [(cx, cy - r), (cx + r, cy), (cx, cy + r), (cx - r, cy)]
    draw.line(pts + [pts[0]], fill=pal["white"], width=max(2, int(round(1.4 * s))), joint="curve")
    return img


def _paint_nd_map_arpt(w: int, h: int, s: int, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    """FCOM DSC-31-45 p.3176-3177 ARPT symbol: 8-point hollow star (tintable)."""
    img = Image.new("RGBA", (w * s, h * s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = (w * s - 1) * 0.5
    cy = (h * s - 1) * 0.5
    r_outer = 7.4 * s
    r_inner = 3.2 * s
    pts = []
    for i in range(16):
        ang = math.radians(i * 22.5 - 90.0)
        r = r_outer if (i % 2 == 0) else r_inner
        pts.append((cx + math.cos(ang) * r, cy + math.sin(ang) * r))
    draw.line(pts + [pts[0]], fill=pal["white"], width=max(2, int(round(1.25 * s))), joint="curve")
    return img


SYMBOL_REGISTRY = {
    "sym_nd_aircraft": ((62, 60), _paint_nd_aircraft),
    "sym_nd_lubber": ((8, 29), _paint_nd_lubber),
    "sym_nd_tri_45": ((12, 9), _paint_nd_tri_45),
    "sym_nd_hdg_bug": ((24, 24), _paint_nd_hdg_bug),
    "sym_nd_track_diamond": ((12, 18), _paint_nd_track_diamond),
    "sym_nd_wind_arrow": ((14, 24), _paint_nd_wind_arrow),
    "sym_nd_vor1_icon": ((20, 32), _paint_nd_vor1_icon),
    "sym_nd_adf1_icon": ((12, 28), _paint_nd_adf1_icon),
    "sym_nd_vor2_icon": ((20, 32), _paint_nd_vor2_icon),
    "sym_nd_adf2_icon": ((12, 31), _paint_nd_adf2_icon),
    "sym_nd_p1_vor_head": ((24, 19), lambda w, h, s, p: _paint_nd_hollow_tri_up(w, h, s, p, "white", 9.5, 1.5)),
    "sym_nd_p1_vor_tail": ((24, 20), lambda w, h, s, p: _paint_nd_hollow_tri_up(w, h, s, p, "white", 9.5, 1.5)),
    "sym_nd_p1_adf_head": ((24, 22), lambda w, h, s, p: _paint_nd_open_chevron_down(w, h, s, p, "green", 9.5, 1.5)),
    "sym_nd_p1_adf_tail": ((24, 21), lambda w, h, s, p: _paint_nd_open_chevron_down(w, h, s, p, "green", 9.5, 1.5)),
    "sym_nd_p2_vor_head": ((24, 41), _paint_nd_p2_vor_head),
    "sym_nd_p2_vor_tail": ((24, 41), _paint_nd_p2_vor_tail),
    "sym_nd_p2_adf_head": ((24, 41), _paint_nd_p2_adf_head),
    "sym_nd_p2_adf_tail": ((24, 41), _paint_nd_p2_adf_tail),
    "sym_nd_vor_dot": ((14, 14), _paint_nd_vor_dot),
    "sym_nd_vor_crossbar": ((48, 8), _paint_nd_vor_crossbar),
    "sym_nd_vor_cdi_to": ((22, 114), lambda w, h, s, p: _paint_nd_vor_cdi(w, h, s, p, is_from=False)),
    "sym_nd_vor_cdi_from": ((22, 114), lambda w, h, s, p: _paint_nd_vor_cdi(w, h, s, p, is_from=True)),
    "sym_nd_ls_loc_dot": ((14, 14), _paint_nd_ls_loc_dot),
    "sym_nd_ls_crossbar": ((48, 8), _paint_nd_ls_crossbar),
    "sym_nd_ls_cdi_bar": ((8, 114), _paint_nd_ls_cdi_bar),
    "sym_nd_ls_gs_ref_bar": ((20, 6), _paint_nd_ls_gs_ref_bar),
    "sym_nd_ls_gs_diamond": ((18, 26), _paint_nd_ls_gs_diamond),
    "sym_nd_ls_gs_diamond_half": ((18, 16), _paint_nd_ls_gs_diamond_half),
    "sym_nd_ls_gs_dot": ((12, 12), _paint_nd_ls_gs_dot),
    "sym_nd_map_vor": ((16, 16), _paint_nd_map_vor),
    "sym_nd_map_vordme": ((18, 18), _paint_nd_map_vordme),
    "sym_nd_map_dme": ((12, 12), _paint_nd_map_dme),
    "sym_nd_map_ndb": ((16, 15), _paint_nd_map_ndb),
    "sym_nd_map_wpt": ((16, 16), _paint_nd_map_wpt),
    "sym_nd_map_arpt": ((18, 18), _paint_nd_map_arpt),
    "sym_roll_scale_arc": ((300, 128), _paint_roll_scale_arc),
    "sym_roll_index": ((36, 24), _paint_roll_index),
    "sym_slip_trapezoid": ((42, 14), _paint_slip_trapezoid),
    "sym_aircraft_fixed": ((188, 32), _paint_aircraft_fixed),
    "sym_spd_ref_tri": ((24, 34), _paint_spd_ref_tri),
    "sym_alt_box_yellow": ((160, 64), lambda w, h, s, p: _paint_alt_box(w, h, s, p, "yellow")),
    "sym_alt_box_cyan": ((160, 64), lambda w, h, s, p: _paint_alt_box(w, h, s, p, "cyan")),
    "sym_ls_loc_bar": ((216, 26), _paint_ls_loc_bar),
    "sym_ls_gs_bar": ((26, 196), _paint_ls_gs_bar),
    "sym_ls_diamond_full": ((28, 28), lambda w, h, s, p: _paint_ls_diamond(w, h, s, p, half=False)),
    "sym_ls_diamond_half": ((28, 28), lambda w, h, s, p: _paint_ls_diamond(w, h, s, p, half=True)),
    "sym_bug_cyan_dash": ((24, 8), _paint_bug_cyan_dash),
    "sym_bugs_box_spd": ((76, 42), lambda w, h, s, p: _paint_hollow_rect(w, h, s, p, "white", 2.0)),
    "sym_bugs_box_alt": ((110, 42), lambda w, h, s, p: _paint_hollow_rect(w, h, s, p, "white", 2.0)),
    "sym_alt_bug_box_cyan": ((78, 34), lambda w, h, s, p: _paint_hollow_rect(w, h, s, p, "cyan", 2.5)),
    "sym_bugs_arrow_up": ((18, 28), _paint_bugs_arrow_up),
    "sym_bugs_arrow_right": ((22, 18), _paint_bugs_arrow_right),
    "sym_pfd_roll_scale": ((240, 108), _paint_pfd_roll_scale),
    "sym_pfd_roll_index": ((24, 16), _paint_pfd_roll_index),
    "sym_pfd_slip_trapezoid": ((36, 10), lambda w, h, s, p: _paint_pfd_trapezoid(w, h, s, p, "yellow")),
    "sym_pfd_beta_target": ((36, 10), lambda w, h, s, p: _paint_pfd_trapezoid(w, h, s, p, "cyan")),
    "sym_pfd_aircraft_fixed": ((236, 28), lambda w, h, s, p: _paint_pfd_aircraft_fixed(w, h, s, p, dim=False)),
    "sym_pfd_aircraft_fixed_dim": ((236, 28), lambda w, h, s, p: _paint_pfd_aircraft_fixed(w, h, s, p, dim=True)),
    "sym_pfd_aircraft_wings": ((236, 28), _paint_pfd_aircraft_wings),
    "sym_pfd_aircraft_center_bg": ((12, 12), _paint_pfd_aircraft_center_bg),
    "sym_pfd_aircraft_center_frame": ((12, 12), _paint_pfd_aircraft_center_frame),
    "sym_pfd_fd_bar_h": ((132, 8), _paint_pfd_fd_bar_h),
    "sym_pfd_fd_bar_v": ((8, 128), _paint_pfd_fd_bar_v),
    "sym_pfd_yaw_bar": ((8, 36), _paint_pfd_yaw_bar),
    "sym_pfd_prot_eq_green": ((14, 7), lambda w, h, s, p: _paint_pfd_eq(w, h, s, p, "green", 1.8)),
    "sym_pfd_prot_x_amber": ((16, 16), _paint_pfd_x_amber),
    "sym_pfd_fpv_bird": ((54, 26), _paint_pfd_fpv_bird),
    "sym_pfd_fpd_circle": ((102, 18), _paint_pfd_fpd_circle),
    "sym_pfd_sidestick_corner": ((24, 24), _paint_pfd_sidestick_corner),
    "sym_pfd_sidestick_cross": ((34, 34), _paint_pfd_sidestick_cross),
    "sym_pfd_spd_ref": ((76, 10), _paint_pfd_spd_ref),
    "sym_pfd_spd_target_cyan": ((20, 22), lambda w, h, s, p: _paint_pfd_spd_target(w, h, s, p, "cyan")),
    "sym_pfd_spd_target_magenta": ((20, 22), lambda w, h, s, p: _paint_pfd_spd_target(w, h, s, p, "magenta")),
    "sym_pfd_spd_greendot": ((14, 14), _paint_pfd_greendot),
    "sym_pfd_spd_vr": ((14, 14), lambda w, h, s, p: _paint_pfd_greendot(w, h, s, p, "cyan")),
    "sym_pfd_spd_vfe_next": ((9, 5), lambda w, h, s, p: _paint_pfd_eq(w, h, s, p, "amber", 1.4, pad_x=0.0)),
    "sym_pfd_spd_trend_head": ((10, 8), _paint_pfd_trend_head),
    "sym_pfd_alt_box_bg": ((72, 48), _paint_pfd_alt_box_bg),
    "sym_pfd_alt_box_yellow": ((72, 48), lambda w, h, s, p: _paint_pfd_alt_box(w, h, s, p, "yellow")),
    "sym_pfd_alt_box_amber": ((72, 48), lambda w, h, s, p: _paint_pfd_alt_box(w, h, s, p, "amber")),
    "sym_pfd_alt_ref_bar": ((28, 8), _paint_pfd_alt_ref_bar),
    "sym_pfd_alt_center_caret": ((8, 10), _paint_pfd_alt_500_chevron),
    "sym_pfd_alt_target_cyan": ((24, 64), lambda w, h, s, p: _paint_pfd_alt_target(w, h, s, p, "cyan")),
    "sym_pfd_alt_target_white": ((24, 64), lambda w, h, s, p: _paint_pfd_alt_target(w, h, s, p, "white")),
    "sym_pfd_alt_target_magenta": ((24, 64), lambda w, h, s, p: _paint_pfd_alt_target(w, h, s, p, "magenta")),
    "sym_pfd_alt_500_chevron": ((8, 10), _paint_pfd_alt_500_chevron),
    "sym_pfd_hdg_lubber": ((8, 28), _paint_pfd_hdg_lubber),
    "sym_pfd_hdg_bug_cyan": ((22, 28), _paint_pfd_hdg_bug_cyan),
    "sym_pfd_hdg_track_diamond": ((14, 18), _paint_pfd_hdg_track_diamond),
    "sym_pfd_hdg_ils_dagger": ((18, 36), _paint_pfd_hdg_ils_dagger),
    "sym_pfd_vsi_bg": ((32, 328), _paint_pfd_vsi_bg),
    "sym_pfd_ls_loc_scale": ((216, 20), _paint_pfd_ls_loc_scale),
    "sym_pfd_ls_gs_scale": ((22, 216), _paint_pfd_ls_gs_scale),
    "sym_pfd_ls_loc_center_tick": ((8, 24), _paint_pfd_ls_loc_center_tick),
    "sym_pfd_ls_gs_center_tick": ((30, 8), _paint_pfd_ls_gs_center_tick),
    "sym_pfd_ls_diamond_loc": ((30, 20), lambda w, h, s, p: _paint_pfd_ls_diamond_hollow(w, h, s, p, half=False)),
    "sym_pfd_ls_diamond_loc_half": ((30, 20), lambda w, h, s, p: _paint_pfd_ls_diamond_hollow(w, h, s, p, half=True)),
    "sym_pfd_ls_diamond_gs": ((20, 30), lambda w, h, s, p: _paint_pfd_ls_diamond_hollow(w, h, s, p, half=False)),
    "sym_pfd_ls_diamond_gs_half": ((20, 30), lambda w, h, s, p: _paint_pfd_ls_diamond_hollow(w, h, s, p, half=True)),
}


def generate_symbol_atlas(
    cfg: dict,
    palette: dict[str, str],
    supersample: int,
    bleed_iterations: int,
    font_dir: Path | None = None,
) -> tuple[Image.Image, list[dict]]:
    """Shelf-pack requested vector symbols into a square RGBA32 atlas with padding."""
    width = int(cfg.get("width", 512))
    height = int(cfg.get("height", 512))
    padding = max(4, int(cfg.get("paddingPx", 6)))
    names = cfg.get("symbols", list(SYMBOL_REGISTRY.keys()))

    pal_rgba = {
        "white": parse_hex_color(palette.get("white", "#FFFFFF")),
        "yellow": parse_hex_color(palette.get("yellow", "#FFE000")),
        "cyan": parse_hex_color(palette.get("cyan", "#30FFFF")),
        "magenta": parse_hex_color(palette.get("magenta", "#FF00FF")),
        "lsMagenta": parse_hex_color(palette.get("lsMagenta", "#FF94FF")),
        "black": parse_hex_color(palette.get("black", "#000000")),
        "green": parse_hex_color(palette.get("green", "#00FF00")),
        "amber": parse_hex_color(palette.get("amber", "#E68000")),
        "red": parse_hex_color(palette.get("red", "#FF0000")),
        "tapeBg": parse_hex_color(palette.get("tapeBg", "#787878")),
    }

    rendered: list[tuple[str, Image.Image]] = []
    for name in names:
        if name not in SYMBOL_REGISTRY:
            raise ValueError(f"Unknown symbol {name!r}. Valid: {sorted(SYMBOL_REGISTRY)}")
        (sw, sh), painter = SYMBOL_REGISTRY[name]
        if name == "sym_pfd_vsi_bg":
            hi = painter(sw, sh, supersample, pal_rgba, font_dir=font_dir)
        else:
            hi = painter(sw, sh, supersample, pal_rgba)
        small = downsample_premultiplied(hi, supersample)
        rendered.append((name, small))

    # Tallest-first shelf packing
    rendered.sort(key=lambda item: item[1].height, reverse=True)
    atlas = Image.new("RGBA", (width, height), (0, 0, 0, 0))
    sprites: list[dict] = []

    cursor_x = padding
    cursor_y = padding
    shelf_h = 0

    for name, simg in rendered:
        sw, sh = simg.size
        if cursor_x + sw + padding > width:
            cursor_x = padding
            cursor_y += shelf_h + padding
            shelf_h = 0
        if cursor_y + sh + padding > height:
            raise RuntimeError(f"Symbol atlas ({width}x{height}) overflowed while packing {name!r} ({sw}x{sh})")

        atlas.paste(simg, (cursor_x, cursor_y))
        # Convert top-left pixel rect to Unity bottom-left Sprite rect
        unity_y = height - (cursor_y + sh)
        sprites.append(
            {
                "name": name,
                "x": cursor_x,
                "y": unity_y,
                "w": sw,
                "h": sh,
                "pivotX": 0.5,
                "pivotY": 0.5,
            }
        )
        cursor_x += sw + padding
        shelf_h = max(shelf_h, sh)

    # Apply alpha bleed across the atlas (padding >= 4 ensures clean edges)
    arr = np.asarray(atlas, dtype=np.uint8)
    bled = alpha_bleed(arr, iterations=min(bleed_iterations, max(1, padding - 1)))
    return Image.fromarray(bled, mode="RGBA"), sprites
