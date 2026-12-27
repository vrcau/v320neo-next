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
[texgen-builder] ──> Textures/*.png + <du>_import_manifest.json + <du>_layout.json + <Du>TextureMetrics.cs + .local/qa/<du>/*.png
      │
      ▼
[unity-implementer] ──> Shaders + Prefab + <Du>DataAdapter.cs + <Du>Controller.cs + .local/qa/unity_<du>/*.png
      │
      ▼
[visual-qa-auditor] (READ-ONLY) ──> Audit report (clean-room, UdonSharp/C2, visual QA)
```

## Privacy & Clean-Room Rules

1. External/local reference screenshots are **strictly local QA inputs** stored under gitignored `tools/instrument-texgen/.local/ref/<du>/` (or session scratch). **Never commit reference PNGs or mention private/external screenshot tool names or paths inside committed repository files.**
2. Sub-agents may inspect **only rendered PNG reference images** and official aircraft documentation (e.g., `a320-fcom` skill). **Never read source code of external reference tools.**
3. All visual specs, textures, shaders, and runtime code must be authored clean-room from measurements and documentation.

## Orchestrator Runbook (Fresh Session)

1. Read [references/subagent-prompts.md](references/subagent-prompts.md), [references/contracts-schema.md](references/contracts-schema.md), and [references/unity-constraints.md](references/unity-constraints.md).
2. Confirm the git branch follows `AGENT.md` (`One patch one branch`, `One step one commit`).
3. For the target display unit `<du>` (e.g., `isis`, `pfd`, `nd`, `ewd`, `sd`):
   - **Stage 1 — `ref-sampler`** (`EnableWriteTools: true`): Skip if reference PNGs and `specs/<du>.spec.json` already exist. Otherwise define and invoke `ref-sampler` to gather scenario PNGs into `.local/ref/<du>/` and measure logical `512×512` geometry into a draft spec.
   - **Stage 2 — `texgen-builder`** (`EnableWriteTools: true`): Define and invoke `texgen-builder` to finalize `tools/instrument-texgen/specs/<du>.spec.json`, run `uv run texgen build`, visually inspect side-by-side offline QA images in `.local/qa/<du>/`, and iterate until spacing, proportions, and typography match.
   - **Stage 3 — `unity-implementer`** (`EnableWriteTools: true`): Define and invoke `unity-implementer` to wire shaders, manifest auto-import, C2 dual-Canvas prefab, `<Du>DataAdapter`, and `<Du>Controller : AbstractDisplayUnit` (plus RT capture QA if Unity Editor pipeline is reachable).
   - **Stage 4 — `visual-qa-auditor`** (`EnableWriteTools: false` — strictly read-only): Define and invoke `visual-qa-auditor` to verify clean-room hygiene, UdonSharp/C2 constraints, and visual fidelity against reference images.
4. Commit each stage cleanly (`One step one commit`).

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
