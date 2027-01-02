"""Command-line entry point for the reusable instrument texture generator."""

from __future__ import annotations

import argparse
import json
from pathlib import Path
import sys

from texgen.compare import run_compare_batch, run_compare_single
from texgen.compositor import run_qa_composites
from texgen.emitters import emit_import_manifest, emit_layout_json, emit_metrics_cs
from texgen.fonts import resolve_font_dir
from texgen.primitives.compass_rose import generate_arc_compass_rose, generate_compass_rose
from texgen.primitives.heading_tape import generate_heading_tape
from texgen.primitives.linear_tape import generate_linear_tape
from texgen.primitives.pitch_ladder import generate_pitch_ladder
from texgen.primitives.repeat_drum_strip import generate_alt_tape_drum
from texgen.primitives.symbol_atlas import generate_symbol_atlas


def build_from_spec(
    spec_path: Path,
    unity_root: Path | None,
    ref_dir: Path | None,
    qa_out: Path | None,
    out_dir: Path | None,
    contracts_out: Path | None = None,
) -> None:
    spec = json.loads(spec_path.read_text(encoding="utf-8"))
    inst_name = str(spec["instrument"])
    inst_id = str(spec["id"])
    namespace = str(spec["namespace"])
    supersample = int(spec.get("supersample", 4))
    bleed_iter = int(spec.get("alphaBleedIterations", 8))
    palette = dict(spec.get("palette", {}))
    canvas_w = int(spec["canvas"]["width"])
    canvas_h = int(spec["canvas"]["height"])

    font_dir = resolve_font_dir()

    if unity_root is not None:
        tex_dir = unity_root / spec["unityPaths"]["texturesDir"]
        metrics_path = unity_root / spec["unityPaths"]["metricsFile"]
        contracts_dir = contracts_out or (Path(".local") / "contracts" / inst_id)
    else:
        base = out_dir or (Path("out") / inst_id)
        tex_dir = base / "Textures"
        metrics_path = base / f"{inst_name.capitalize()}TextureMetrics.cs"
        contracts_dir = contracts_out or base

    tex_dir.mkdir(parents=True, exist_ok=True)
    contracts_dir.mkdir(parents=True, exist_ok=True)

    textures_cfg = spec.get("textures", {})
    generated_images = {}
    textures_meta: list[dict] = []
    sprites_by_name: dict[str, dict] = {}
    all_constants: dict[str, int | float] = {
        "CanvasWidth": canvas_w,
        "CanvasHeight": canvas_h,
    }

    # Layout constants (helpful for shader clip setup in UdonSharp)
    adi = spec.get("layout", {}).get("adi")
    if adi:
        all_constants["AdiX"] = float(adi["x"])
        all_constants["AdiY"] = float(adi["y"])
        all_constants["AdiW"] = float(adi["w"])
        all_constants["AdiH"] = float(adi["h"])
        all_constants["AdiArcRadius"] = float(adi.get("arcRadius", 0.0))
        all_constants["AdiSagitta"] = float(adi.get("sagitta", 0.0))
        if "capLimitPx" in adi:
            all_constants["AdiCapLimitPx"] = float(adi["capLimitPx"])
        if "capLinePx" in adi:
            all_constants["AdiCapLinePx"] = float(adi["capLinePx"])
        if "raRisingStartFt" in adi:
            all_constants["AdiRaRisingStartFt"] = float(adi["raRisingStartFt"])
        if "raPxPerFt" in adi:
            all_constants["AdiRaPxPerFt"] = float(adi["raPxPerFt"])

    # 1) Pitch ladder
    if "pitchLadder" in textures_cfg:
        cfg = textures_cfg["pitchLadder"]
        fname = cfg.get("file", f"{inst_name}_PitchLadder.png")
        img, m = generate_pitch_ladder(cfg, palette, supersample, bleed_iter, font_dir=font_dir)
        img.save(tex_dir / fname)
        generated_images["pitchLadder"] = img
        all_constants.update(m)
        textures_meta.append(
            {
                "file": fname,
                "width": img.width,
                "height": img.height,
                "textureType": "Default",
                "format": "RGBA32",
                "sRGB": True,
                "mipmap": False,
                "filterMode": "Bilinear",
                "wrapU": "Clamp",
                "wrapV": "Clamp",
                "sprites": [],
            }
        )

    # 2) Linear speed tape
    if "speedTape" in textures_cfg:
        cfg = textures_cfg["speedTape"]
        fname = cfg.get("file", f"{inst_name}_SpeedTape.png")
        img, m = generate_linear_tape(cfg, palette, supersample, bleed_iter, font_dir=font_dir)
        img.save(tex_dir / fname)
        generated_images["speedTape"] = img
        all_constants.update(m)
        textures_meta.append(
            {
                "file": fname,
                "width": img.width,
                "height": img.height,
                "textureType": "Default",
                "format": "RGBA32",
                "sRGB": True,
                "mipmap": False,
                "filterMode": "Bilinear",
                "wrapU": "Clamp",
                "wrapV": "Clamp",
                "sprites": [],
            }
        )

    # 3) Altitude tape + 20ft/100ft repeating drums
    if "altTapeDrum" in textures_cfg:
        cfg = textures_cfg["altTapeDrum"]
        fname = cfg.get("file", f"{inst_name}_AltTape_Drum.png")
        img, m = generate_alt_tape_drum(cfg, palette, supersample, bleed_iter, font_dir=font_dir)
        img.save(tex_dir / fname)
        generated_images["altTapeDrum"] = img
        seam = m.pop("_seamCheck", None)
        all_constants.update(m)
        if seam:
            print(f"[texgen] AltTape_Drum Repeat-V seam check: {seam}")
        textures_meta.append(
            {
                "file": fname,
                "width": img.width,
                "height": img.height,
                "textureType": "Default",
                "format": "RGBA32",
                "sRGB": True,
                "mipmap": False,
                "filterMode": "Bilinear",
                "wrapU": "Clamp",
                "wrapV": "Repeat",
                "sprites": [],
            }
        )

    # 4) Horizontal heading tape (Repeat-U)
    if "headingTape" in textures_cfg:
        cfg = textures_cfg["headingTape"]
        fname = cfg.get("file", f"{inst_name}_HeadingTape.png")
        img, m = generate_heading_tape(cfg, palette, supersample, bleed_iter, font_dir=font_dir)
        img.save(tex_dir / fname)
        generated_images["headingTape"] = img
        seam = m.pop("_seamCheck", None)
        all_constants.update(m)
        if seam:
            print(f"[texgen] HeadingTape Repeat-U seam check: {seam}")
        textures_meta.append(
            {
                "file": fname,
                "width": img.width,
                "height": img.height,
                "textureType": "Default",
                "format": "RGBA32",
                "sRGB": True,
                "mipmap": False,
                "filterMode": "Bilinear",
                "wrapU": "Repeat",
                "wrapV": "Clamp",
                "sprites": [],
            }
        )

    # 5) Symbol atlas
    if "symbolAtlas" in textures_cfg:
        cfg = textures_cfg["symbolAtlas"]
        fname = cfg.get("file", f"{inst_name}_Symbols_Atlas.png")
        img, sprites = generate_symbol_atlas(cfg, palette, supersample, bleed_iter, font_dir=font_dir)
        img.save(tex_dir / fname)
        generated_images["symbolAtlas"] = img
        for sp in sprites:
            sprites_by_name[sp["name"]] = sp
        textures_meta.append(
            {
                "file": fname,
                "width": img.width,
                "height": img.height,
                "textureType": "SpriteMultiple",
                "format": "RGBA32",
                "sRGB": True,
                "mipmap": False,
                "filterMode": "Bilinear",
                "wrapU": "Clamp",
                "wrapV": "Clamp",
                "sprites": sprites,
            }
        )

    # 6) Rotating 360-degree compass rose
    if "compassRose" in textures_cfg:
        cfg = textures_cfg["compassRose"]
        fname = cfg.get("file", f"{inst_name}_CompassRose.png")
        img, m = generate_compass_rose(cfg, palette, supersample, bleed_iter, font_dir=font_dir)
        img.save(tex_dir / fname)
        generated_images["compassRose"] = img
        all_constants.update(m)
        textures_meta.append(
            {
                "file": fname,
                "width": img.width,
                "height": img.height,
                "textureType": "Default",
                "format": "RGBA32",
                "sRGB": True,
                "mipmap": False,
                "filterMode": "Bilinear",
                "wrapU": "Clamp",
                "wrapV": "Clamp",
                "sprites": [],
            }
        )

    # 7) Rotating 360-degree enlarged ARC compass rose
    if "arcCompassRose" in textures_cfg:
        cfg = textures_cfg["arcCompassRose"]
        fname = cfg.get("file", f"{inst_name}_ArcCompassRose.png")
        img, m = generate_arc_compass_rose(cfg, palette, supersample, bleed_iter, font_dir=font_dir)
        img.save(tex_dir / fname)
        generated_images["arcCompassRose"] = img
        all_constants.update(m)
        textures_meta.append(
            {
                "file": fname,
                "width": img.width,
                "height": img.height,
                "textureType": "Default",
                "format": "RGBA32",
                "sRGB": True,
                "mipmap": False,
                "filterMode": "Bilinear",
                "wrapU": "Clamp",
                "wrapV": "Clamp",
                "sprites": [],
            }
        )

    # Emit intermediate contracts outside Unity when --unity-root is used
    manifest_path = contracts_dir / f"{inst_id}_import_manifest.json"
    layout_path = contracts_dir / f"{inst_id}_layout.json"
    class_name = f"{spec.get('metricsClassPrefix', inst_name.title())}TextureMetrics"

    emit_import_manifest(inst_name, textures_meta, manifest_path)
    emit_layout_json(inst_name, canvas_w, canvas_h, spec.get("layout", {}), layout_path, palette=palette)
    emit_metrics_cs(namespace, class_name, all_constants, metrics_path)

    print(f"[texgen] Wrote {len(textures_meta)} textures to {tex_dir}")
    print(f"[texgen] Wrote manifest: {manifest_path}")
    print(f"[texgen] Wrote layout:   {layout_path}")
    print(f"[texgen] Wrote metrics:  {metrics_path}")

    # Offline QA compositor
    if qa_out is not None and spec.get("qaScenarios"):
        qa_files = run_qa_composites(
            spec,
            generated_images,
            sprites_by_name,
            all_constants,
            qa_out=qa_out,
            ref_dir=ref_dir,
            font_dir=font_dir,
        )
        print(f"[texgen] Wrote {len(qa_files)} offline QA image(s) to {qa_out}")


def main(argv: list[str] | None = None) -> None:
    parser = argparse.ArgumentParser(prog="texgen", description="V320neo-Next Instrument Texture Generator")
    sub = parser.add_subparsers(dest="command", required=True)

    p_build = sub.add_parser("build", help="Build textures, manifest, layout, metrics, and offline QA images from a spec JSON")
    p_build.add_argument("spec", type=Path, help="Path to <du>.spec.json")
    p_build.add_argument("--unity-root", type=Path, default=None, help="Path to Unity package root (org.vrcau.vpm.aircrafts.v320neo-next)")
    p_build.add_argument("--out-dir", type=Path, default=None, help="Fallback output directory when --unity-root is omitted")
    p_build.add_argument("--contracts-out", type=Path, default=None, help="Output directory for intermediate *_import_manifest.json and *_layout.json contracts (defaults to .local/contracts/<id> when --unity-root is set)")
    p_build.add_argument("--ref-dir", type=Path, default=None, help="Optional local reference PNG directory for side-by-side QA sheets")
    p_build.add_argument("--qa-out", type=Path, default=None, help="Optional output directory for offline QA preview/comparison PNGs")

    p_cmp = sub.add_parser("compare", help="Compare reference and rendered PNGs (MAE, amplified diff, 2x ROI contact sheet, color probes)")
    p_cmp.add_argument("--ref", type=Path, default=None, help="Single reference PNG path")
    p_cmp.add_argument("--cand", type=Path, default=None, help="Single candidate PNG path")
    p_cmp.add_argument("--out", type=Path, default=None, help="Output 3-panel compare PNG path (single mode)")
    p_cmp.add_argument("--roi-out", type=Path, default=None, help="Output zoomed ROI contact sheet PNG path (single mode)")
    p_cmp.add_argument("--rois-json", type=Path, default=None, help="Optional JSON file containing list of {name,x,y,w,h} ROIs (single mode)")
    p_cmp.add_argument("--spec", type=Path, default=None, help="Spec JSON path (batch mode)")
    p_cmp.add_argument("--ref-dir", type=Path, default=None, help="Reference PNG directory (batch mode)")
    p_cmp.add_argument("--cand-dir", type=Path, default=None, help="Candidate PNG directory (batch mode)")
    p_cmp.add_argument("--cand-pattern", type=str, default="{name}.png", help="Candidate filename pattern (batch mode)")
    p_cmp.add_argument("--ref-pattern", type=str, default=None, help="Optional reference filename pattern overriding spec refFile (batch mode)")
    p_cmp.add_argument("--out-dir", type=Path, default=None, help="Output directory for compare PNGs and qa_report.json (batch mode)")
    p_cmp.add_argument("--mae-threshold", type=float, default=5.0, help="Max allowed MAE per scenario")
    p_cmp.add_argument("--diff-gain", type=int, default=4, help="Amplification factor for diff panel")
    p_cmp.add_argument("--roi-zoom", type=int, default=2, help="Nearest-neighbor zoom factor for ROI contact sheets")
    p_cmp.add_argument("--diff-threshold", type=int, default=12, help="Channel error threshold for percent-over-threshold metric")
    p_cmp.add_argument("--fail-on-threshold", action="store_true", help="Exit non-zero if any scenario exceeds MAE threshold or fails a color probe")

    args = parser.parse_args(argv)
    if args.command == "build":
        build_from_spec(
            spec_path=args.spec,
            unity_root=args.unity_root,
            ref_dir=args.ref_dir,
            qa_out=args.qa_out,
            out_dir=args.out_dir,
            contracts_out=args.contracts_out,
        )
    elif args.command == "compare":
        if args.spec is not None and args.ref_dir is not None and args.cand_dir is not None:
            report = run_compare_batch(
                spec_path=args.spec,
                ref_dir=args.ref_dir,
                cand_dir=args.cand_dir,
                cand_pattern=args.cand_pattern,
                ref_pattern=args.ref_pattern,
                out_dir=args.out_dir,
                mae_threshold=args.mae_threshold,
                diff_gain=args.diff_gain,
                roi_zoom=args.roi_zoom,
                diff_threshold=args.diff_threshold,
            )
            if args.fail_on_threshold and not report["passed"]:
                sys.exit(1)
        elif args.ref is not None and args.cand is not None:
            report = run_compare_single(
                ref_path=args.ref,
                cand_path=args.cand,
                out_path=args.out,
                roi_out=args.roi_out,
                rois_json=args.rois_json,
                diff_gain=args.diff_gain,
                roi_zoom=args.roi_zoom,
                diff_threshold=args.diff_threshold,
                mae_threshold=args.mae_threshold if args.fail_on_threshold else None,
            )
            if args.fail_on_threshold and not report["passed"]:
                sys.exit(1)
        else:
            parser.error("compare requires either (--ref and --cand) or (--spec, --ref-dir, and --cand-dir)")


if __name__ == "__main__":
    main()
