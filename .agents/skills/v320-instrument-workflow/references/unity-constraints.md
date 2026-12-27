# Unity / VRChat (UdonSharp) Instrument Constraints

Derived from VRChat client benchmarks (`OnDemand Camera` + `C2 Dual-Canvas` + `S1 RawImage Shaders` + `Vector4` packing).

## 1. Canvas & Hierarchy (C2 Norm)
- Logical DU size: `512×512` pixels inside `FlightInsturmentCanvas` (`ConstantPixelSize`, `ScaleFactor = 1`, `Layer 12`).
- Split every DU into **two sibling Canvases**:
  - `StaticCanvas`: background plate, fixed arcs, fixed symbols, readout borders. **Zero runtime edits / rebuilds.**
  - `DynamicCanvas`: Layer-A Shader `RawImage`s, Layer-B dirty-checked `Transform` elements, Layer-C event/quantized `TextMeshProUGUI`.
- **Mandatory**:
  - `graphic.raycastTarget = false` on every `Image`, `RawImage`, and `TextMeshProUGUI`.
  - **NO** `LayoutGroup` (`HorizontalLayoutGroup`, `VerticalLayoutGroup`, `GridLayoutGroup`).
  - **NO** `ContentSizeFitter`.
  - **NO** Stencil `Mask` / `RectMask2D` — perform all clipping inside shaders via SDF / UV bounds.

## 2. Shaders & Materials
- UGUI-compatible render state:
  ```hlsl
  Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "CanUseSpriteAtlas"="False" }
  Cull Off
  Lighting Off
  ZWrite Off
  Blend SrcAlpha OneMinusSrcAlpha
  ```
- Pre-create **distinct `.mat` assets per DU instance** (e.g., CAPT / FO each own their materials). Never call `new Material(...)` in UdonSharp.
- Never use `MaterialPropertyBlock` on UGUI `RawImage`. Call `material.SetVector(id, vec)` directly.
- Always cache property IDs via `VRC.SDKBase.VRCShader.PropertyToID("_...")` in `EnsureInit()` — `UnityEngine.Shader.PropertyToID` is not exposed to Udon.
- Pack parameters into `Vector4` (`SetVector` is ~29%–41% faster than 4× `SetFloat` in Udon).
- For brightness dimming (`+`/`-` buttons), modulate the 3D cockpit screen material color (e.g., `ISIS_Screen.mat`), **NOT** per-Graphic UGUI colors (which triggers full Canvas rebuilds).

## 3. UdonSharp Runtime Rules
- Inherit `AbstractDisplayUnit` (which inherits `AbstractAvionicsBusClient`). Do **NOT** add standalone `Update`/`LateUpdate` loops — `DisplayRenderScheduler` drives `_TickDisplay(float elapsed)` at `targetFps` and toggles `instrumentCamera.enabled` for a single frame when dirty.
- Return `true` from `_TickDisplay` **only** when a RT-visible visual changed.
- Implement `_ForceRefresh()` to clear all dirty sentinels so the next tick redraws everything.
- **Zero GC in `_TickDisplay`**:
  - No `string.Format`, `$"..."`, `+` string concatenation, or `.ToString()` on ticks.
  - Pre-allocate lookup `string[]` tables once on the **instance** during `EnsureInit()` using private `#region` builder methods inside each DU controller.
  - Guard all `GameObject.SetActive(...)` calls with a cached `bool` check (`SetActiveIfChanged`).
  - Guard all `SetVector` calls with squared-epsilon check (`VEC_DIRTY_EPS_SQ`), and `Transform` writes with `DIRTY_EPS`.
- **No mutable `static` fields or `static readonly Vector4`** in UdonSharp runtime files (UdonSharp 1.x restriction). Generated `*TextureMetrics.cs` uses only `public const float` / `public const int`.
- Use **only** pre-baked static `B612` / `B612 Mono` fonts from `Aircraft/Scripts/Systems/LegacyInstrument/Font/`.

## 4. Assembly Separation & Clean Unity Package
- Runtime scripts, prefabs, materials, and textures: `Aircraft/Scripts/Systems/Instruments/<Du>/` (prefab named `<DU>.prefab`, no `_Next` suffix; shared helpers/fonts/shaders under `Aircraft/Scripts/Systems/Instruments/Common/`). Runtime assembly: `VAU.V320NeoNext.Runtime.asmdef`.
- Permanent Editor scripts (only when truly needed by human devs): `EditorScripts/...` (`VAU.V320NeoNext.Editor.asmdef`). **Never put Editor scripts under `Aircraft/Scripts/`.**
- **No temporary tooling or ad-hoc menus in Unity**: never commit prefab-builder scripts, RT QA capture scripts, manifest postprocessors, intermediate `*_import_manifest.json` / `*_layout.json` files, or ad-hoc `[MenuItem(...)]` entries inside `src/Packages/...`. Run one-off import, prefab assembly, and QA capture via Unity MCP `script_eval` (inline or from session scratch / `.local/`).
- Automated UdonSharp authoring in Editor: use `go.AddUdonSharpComponent<T>()` followed by `UdonSharpEditorUtility.CopyProxyToUdon(proxy)`.

## 5. Textures
- Uncompressed `RGBA32`, `sRGB = true`, `mipmapEnabled = false`, `filterMode = Bilinear`, `npotScale = None`.
- Multi-strip `Repeat V` textures must have `≥ 8 px` transparent gutters and shader half-texel U clamping.
- All transparent PNGs must be premultiplied-alpha downsampled and RGB alpha-bleed dilated before import.
