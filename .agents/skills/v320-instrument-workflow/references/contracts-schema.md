# Instrument Pipeline Contracts Schema

All generated contracts enforce **Unity bottom-left origin** (`x=0..W`, `y=0..H`, `u=0..1`, `v=0..1`) at emission time. Internally, `texgen` draws in top-left image space and converts automatically.

---

## 1. Declarative Spec (`tools/instrument-texgen/specs/<du>.spec.json`)

```json
{
  "schemaVersion": 1,
  "instrument": "ISIS",
  "id": "isis",
  "namespace": "VAU.V320NeoNext.Runtime.Systems.Instruments.Isis",
  "unityPaths": {
    "texturesDir": "Aircraft/Scripts/Systems/Instruments/Isis/Textures",
    "metricsFile": "Aircraft/Scripts/Systems/Instruments/Isis/Generated/IsisTextureMetrics.cs"
  },
  "canvas": { "width": 512, "height": 512 },
  "supersample": 4,
  "alphaBleedIterations": 8,
  "palette": {
    "sky": "#0070B8",
    "ground": "#963C1A",
    "green": "#3FFF43",
    "cyan": "#30FFFF",
    "yellow": "#FFE000",
    "amber": "#FD7D22",
    "magenta": "#FF00FF",
    "red": "#FC0019",
    "white": "#FFFFFF",
    "black": "#000000"
  },
  "textures": {
    "pitchLadder": { "...": "see primitive options in tools/instrument-texgen/src/texgen/primitives/" },
    "speedTape": { "...": "..." },
    "altTapeDrum": { "...": "..." },
    "symbolAtlas": { "...": "..." }
  },
  "layout": {
    "adi": { "x": 102, "y": 83, "w": 298, "h": 332, "arcRadius": 609.0, "sagitta": 18.5 }
  },
  "qaRois": [
    { "name": "fma_row1", "x": 0, "y": 0, "w": 220, "h": 36 },
    { "name": "alt_box", "x": 370, "y": 230, "w": 90, "h": 60 }
  ],
  "qaColorProbes": {
    "cruise": [
      { "name": "sky", "x": 160, "y": 210, "expectedHex": "#0698FF", "tol": 18 },
      { "name": "ground", "x": 160, "y": 310, "expectedHex": "#9C480C", "tol": 12 }
    ]
  },
  "qaScenarios": [
    { "name": "cruise", "refFile": "001_isis.png", "state": { "pitchDeg": 0, "rollDeg": 0, "iasKt": 266, "altFt": 36000, "mach": 0.78, "baro": "STD" } }
  ]
}
```

- `qaRois` *(optional)*: list of top-left pixel regions `{ name, x, y, w, h }` rendered at `2×` nearest-neighbor in `[Ref | Cand | Diff*gain]` ROI contact sheets (`qa_roi_*.png` / `roi_*.png`).
- `qaColorProbes` *(optional)*: map of scenario name → pixel checks `{ name, x, y, expectedHex, tol }` catching sRGB/Linear or palette regressions automatically.

---

## 2. Import Manifest (`<du>_import_manifest.json`, Schema v1)

Emitted to gitignored `tools/instrument-texgen/.local/contracts/<du>/` (never inside the Unity package). Consumed during Stage 3 via Unity MCP `script_eval` to configure `.png.meta` import settings.

```json
{
  "instrument": "ISIS",
  "schemaVersion": 1,
  "textures": [
    {
      "file": "ISIS_AltTape_Drum.png",
      "width": 256,
      "height": 256,
      "textureType": "Default",
      "format": "RGBA32",
      "sRGB": true,
      "mipmap": false,
      "filterMode": "Bilinear",
      "wrapU": "Clamp",
      "wrapV": "Repeat",
      "sprites": []
    },
    {
      "file": "ISIS_Symbols_Atlas.png",
      "width": 512,
      "height": 512,
      "textureType": "SpriteMultiple",
      "format": "RGBA32",
      "sRGB": true,
      "mipmap": false,
      "filterMode": "Bilinear",
      "wrapU": "Clamp",
      "wrapV": "Clamp",
      "sprites": [
        { "name": "sym_aircraft_fixed", "x": 8, "y": 8, "w": 180, "h": 36, "pivotX": 0.5, "pivotY": 0.5 }
      ]
    }
  ]
}
```

- `wrapU` / `wrapV`: `"Clamp"` or `"Repeat"`.
- `textureType`: `"Default"` or `"SpriteMultiple"`.
- Sprite `x, y, w, h`: integer pixels with **bottom-left `(0,0)`** matching `UnityEngine.Rect`.

---

## 3. Texture Metrics (`<Du>TextureMetrics.cs`)

**UdonSharp 1.x Constraint**: MUST contain **only `public const float` and `public const int`** fields (zero `static readonly`, zero mutable static state, zero properties).

Example fields emitted for `ISIS`:
- `CanvasWidth`, `CanvasHeight`
- `PitchTexWidth`, `PitchTexHeight`, `PitchUvAtZero`, `PitchUvPerDeg`, `PitchMinDeg`, `PitchMaxDeg`, `PitchVisibleTopDeg`, `PitchVisibleBottomDeg`
- `SpdTexWidth`, `SpdTexHeight`, `SpdMinKt`, `SpdMaxKt`, `SpdTransitionKt`, `SpdUvAtMin`, `SpdUvPerKt`, `SpdVisibleSpanUv`
- `AltTexWidth`, `AltTexHeight`, `AltFeetPerRepeat`, `AltVisibleSpanRepeat`, `AltStrip0MinU`, `AltStrip0MaxU`, `AltDrum20MinU`, `AltDrum20MaxU`, `AltDrum100MinU`, `AltDrum100MaxU`, `AltTexInvW`
- `AdiX`, `AdiY`, `AdiW`, `AdiH`, `AdiArcRadius`, `AdiSagitta`

---

## 4. Layout Contract (`<du>_layout.json`)

Emitted to gitignored `tools/instrument-texgen/.local/contracts/<du>/` (never inside the Unity package). Consumed during Stage 3 via Unity MCP `script_eval` to build DU prefabs as the **single source of truth**:
- `palette`: hex color palette copied from `<du>.spec.json`.
- `elements.<key>.topLeft`: `{ x, y, w, h }` in logical canvas pixels (`512×512`, `y` down — matches measured screenshots).
- `elements.<key>.unityCenter`: `{ anchoredX, anchoredY, width, height }` relative to a centered `512×512` `RectTransform` (`anchoredX = x + w/2 - W/2`, `anchoredY = H/2 - (y + h/2)`).
- Extra per-element keys (e.g., `font`, `fontSize`, `align`, `color`, `zOrder`, `strokePx`, `arcRadius`, `sagitta`) pass through verbatim into `<du>_layout.json`.

---

## 5. Behavior & Bus Contract (`.local/contracts/<du>/behavior_contract.md`)

Required before writing `<Du>DataAdapter.cs` or `<Du>Controller.cs` in Stage 3 (gitignored local contract):
1. **FCOM Rules Table**: every mode, box timer, flash/pulse condition, color switch, inhibition gate, formatting rule, and failure-flag vs no-signal distinction — with exact `fcom.cmd` doc code + page number and explicit CEO vs NEO notes.
2. **Bus & Legacy Publisher Audit Table**: every `AvionicsBus*DataId` and legacy dependency field consumed, with its **writer source file & line**, exact units, pre-applied multipliers (e.g., avoid double `* 10`), sign convention (e.g., `+` = right bank / left stick), and ground/flare/armed/active edge cases.
3. **TODO Placeholders**: any temporary hardcoded fallback or missing bus signal explicitly marked `// TODO` in runtime code.

---

## 6. Visual Diff CLI & Report (`uv run texgen compare` / `qa_report.json`)

Batch mode (compares Unity RT against Stage 2 offline renders or Stage 2 against reference PNGs):
```text
uv run texgen compare \
  --spec specs/<du>.spec.json \
  --ref-dir .local/qa/<du> --ref-pattern "qa_offline_{name}.png" \
  --cand-dir .local/qa/unity_<du> \
  --out-dir .local/qa/unity_<du>/compare \
  --mae-threshold 5.0 --diff-gain 4 --roi-zoom 2 --fail-on-threshold
```

Single-pair mode (for targeted spot-checks or ad-hoc bug repros):
```text
uv run texgen compare \
  --ref <ref.png> --cand <cand.png> \
  --out <compare.png> --roi-out <roi.png> --rois-json <rois.json>
```

Outputs `compare_<name>.png` (`[Ref | Cand | Diff*gain]`), `roi_<name>.png` (`2×` zoomed crops with local MAE headers when `qaRois` is configured), and `qa_report.json`:
```json
{
  "instrument": "PFD",
  "maeThreshold": 5.0,
  "passed": true,
  "scenarios": [
    {
      "name": "cruise",
      "mae": 3.89,
      "maxError": 255.0,
      "pctOverThreshold": 6.4,
      "probes": [{ "name": "sky", "expectedHex": "#0698FF", "actualHex": "#1699FF", "maxDelta": 16, "tol": 18, "passed": true }],
      "rois": [{ "name": "fma_row1", "x": 0, "y": 0, "w": 220, "h": 36, "mae": 4.5, "maxError": 255.0, "pctOverThreshold": 9.7 }],
      "passed": true
    }
  ]
}
```
