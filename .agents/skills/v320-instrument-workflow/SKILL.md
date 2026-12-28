---
name: v320-instrument-workflow
description: Orchestrates the clean-room, contract-driven A320neo cockpit instrument pipeline for Unity / VRChat (UdonSharp) using 4 isolated sub-agents (ref-sampler, texgen-builder, unity-implementer, visual-qa-auditor). Use whenever building, porting, updating, or auditing any cockpit display unit (ISIS, PFD, ND, ECAM EWD/SD, Clock, DCDU).
---

# V320neo-Next Instrument Pipeline Skill

A repeatable, clean-room workflow for shipping VRChat-ready cockpit instruments built on **UGUI (C2 Dual-Canvas) + Reusable HLSL Shaders + On-Demand `Camera -> RenderTexture`**.

## Pipeline Architecture

Each stage runs in a **fresh, isolated sub-agent** that communicates strictly through disk contracts—catching visual mismatches in fast Python **before** touching Unity and blocking guesswork on avionics logic via a mandatory FCOM + bus publisher contract.

```text
[Stage 1: ref-sampler]
   ──> .local/ref/<du>/*.png (3-tier: Normal + Max/Extreme + Coupled) + specs/<du>.spec.json
      │
      ▼
[Stage 2: texgen-builder]
   ──> Textures/*.png + <Du>TextureMetrics.cs + .local/contracts/<du>/*_{import_manifest,layout}.json
       + .local/qa/<du>/{qa_compare_*,qa_roi_*,qa_offline_report.json}
      │
      ▼
[Stage 2.5: visual-qa-auditor] (READ-ONLY — Texgen vs Ref; ANY mismatch = BLOCKER)
   ──> [Optional Human Checkpoint] (confirm textures/layout before entering Unity)
      │
      ▼
[Pre-Stage 3: behavior_contract.md] (.local/contracts/<du>/behavior_contract.md)
   ──> FCOM page citations + grep audit of every AvionicsBus / legacy publisher (units, scale, signs)
      │
      ▼
[Stage 3: unity-implementer]
   ──> Shaders + Prefab (driven by <du>_layout.json) + <Du>DataAdapter.cs + <Du>Controller.cs
       + .local/qa/unity_<du>/*.png + `uv run texgen compare` + Multi-Frame Temporal Assertions
      │
      ▼
[Stage 4: visual-qa-auditor] (READ-ONLY — Unity RT vs Stage 2 + Ref; ANY mismatch = BLOCKER)
```

## Privacy, Clean-Room & Unity Hygiene Rules

1. External/local reference screenshots are **strictly local QA inputs** stored under gitignored `tools/instrument-texgen/.local/ref/<du>/` (or session scratch). **Never commit reference PNGs or mention private/external screenshot tool names or paths inside committed repository files.**
2. Sub-agents may inspect **only rendered PNG reference images** and official aircraft documentation (e.g., `a320-fcom` skill). **Never read source code of external reference tools.**
3. All visual specs, textures, shaders, and runtime code must be authored clean-room from measurements and documentation.
4. **Never leave temporary scripts or intermediate build files inside Unity (`src/Packages/...`)**: no prefab-builder scripts, RT QA capture scripts, manifest postprocessors, `*_import_manifest.json`, or `*_layout.json` may remain in the Unity package.
5. **Never add ad-hoc `[MenuItem(...)]` menus** to the Unity Editor menu bar (e.g., do not create top-level menus like `V320neo/...`). Run one-off texture import, prefab assembly, and RT QA capture through Unity MCP `script_eval` (evaluating inline C# or temporary files under session scratch / `.local/`).

## Sub-Agent Lifecycle & Token Hygiene

- **Isolate stages**: start a fresh sub-agent per stage; pass only disk paths, never long narrative transcripts.
- **Prevent snowballing context**: if a worker reaches **2 fix rounds**, stop reusing it and spawn a **fresh short-lived worker** briefed only with `git diff` + the exact remaining checklist.
- **Skip delegation overhead for tiny edits**: changes touching `≤ 2 files` and `< 30 lines` (single-line shader guard, typo, threshold tweak) should be applied directly in the main session.
- **Prefer 2× ROI contact sheets** (`texgen compare` → `roi_<name>.png`) over reading dozens of full-size PNGs to lower visual token cost while catching `1 px` alignment, font, stroke, and Z-order errors.

## Orchestrator Runbook (Fresh Session)

1. Read [references/subagent-prompts.md](references/subagent-prompts.md), [references/contracts-schema.md](references/contracts-schema.md), and [references/unity-constraints.md](references/unity-constraints.md).
2. Confirm the git branch follows `AGENT.md` (`One patch one branch`, `One step one commit`).
3. For the target display unit `<du>` (e.g., `isis`, `pfd`, `nd`, `ewd`, `sd`):
   - **Stage 1 — `ref-sampler`** (`EnableWriteTools: true`): Skip if reference PNGs and `specs/<du>.spec.json` already cover all 3 tiers. Otherwise gather the **3-tier sampling matrix** (Normal + True Max/Extreme + Coupled Dynamic states) into `.local/ref/<du>/` and measure logical `512×512` geometry into a draft spec.
   - **Stage 2 — `texgen-builder`** (`EnableWriteTools: true`): Finalize `tools/instrument-texgen/specs/<du>.spec.json` with **exact state-value parity** against every reference PNG (never use placeholder data in comparisons), populate `qaRois` and `qaColorProbes`, emit styling metadata + `palette` into `<du>_layout.json`, and run `uv run texgen build`.
   - **Stage 2.5 — `visual-qa-auditor` (Texgen Gate)** (`EnableWriteTools: false`): Run immediately after Stage 2 (before Unity). Audit `qa_compare_*.png`, `qa_roi_*.png`, and `qa_offline_report.json`. **Any mismatch vs reference (position, size, font, alignment, stroke/shadow, color, Z-order) is a `BLOCKER`.** Iterate in Python until `GO`, then pause for **human texture sign-off** when requested for complex DUs.
   - **Pre-Stage 3 — Behavior & Bus Contract**: Before writing `<Du>DataAdapter.cs` or `<Du>Controller.cs`, author `.local/contracts/<du>/behavior_contract.md` (see [contracts-schema.md](references/contracts-schema.md)):
     - Cite `fcom.cmd` pages for every display, hiding, flashing, color, timer, and formatting rule (flagging potential CEO vs NEO differences).
     - `grep` the **publisher / writer source** of every `AvionicsBus*DataId` and legacy dependency used; record exact units, multipliers, signs, and edge-case semantics (e.g., ground vs airborne, armed vs active). **Never infer semantics from enum names.**
   - **Stage 3 — `unity-implementer`** (`EnableWriteTools: true`): Wire shaders (guarding DU-specific code on shared shaders), configure texture import settings from `.local/contracts/<du>/<du>_import_manifest.json` (dynamically setting `maxTextureSize` for any texture `> 2048 px`), build the C2 dual-Canvas prefab directly from `.local/contracts/<du>/<du>_layout.json` as single source of truth, implement `<Du>DataAdapter` and `<Du>Controller : AbstractDisplayUnit`, run the **2-tier + coupled Unity RT QA capture + multi-frame temporal assertions** via `script_eval`, and execute `uv run texgen compare` (`Unity RT vs Stage 2`) with `--mae-threshold 5.0 --fail-on-threshold`.
   - **Stage 4 — `visual-qa-auditor` (Unity Gate)** (`EnableWriteTools: false` — strictly read-only): Verify clean-room hygiene, UdonSharp/C2 constraints, `behavior_contract.md` coverage, temporal assertion results, `qa_report.json` MAE/color probes, and side-by-side fidelity (`compare_*.png` + `roi_*.png`) across **every** capture. **Any deviation from approved Stage 2 / reference is a `BLOCKER`.**
4. Commit each stage cleanly (`One step one commit`).

## Mandatory 3-Tier Visual QA Capture Matrix & Temporal Assertions

Every instrument implementation MUST capture, compare via `uv run texgen compare`, and audit all three tiers plus temporal assertions before earning a `GO` verdict:

1. **Normal Suite**: `cruise`, `ils_approach` (or primary active mode), `ground_gate`, `takeoff`, and **`selftest_init`** (exact hidden elements, box fill vs text colors, countdown formatting, preserved baro/status readouts).
2. **True Max / Extreme & Failure Envelope Suite**:
   - **Maximum permitted attitudes** (not merely "large"): e.g., pitch `±80°` (all red chevrons/triangles) and bank `±67°` / `±85°` (unclipped ladder outside roll-index zone)
   - Full-travel pilot/control inputs hitting exact bracket corner vertices (e.g., sidestick `(±1, ±1)`)
   - Negative altitude / boundary values (e.g., `-460 ft` showing white `NEG` badge + symmetric below-zero labels)
   - Max altitude & overspeed (e.g., `49,980 ft`, `540 kt` with full tape headroom)
   - Full-scale guidance deflection peg (e.g., LS `±4° LOC`, `±2° G/S` switching to half-diamonds)
   - Individual sensor failure flags (`ATT` / `SPD` / `ALT` / `M` / `LOC` / `G/S` receiver fail vs no-signal), attitude reset (`ATT 10s`), and `cold_dark` (`!isPowered`)
3. **High-Risk Coupled Dynamic States & Multi-Frame Temporal Assertions**:
   - Coupled visuals: e.g., **pitch-up + low RA** (ground cap anchored to horizon), **banked + pitched** (ladder clipping check), **target on-scale near center readout window** (tick visibility + Z-order), **multi-line nav/ILS+DME** (margin/no clipping), **common FMA mode** (hidden divider), **active/armed transitions** (`V/S`, `FPA +0.0°`, `MAN TOGA`, active AutoBrake, `V1` + `VR`).
   - **Multi-frame C# assertions** inside `.local/` QA script (no manual Play Mode guessing): e.g., ticking `11 s` confirms mode-change FMA boxes auto-expire; changing `V/S`/`FPA` numeric target does NOT re-trigger the 10 s box; sweeping altitude across a 500 ft multiple confirms label never pops before entering `Alt_BoxBg`; armed-only A/THR hides active thrust mode; `belowMda` vs `DH` triggers amber strictly per FCOM.

## Standard Asset Layout

Co-locate each display unit's scripts, generated contracts, prefab, materials, and textures under:
- `Aircraft/Scripts/Systems/Instruments/Common/` (`Fonts/`, `Shaders/`)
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
- *"Run `visual-qa-auditor` Stage 2.5 on `nd`."*
- *"Run `visual-qa-auditor` Stage 4 on `isis`."*
