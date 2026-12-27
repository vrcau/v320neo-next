---
name: v320-instrument-workflow
description: Orchestrates the clean-room, contract-driven A320neo cockpit instrument pipeline for Unity / VRChat (UdonSharp) using 4 isolated sub-agents (ref-sampler, texgen-builder, unity-implementer, visual-qa-auditor). Use whenever building, porting, updating, or auditing any cockpit display unit (ISIS, PFD, ND, ECAM EWD/SD, Clock, DCDU).
---

# V320neo-Next Instrument Pipeline Skill

A repeatable, clean-room 4-stage workflow for shipping VRChat-ready cockpit instruments built on **UGUI (C2 Dual-Canvas) + Reusable HLSL Shaders + On-Demand `Camera -> RenderTexture`**.

## Pipeline Architecture

Each stage runs in a **fresh, isolated sub-agent** that communicates strictly through disk contracts—preventing context pollution and keeping reference tooling completely decoupled from Unity code.

```text
[ref-sampler] ──> .local/ref/<du>/*.png + specs/<du>.spec.json
      │
      ▼
[texgen-builder] ──> Textures/*.png + <Du>TextureMetrics.cs + .local/contracts/<du>/*_{import_manifest,layout}.json + .local/qa/<du>/*.png
      │
      ▼
[unity-implementer] ──> Shaders + Prefab + <Du>DataAdapter.cs + <Du>Controller.cs + .local/qa/unity_<du>/*.png
      │
      ▼
[visual-qa-auditor] (READ-ONLY) ──> Audit report (clean-room, UdonSharp/C2, no temp files/menus, visual QA)
```

## Privacy, Clean-Room & Unity Hygiene Rules

1. External/local reference screenshots are **strictly local QA inputs** stored under gitignored `tools/instrument-texgen/.local/ref/<du>/` (or session scratch). **Never commit reference PNGs or mention private/external screenshot tool names or paths inside committed repository files.**
2. Sub-agents may inspect **only rendered PNG reference images** and official aircraft documentation (e.g., `a320-fcom` skill). **Never read source code of external reference tools.**
3. All visual specs, textures, shaders, and runtime code must be authored clean-room from measurements and documentation.
4. **Never leave temporary scripts or intermediate build files inside Unity (`src/Packages/...`)**: no prefab-builder scripts, RT QA capture scripts, manifest postprocessors, `*_import_manifest.json`, or `*_layout.json` may remain in the Unity package.
5. **Never add ad-hoc `[MenuItem(...)]` menus** to the Unity Editor menu bar (e.g., do not create top-level menus like `V320neo/...`). Run one-off texture import, prefab assembly, and RT QA capture through Unity MCP `script_eval` (evaluating inline C# or temporary files under session scratch / `.local/`).

## Orchestrator Runbook (Fresh Session)

1. Read [references/subagent-prompts.md](references/subagent-prompts.md), [references/contracts-schema.md](references/contracts-schema.md), and [references/unity-constraints.md](references/unity-constraints.md).
2. Confirm the git branch follows `AGENT.md` (`One patch one branch`, `One step one commit`).
3. For the target display unit `<du>` (e.g., `isis`, `pfd`, `nd`, `ewd`, `sd`):
   - **Stage 1 — `ref-sampler`** (`EnableWriteTools: true`): Skip if reference PNGs and `specs/<du>.spec.json` already exist. Otherwise define and invoke `ref-sampler` to gather scenario PNGs into `.local/ref/<du>/` and measure logical `512×512` geometry into a draft spec.
   - **Stage 2 — `texgen-builder`** (`EnableWriteTools: true`): Define and invoke `texgen-builder` to finalize `tools/instrument-texgen/specs/<du>.spec.json`, run `uv run texgen build`, visually inspect side-by-side offline QA images in `.local/qa/<du>/`, and iterate until spacing, proportions, and typography match.
   - **Stage 3 — `unity-implementer`** (`EnableWriteTools: true`): Define and invoke `unity-implementer` to wire shaders, configure texture import settings from `.local/contracts/<du>/<du>_import_manifest.json` (dynamically setting `maxTextureSize` to cover any texture `> 2048 px`), build the C2 dual-Canvas prefab from `.local/contracts/<du>/<du>_layout.json`, implement `<Du>DataAdapter` and `<Du>Controller : AbstractDisplayUnit`, and capture the mandatory **2-tier Unity RT QA suite** — executing import/build/QA strictly via Unity MCP `script_eval` without leaving temporary scripts, ad-hoc `[MenuItem]` menus, or intermediate JSON files in the Unity package.
   - **Stage 4 — `visual-qa-auditor`** (`EnableWriteTools: false` — strictly read-only): Define and invoke `visual-qa-auditor` to verify clean-room hygiene, UdonSharp/C2 constraints, and side-by-side visual fidelity across **every** Unity RT capture (normal + `selftest_init` + extreme/failure envelope) against reference screenshots.
4. Commit each stage cleanly (`One step one commit`).

## Mandatory 2-Tier Visual QA Capture Matrix

Every instrument implementation MUST capture and visually audit both tiers before earning a `GO` verdict:

1. **Normal Suite**: `cruise`, `ils_approach` (or primary active mode), `ground_gate`, `takeoff`, and **`selftest_init`** (must match exact reference layout: which elements hide, box fill vs text colors, countdown formatting, preserved baro/status readouts).
2. **Extreme & Failure Envelope Suite**:
   - Excessive pitch (e.g., `±42°` showing red hollow chevrons/arrows)
   - Extreme bank (e.g., `±85°` verifying full-width pitch ladder isn't clipped outside roll-index zone)
   - Negative altitude / boundary values (e.g., `-460 ft` showing white `NEG` badge + symmetric below-zero labels)
   - Max altitude & overspeed (e.g., `49,980 ft`, `540 kt` with full tape headroom)
   - Full-scale guidance deflection peg (e.g., LS `±4° LOC`, `±2° G/S` switching to half-diamonds)
   - Individual sensor failure flags (`ATT` / `SPD` / `ALT` / `M` / `LOC` / `G/S`), attitude reset (`ATT 10s`), and `cold_dark` (`!isPowered`)

## Standard Asset Layout

Co-locate each display unit's scripts, generated contracts, prefab, materials, and textures under:
- `Aircraft/Scripts/Systems/Instruments/Common/` (`DisplayFormatCache.cs`, `Fonts/`, `Shaders/`)
- `Aircraft/Scripts/Systems/Instruments/<Du>/` (`<DU>.prefab` — no `_Next` suffix, `<Du>DataAdapter.cs`, `<Du>Controller.cs`, `Generated/`, `Materials/`, `Textures/`)

## RT Atlas Slot Allocation (`2048×2048`, `4×4` Grid, `512×512` per Tile)

Under `ConstantPixelSize` `FlightInsturmentCanvas` (rows ordered top-to-bottom):

| Row (Unity V Offset) | Col 0 (`U=0.00`) | Col 1 (`U=0.25`) | Col 2 (`U=0.50`) | Col 3 (`U=0.75`) |
| :--- | :--- | :--- | :--- | :--- |
| Row 1 (`V=0.75`) | `CAPT_PFD` | `CAPT_ND` | `FO_PFD` | *(reserved)* |
| Row 2 (`V=0.50`) | `FO_ND` | `ECAM_EWD` | `ECAM_SD` | *(reserved)* |
| Row 3 (`V=0.25`) | `DRAIMS` | `LeftDial` | `RightDial` | *(reserved)* |
| Row 4 (`V=0.00`) | **`ISIS`** | *(reserved)* | *(reserved)* | *(reserved)* |

All tile materials use `_MainTex` scale `(0.25, 0.25)`.

## Resuming From Any Stage

Because all handoffs live on disk, a new session can start at any stage:
- *"Resume `v320-instrument-workflow` for `pfd` starting at Stage 2 (`texgen-builder`)."*
- *"Run `visual-qa-auditor` from `v320-instrument-workflow` on `isis`."*
