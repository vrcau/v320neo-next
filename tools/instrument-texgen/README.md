# V320neo-Next Instrument Texture Generator (`texgen`)

Reusable, declarative Python tool that compiles `<du>.spec.json` specifications into:

- Uncompressed `RGBA32` cockpit instrument textures (4× supersampled, premultiplied-alpha downsampled, RGB alpha-bleed dilated)
- `<du>_import_manifest.json` (Unity bottom-left origin sprite slices & import settings)
- `<du>_layout.json` (`512×512` logical rects in both top-left and Unity center-anchored coordinates)
- `<Du>TextureMetrics.cs` (UdonSharp 1.x compliant `public const` metrics)
- Optional offline software-composited QA previews and side-by-side comparison sheets

## Requirements

- [uv](https://docs.astral.sh/uv/) (Python 3.11+)
- Repository bundled `B612` / `B612 Mono` fonts (resolved automatically)

## Usage

```bash
cd tools/instrument-texgen
uv sync
uv run texgen build specs/isis.spec.json \
  --unity-root ../../src/Packages/org.vrcau.vpm.aircrafts.v320neo-next \
  --qa-out .local/qa/isis
```

To generate 3-panel comparison sheets (`[Reference | Offline Preview | Abs Diff x2]`), pass `--ref-dir <local-ref-png-dir>`.
When `--unity-root` is set, intermediate `<du>_import_manifest.json` and `<du>_layout.json` contracts are written to gitignored `.local/contracts/<id>/` (override with `--contracts-out`) so they never pollute the Unity package.
Keep all local reference PNGs, intermediate contracts, and QA renders under gitignored `.local/`.

## Reusable Primitives

- `pitchLadder` (`src/texgen/primitives/pitch_ladder.py`) — transparent `-90°..+90°` pitch scale with excessive-attitude chevrons
- `speedTape` (`src/texgen/primitives/linear_tape.py`) — configurable vertical tape with tick/dot/label rules
- `altTapeDrum` (`src/texgen/primitives/repeat_drum_strip.py`) — 3-strip `Repeat V` texture with `≥ 8 px` transparent gutters and modulo wraparound
- `symbolAtlas` (`src/texgen/primitives/symbol_atlas.py`) — shelf-packed vector symbol atlas emitting Unity bottom-left sprite rects
