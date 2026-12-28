"""Clean-room visual comparison utility: MAE, amplified diff, zoomed ROI contact sheets, and color probes."""

from __future__ import annotations

import json
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

from texgen.postprocess import parse_hex_color


def _load_rgb(path: Path, size: tuple[int, int] | None = None) -> Image.Image:
    img = Image.open(path).convert("RGB")
    if size is not None and img.size != size:
        img = img.resize(size, Image.Resampling.LANCZOS)
    return img


def compute_metrics(
    ref_rgb: np.ndarray,
    cand_rgb: np.ndarray,
    diff_threshold: int = 12,
) -> dict[str, float]:
    """Compute MAE, max channel error, and percentage of pixels exceeding diff_threshold."""
    abs_diff = np.abs(ref_rgb.astype(np.int16) - cand_rgb.astype(np.int16))
    mae = float(abs_diff.mean())
    max_err = int(abs_diff.max()) if abs_diff.size else 0
    pix_max = abs_diff.max(axis=2)
    pct_over = float((pix_max > diff_threshold).mean() * 100.0) if pix_max.size else 0.0
    return {
        "mae": round(mae, 3),
        "maxError": float(max_err),
        "pctOverThreshold": round(pct_over, 3),
    }


def make_three_panel(
    ref_img: Image.Image,
    cand_img: Image.Image,
    diff_gain: int = 4,
) -> Image.Image:
    """Create [Ref | Cand | Diff*gain] side-by-side RGB image."""
    ref_rgb_img = ref_img.convert("RGB")
    cand_rgb_img = cand_img.convert("RGB")
    if ref_rgb_img.size != cand_rgb_img.size:
        ref_rgb_img = ref_rgb_img.resize(cand_rgb_img.size, Image.Resampling.LANCZOS)

    ref_arr = np.asarray(ref_rgb_img, dtype=np.int16)
    cand_arr = np.asarray(cand_rgb_img, dtype=np.int16)
    diff_arr = np.clip(np.abs(ref_arr - cand_arr) * max(1, int(diff_gain)), 0, 255).astype(np.uint8)
    diff_img = Image.fromarray(diff_arr, mode="RGB")

    w, h = cand_rgb_img.size
    sheet = Image.new("RGB", (w * 3, h), (16, 16, 16))
    sheet.paste(ref_rgb_img, (0, 0))
    sheet.paste(cand_rgb_img, (w, 0))
    sheet.paste(diff_img, (w * 2, 0))
    return sheet


def make_roi_contact_sheet(
    ref_img: Image.Image,
    cand_img: Image.Image,
    rois: list[dict],
    zoom: int = 2,
    diff_gain: int = 4,
    diff_threshold: int = 12,
) -> tuple[Image.Image, list[dict]]:
    """Stack [Ref_crop | Cand_crop | Diff_crop] at zoom× per ROI with header MAE labels."""
    ref_rgb_img = ref_img.convert("RGB")
    cand_rgb_img = cand_img.convert("RGB")
    if ref_rgb_img.size != cand_rgb_img.size:
        ref_rgb_img = ref_rgb_img.resize(cand_rgb_img.size, Image.Resampling.LANCZOS)

    img_w, img_h = cand_rgb_img.size
    ref_arr = np.asarray(ref_rgb_img, dtype=np.int16)
    cand_arr = np.asarray(cand_rgb_img, dtype=np.int16)

    scale = max(1, int(zoom))
    header_h = 20
    pad = 8
    rows: list[tuple[Image.Image, dict]] = []
    max_row_w = 0
    total_h = pad

    for roi in rois:
        name = str(roi.get("name", "roi"))
        x0 = max(0, min(img_w - 1, int(round(float(roi["x"])))))
        y0 = max(0, min(img_h - 1, int(round(float(roi["y"])))))
        rw = max(1, min(img_w - x0, int(round(float(roi["w"])))))
        rh = max(1, min(img_h - y0, int(round(float(roi["h"])))))

        r_crop_arr = ref_arr[y0 : y0 + rh, x0 : x0 + rw]
        c_crop_arr = cand_arr[y0 : y0 + rh, x0 : x0 + rw]
        d_crop_arr = np.clip(np.abs(r_crop_arr - c_crop_arr) * max(1, int(diff_gain)), 0, 255).astype(np.uint8)
        m = compute_metrics(r_crop_arr, c_crop_arr, diff_threshold=diff_threshold)

        r_crop = Image.fromarray(r_crop_arr.astype(np.uint8), mode="RGB").resize((rw * scale, rh * scale), Image.Resampling.NEAREST)
        c_crop = Image.fromarray(c_crop_arr.astype(np.uint8), mode="RGB").resize((rw * scale, rh * scale), Image.Resampling.NEAREST)
        d_crop = Image.fromarray(d_crop_arr, mode="RGB").resize((rw * scale, rh * scale), Image.Resampling.NEAREST)

        label = f"{name}  [{x0},{y0} {rw}x{rh}]  MAE={m['mae']:.2f}  max={int(m['maxError'])}  >{diff_threshold}={m['pctOverThreshold']:.1f}%"
        label_w = int(ImageDraw.Draw(Image.new("RGB", (1, 1))).textlength(label))
        row_w = max(rw * scale * 3 + pad * 2, label_w + 12)
        row_h = header_h + rh * scale
        row_img = Image.new("RGB", (row_w, row_h), (24, 28, 34))
        draw = ImageDraw.Draw(row_img)
        draw.text((4, 4), label, fill=(230, 236, 245))
        row_img.paste(r_crop, (0, header_h))
        row_img.paste(c_crop, (rw * scale + pad, header_h))
        row_img.paste(d_crop, ((rw * scale + pad) * 2, header_h))

        meta = {"name": name, "x": x0, "y": y0, "w": rw, "h": rh, **m}
        rows.append((row_img, meta))
        max_row_w = max(max_row_w, row_w)
        total_h += row_h + pad

    sheet = Image.new("RGB", (max(1, max_row_w + pad * 2), max(1, total_h)), (14, 16, 20))
    cy = pad
    roi_metrics: list[dict] = []
    for row_img, meta in rows:
        sheet.paste(row_img, (pad, cy))
        cy += row_img.height + pad
        roi_metrics.append(meta)

    return sheet, roi_metrics


def check_color_probes(cand_img: Image.Image, probes: list[dict]) -> list[dict]:
    """Check top-left pixel coordinates against expected hex RGB values within tolerance."""
    rgb_img = cand_img.convert("RGB")
    w, h = rgb_img.size
    results: list[dict] = []
    for probe in probes:
        name = str(probe.get("name", "probe"))
        x = max(0, min(w - 1, int(round(float(probe["x"])))))
        y = max(0, min(h - 1, int(round(float(probe["y"])))))
        exp_hex = str(probe["expectedHex"])
        tol = int(probe.get("tol", 12))
        er, eg, eb, _ = parse_hex_color(exp_hex)
        ar, ag, ab = rgb_img.getpixel((x, y))
        max_delta = max(abs(ar - er), abs(ag - eg), abs(ab - eb))
        results.append(
            {
                "name": name,
                "x": x,
                "y": y,
                "expectedHex": exp_hex.upper(),
                "actualHex": f"#{ar:02X}{ag:02X}{ab:02X}",
                "maxDelta": int(max_delta),
                "tol": tol,
                "passed": bool(max_delta <= tol),
            }
        )
    return results


def run_compare_single(
    ref_path: Path,
    cand_path: Path,
    out_path: Path | None = None,
    roi_out: Path | None = None,
    rois_json: Path | None = None,
    diff_gain: int = 4,
    roi_zoom: int = 2,
    diff_threshold: int = 12,
    mae_threshold: float | None = None,
) -> dict:
    cand_img = _load_rgb(cand_path)
    ref_img = _load_rgb(ref_path, size=cand_img.size)

    ref_arr = np.asarray(ref_img, dtype=np.int16)
    cand_arr = np.asarray(cand_img, dtype=np.int16)
    metrics = compute_metrics(ref_arr, cand_arr, diff_threshold=diff_threshold)

    if out_path is not None:
        out_path.parent.mkdir(parents=True, exist_ok=True)
        make_three_panel(ref_img, cand_img, diff_gain=diff_gain).save(out_path)

    roi_metrics: list[dict] = []
    if rois_json is not None and rois_json.is_file():
        rois = json.loads(rois_json.read_text(encoding="utf-8"))
        if isinstance(rois, list) and rois:
            sheet, roi_metrics = make_roi_contact_sheet(
                ref_img,
                cand_img,
                rois,
                zoom=roi_zoom,
                diff_gain=diff_gain,
                diff_threshold=diff_threshold,
            )
            if roi_out is not None:
                roi_out.parent.mkdir(parents=True, exist_ok=True)
                sheet.save(roi_out)

    passed = True if mae_threshold is None else (metrics["mae"] <= mae_threshold)
    report = {
        "ref": str(ref_path),
        "cand": str(cand_path),
        **metrics,
        "maeThreshold": mae_threshold,
        "passed": passed,
        "rois": roi_metrics,
    }
    print(
        f"[texgen compare] MAE={metrics['mae']:.3f}  max={int(metrics['maxError'])}  "
        f">{diff_threshold}={metrics['pctOverThreshold']:.2f}%  passed={passed}"
    )
    return report


def run_compare_batch(
    spec_path: Path,
    ref_dir: Path,
    cand_dir: Path,
    cand_pattern: str = "{name}.png",
    ref_pattern: str | None = None,
    out_dir: Path | None = None,
    mae_threshold: float = 5.0,
    diff_gain: int = 4,
    roi_zoom: int = 2,
    diff_threshold: int = 12,
) -> dict:
    spec = json.loads(spec_path.read_text(encoding="utf-8"))
    rois = spec.get("qaRois", [])
    probes_by_scenario = spec.get("qaColorProbes", {})
    save_dir = out_dir or (cand_dir / "compare")
    save_dir.mkdir(parents=True, exist_ok=True)

    results: list[dict] = []
    all_passed = True

    for sc in spec.get("qaScenarios", []):
        name = str(sc["name"])
        cand_path = cand_dir / cand_pattern.format(name=name)
        if ref_pattern is not None:
            ref_path = ref_dir / ref_pattern.format(name=name)
        else:
            ref_file = sc.get("refFile")
            if not ref_file:
                continue
            ref_path = ref_dir / str(ref_file)

        if not ref_path.is_file() or not cand_path.is_file():
            continue

        cand_img = _load_rgb(cand_path)
        ref_img = _load_rgb(ref_path, size=cand_img.size)
        ref_arr = np.asarray(ref_img, dtype=np.int16)
        cand_arr = np.asarray(cand_img, dtype=np.int16)
        metrics = compute_metrics(ref_arr, cand_arr, diff_threshold=diff_threshold)

        cmp_path = save_dir / f"compare_{name}.png"
        make_three_panel(ref_img, cand_img, diff_gain=diff_gain).save(cmp_path)

        roi_metrics: list[dict] = []
        if isinstance(rois, list) and rois:
            roi_sheet, roi_metrics = make_roi_contact_sheet(
                ref_img,
                cand_img,
                rois,
                zoom=roi_zoom,
                diff_gain=diff_gain,
                diff_threshold=diff_threshold,
            )
            roi_sheet.save(save_dir / f"roi_{name}.png")

        probe_results: list[dict] = []
        sc_probes = probes_by_scenario.get(name, []) if isinstance(probes_by_scenario, dict) else []
        if sc_probes:
            probe_results = check_color_probes(cand_img, sc_probes)

        probes_ok = all(p["passed"] for p in probe_results)
        sc_passed = (metrics["mae"] <= mae_threshold) and probes_ok
        if not sc_passed:
            all_passed = False

        results.append(
            {
                "name": name,
                "ref": str(ref_path),
                "cand": str(cand_path),
                "comparePng": str(cmp_path),
                **metrics,
                "probes": probe_results,
                "rois": roi_metrics,
                "passed": sc_passed,
            }
        )
        probe_note = ""
        if probe_results:
            bad = [p["name"] for p in probe_results if not p["passed"]]
            probe_note = f"  probes={'PASS' if not bad else 'FAIL:' + ','.join(bad)}"
        print(
            f"[texgen compare] {name:24s} MAE={metrics['mae']:5.2f}  "
            f"max={int(metrics['maxError']):3d}  >{diff_threshold}={metrics['pctOverThreshold']:5.2f}%"
            f"{probe_note}  [{'PASS' if sc_passed else 'FAIL'}]"
        )

    report = {
        "instrument": str(spec.get("instrument", "")),
        "spec": str(spec_path),
        "maeThreshold": mae_threshold,
        "diffGain": diff_gain,
        "roiZoom": roi_zoom,
        "diffThreshold": diff_threshold,
        "scenarioCount": len(results),
        "passed": all_passed and len(results) > 0,
        "scenarios": results,
    }
    report_path = save_dir / "qa_report.json"
    report_path.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(f"[texgen compare] Wrote report: {report_path} (passed={report['passed']})")
    return report
