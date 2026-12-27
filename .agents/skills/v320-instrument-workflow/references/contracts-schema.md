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
  "qaScenarios": [
    { "name": "cruise", "refFile": "001_isis.png", "state": { "pitchDeg": 0, "rollDeg": 0, "iasKt": 266, "altFt": 36000, "mach": 0.78, "baro": "STD" } }
  ]
}
```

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

Emitted to gitignored `tools/instrument-texgen/.local/contracts/<du>/` (never inside the Unity package). Consumed during Stage 3 via Unity MCP `script_eval` to build DU prefabs. Contains both:
- `topLeft`: `{ x, y, w, h }` in logical canvas pixels (`512×512`, `y` down — matches measured screenshots).
- `unityCenter`: `{ anchoredX, anchoredY, width, height }` relative to a centered `512×512` `RectTransform` (`anchoredX = x + w/2 - W/2`, `anchoredY = H/2 - (y + h/2)`).

This eliminates manual sign errors when wiring `RectTransform`s inside Unity Editor scripts.
