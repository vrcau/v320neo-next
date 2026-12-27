"""Clean-room vector symbol atlas generator with shelf packing and Unity bottom-left sprite rects."""

from __future__ import annotations

import math
from PIL import Image, ImageDraw
import numpy as np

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


SYMBOL_REGISTRY = {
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
}


def generate_symbol_atlas(
    cfg: dict,
    palette: dict[str, str],
    supersample: int,
    bleed_iterations: int,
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
        "black": parse_hex_color(palette.get("black", "#000000")),
    }

    # Render each symbol at supersample factor and premultiplied-downsample
    rendered: list[tuple[str, Image.Image]] = []
    for name in names:
        if name not in SYMBOL_REGISTRY:
            raise ValueError(f"Unknown symbol {name!r}. Valid: {sorted(SYMBOL_REGISTRY)}")
        (sw, sh), painter = SYMBOL_REGISTRY[name]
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
