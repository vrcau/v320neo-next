"""Pixel post-processing utilities: premultiplied downsampling, alpha bleed, and seam checks."""

from __future__ import annotations

import numpy as np
from PIL import Image


def parse_hex_color(hex_str: str, alpha: int = 255) -> tuple[int, int, int, int]:
    """Parse '#RRGGBB' or '#RRGGBBAA' into an (R, G, B, A) uint8 tuple."""
    s = hex_str.strip().lstrip("#")
    if len(s) == 6:
        return (int(s[0:2], 16), int(s[2:4], 16), int(s[4:6], 16), alpha)
    if len(s) == 8:
        return (int(s[0:2], 16), int(s[2:4], 16), int(s[4:6], 16), int(s[6:8], 16))
    raise ValueError(f"Unsupported hex color: {hex_str!r}")


def downsample_premultiplied(img_rgba: Image.Image, factor: int) -> Image.Image:
    """Downsample an RGBA image in premultiplied-alpha space to eliminate dark halos."""
    if img_rgba.mode != "RGBA":
        img_rgba = img_rgba.convert("RGBA")
    if factor <= 1:
        return img_rgba.copy()

    w, h = img_rgba.size
    if w % factor != 0 or h % factor != 0:
        raise ValueError(f"Image size ({w}x{h}) must be divisible by supersample factor {factor}")

    arr = np.asarray(img_rgba, dtype=np.float32)
    alpha = arr[..., 3:4] / 255.0
    rgb_pm = arr[..., :3] * alpha

    target_w, target_h = w // factor, h // factor
    rgb_pm_img = Image.fromarray(np.clip(np.round(rgb_pm), 0, 255).astype(np.uint8), mode="RGB")
    alpha_img = Image.fromarray(np.clip(np.round(arr[..., 3]), 0, 255).astype(np.uint8), mode="L")

    rgb_small = np.asarray(rgb_pm_img.resize((target_w, target_h), Image.Resampling.LANCZOS), dtype=np.float32)
    a_small = np.asarray(alpha_img.resize((target_w, target_h), Image.Resampling.LANCZOS), dtype=np.float32)

    a_norm = a_small[..., None] / 255.0
    out_rgb = np.zeros_like(rgb_small)
    mask = a_norm[..., 0] > (1.0 / 255.0)
    out_rgb[mask] = np.clip(rgb_small[mask] / a_norm[mask], 0.0, 255.0)

    out = np.empty((target_h, target_w, 4), dtype=np.uint8)
    out[..., :3] = np.round(out_rgb).astype(np.uint8)
    out[..., 3] = np.clip(np.round(a_small), 0, 255).astype(np.uint8)
    return Image.fromarray(out, mode="RGBA")


def alpha_bleed(rgba_array: np.ndarray, iterations: int = 8) -> np.ndarray:
    """Iteratively dilate RGB into alpha==0 neighbors to prevent bilinear dark fringes."""
    out = rgba_array.copy()
    valid = out[..., 3] > 0
    rgb = out[..., :3].astype(np.float32)
    h, w, _ = out.shape

    for _ in range(iterations):
        if valid.all():
            break
        acc = np.zeros((h, w, 3), dtype=np.float32)
        cnt = np.zeros((h, w), dtype=np.float32)

        for dy, dx in ((-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (-1, 1), (1, -1), (1, 1)):
            sy0 = max(0, -dy)
            sy1 = h - max(0, dy)
            dy0 = max(0, dy)
            dy1 = h - max(0, -dy)

            sx0 = max(0, -dx)
            sx1 = w - max(0, dx)
            dx0 = max(0, dx)
            dx1 = w - max(0, -dx)

            n_valid = valid[sy0:sy1, sx0:sx1]
            acc[dy0:dy1, dx0:dx1] += rgb[sy0:sy1, sx0:sx1] * n_valid[..., None]
            cnt[dy0:dy1, dx0:dx1] += n_valid

        fill_mask = (~valid) & (cnt > 0)
        if not fill_mask.any():
            break
        rgb[fill_mask] = acc[fill_mask] / cnt[fill_mask, None]
        valid[fill_mask] = True

    out[..., :3] = np.clip(np.round(rgb), 0, 255).astype(np.uint8)
    return out


def finalize_rgba(img_hi: Image.Image, factor: int, bleed_iterations: int = 8) -> Image.Image:
    """Premultiplied downsample + RGB alpha-bleed dilation."""
    small = downsample_premultiplied(img_hi, factor)
    arr = np.asarray(small, dtype=np.uint8)
    bled = alpha_bleed(arr, iterations=bleed_iterations)
    return Image.fromarray(bled, mode="RGBA")


def verify_strip_gutters(
    rgba_array: np.ndarray,
    strip_x_ranges: list[tuple[int, int]],
    min_gutter_px: int = 8,
) -> None:
    """Assert adjacent vertical strips are separated by >= min_gutter_px empty transparent columns."""
    h, w, _ = rgba_array.shape
    sorted_ranges = sorted(strip_x_ranges, key=lambda r: r[0])
    for idx in range(len(sorted_ranges) - 1):
        _, end_a = sorted_ranges[idx]
        start_b, _ = sorted_ranges[idx + 1]
        gutter_w = start_b - end_a
        if gutter_w < min_gutter_px:
            raise ValueError(
                f"Gutter between strip {idx} and {idx + 1} is {gutter_w}px (< {min_gutter_px}px required)"
            )
        if end_a < 0 or start_b > w:
            raise ValueError(f"Strip range out of texture bounds [0, {w}]")
        gutter_alpha = rgba_array[:, end_a:start_b, 3]
        if gutter_alpha.max() > 0:
            raise ValueError(
                f"Gutter [{end_a}:{start_b}] between strip {idx} and {idx + 1} contains non-transparent pixels "
                f"(max alpha={int(gutter_alpha.max())})"
            )


def verify_repeat_v_seam(rgba_array: np.ndarray) -> dict[str, float]:
    """Compute top-vs-bottom alpha/luminance continuity metadata for Repeat V textures."""
    top_a = rgba_array[0, :, 3].astype(np.float32)
    bot_a = rgba_array[-1, :, 3].astype(np.float32)
    max_diff = float(np.max(np.abs(top_a - bot_a)))
    mean_diff = float(np.mean(np.abs(top_a - bot_a)))
    return {"maxAlphaEdgeDiff": round(max_diff, 3), "meanAlphaEdgeDiff": round(mean_diff, 3)}


def verify_repeat_u_seam(rgba_array: np.ndarray) -> dict[str, float]:
    left_a = rgba_array[:, 0, 3].astype(np.float32)
    right_a = rgba_array[:, -1, 3].astype(np.float32)
    max_diff = float(np.max(np.abs(left_a - right_a)))
    mean_diff = float(np.mean(np.abs(left_a - right_a)))
    return {"maxAlphaEdgeDiff": round(max_diff, 3), "meanAlphaEdgeDiff": round(mean_diff, 3)}
