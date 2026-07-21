![Shapez 2 Map Projector Banner](assets/readme-banner.png)

[![.NET](https://img.shields.io/badge/.NET-10-512BD4)](https://learn.microsoft.com/en-us/dotnet/) [![language](https://img.shields.io/badge/language-C%23-239120)](https://learn.microsoft.com/en-us/dotnet/csharp/tour-of-csharp/overview) [![OS](https://img.shields.io/badge/OS-Linux-0078D4)](https://kernel.org) [![CPU](https://img.shields.io/badge/CPU-x86__64-FF8C00)](#dependencies) [![GitHub last commit](https://img.shields.io/github/last-commit/piestyx/map_projector)](https://github.com/piestyx/map_projector/commits/main/) [![Free for Non-Commercial Use](https://img.shields.io/badge/free_for_non_commercial_use-brightgreen)](#license)

# Map Projector

**Game Website**: [Shapez 2](https://shapez2.com/)  
**Official Twitter/X**: [tobspr Games](https://x.com/tobspr)

`map_projector` is a private local Shapez 2 integration used by Orielle. It is built on ShapezShifter, loaded as a local mod, and exports bounded factual JSON snapshots plus append-only event records. A separate fail-closed command bridge validates and executes actions already selected and authorised by Orielle.

The observation path does not select targets, orientations, routes, or policies. Native request validation may reject an externally selected action, but it does not replace or optimise that selection.

## Status

- Live mod load is working in the current local setup.
- Heartbeat export is working.
- Gameplay gating is working.
- Tutorial objective and progress export are working.
- Highlighted Mini-Miner tutorial target geometry export is working on the current tutorial save.
- Placed-building summary export is working.
- Spatial substrate split export is working.
- Coordinate model export is working.
- Event JSONL export is working.
- A developer-only F12 placement call-path investigation is available and remains read-only.
- The same F12 press runs a native semantic Mini-Miner validation experiment without confirmation or action scheduling.
- Strict creator-control, revision-bound command ingestion and native execution are available for the currently supported bounded actions.
- Ordinary Square-resource extraction exports every observed Mini-Miner configuration; it does not select one.

Current schema versions:

- `state.json`: `1.6`
- `spatial_substrate.json`: `spatial_substrate.0.1`
- `events.jsonl`: `event.0.1`

## What This Mod Does

1. Detects mod load, game availability, and gameplay-session availability.
2. Exports the latest bounded live snapshot to `state.json`.
3. Exports the larger island and chunk substrate payload to `spatial_substrate.json`.
4. Appends meaningful outcome events to `events.jsonl`.
5. Exposes the tutorial and task learning surface:
   current step, instruction text, plain text, progress, and input hints where available.
6. Exposes toolbar and tool affordances:
   currently including Mini-Miner identity and inferred hotbar key where available.
7. Exposes highlighted tutorial target geometry:
   target tool identity, `global_tile` cells, and bounds.
8. Exposes placed buildings:
   bounded item list, count, position, and orientation.
9. Exposes spatial substrate:
   islands or chunk groups, definitions, chunk footprint, bounds, and orientation.
10. Exposes the coordinate model:
   observed spaces, runtime-backed `global_chunk -> global_tile` scale, `TILES_PER_CHUNK = 20`, and bounded conversion examples.
11. On one explicit F12 press per mod load, records focused placement call-path metadata without invoking placement methods.
12. Exercises the registered extractor line placer's native processor chain with start and end fixed to one highlighted tile, then discards the temporary placement state.
13. Exports an ordinary delivery objective, Square-resource chunks, native Mini-Miner configurations, and Vortex input facts when available.
14. Validates externally selected, authorised native commands against current creator control and state revision before execution.

## What This Mod Does Not Do

This mod supplies facts and a bounded native safety/execution boundary. It is not Orielle's decision-maker.

- No keyboard or mouse gameplay control. F12 only triggers non-mutating diagnostics.
- No placement is performed by the F12 call-path, semantic-validation or orientation probes.
- No save mutation.
- No source, target, orientation, or route selection.
- No planner, scorer, policy, or solver logic.
- No Orielle action candidates or proposals are created in this repository.
- Native placement requirements are reported as facts and checked again for a requested command.
- No empty-space inference.
- No chunk-to-tile expansion is applied.
- No OCR or pixel scraping.
- No Orielle or GSAMA integration inside the mod itself.
- No Sharp Detour hook layer beyond the underlying mod stack and dependencies already in use.
- No Steam Workshop publishing path.

## Export Location

Exports are written under:

`<persistent root>/orielle/shapez2/map_projector/`

Files:

- `state.json`
- `spatial_substrate.json`
- `events.jsonl`
- `placement_call_path.jsonl` (created only after the developer presses F12)
- `semantic_placement_validation.jsonl` (created by the same F12 investigation)
- `orientation_analysis.json` (atomically replaced by every F12 investigation)
- `orientation_analysis.latest_full.json` (last verified same-instance full orientation proof)
- `orientation_analysis.latest_full_reference.json` (digest-linked target/output projection)

On Linux, the current persistent root is usually:

`$HOME/.config/unity3d/tobspr Games/shapez 2`

Example:

`$HOME/.config/unity3d/tobspr Games/shapez 2/orielle/shapez2/map_projector/state.json`

Root resolution order:

1. `SPZ2_PERSISTENT` when present.
2. Unity `Application.persistentDataPath` as fallback.

## Build / Environment

Local Linux build assumptions:

- Shapez 2 assemblies are available locally.
- ShapezShifter is available locally.
- `dotnet` is installed and usable from the shell.

Required environment variables:

```bash
export SPZ2_PATH="$HOME/.local/share/Steam/steamapps/common/shapez 2/shapez 2_Data/Managed"
export SPZ2_PERSISTENT="$HOME/.config/unity3d/tobspr Games/shapez 2"
export SPZ2_SHIFTER="$HOME/.local/share/Steam/steamapps/workshop/content/2162800/3542611357/ShapezShifter.dll"
```

Build:

```bash
dotnet restore mapproj.sln
dotnet build mapproj.sln
```

The current project output path deploys directly to:

`$SPZ2_PERSISTENT/mods/mapproj`

## Runtime Verification

```bash
export SPZ2_PERSISTENT="$HOME/.config/unity3d/tobspr Games/shapez 2"
ROOT="$SPZ2_PERSISTENT/orielle/shapez2/map_projector"

jq '.schema_version, .save_loaded, .learning_surface.tutorial, .learning_surface.highlight_targets' "$ROOT/state.json"

jq '.schema_version, .available, .status, .coordinate_space, .islands.count' "$ROOT/spatial_substrate.json"

tail -n 5 "$ROOT/events.jsonl"

tail -n 1 "$ROOT/placement_call_path.jsonl" | jq .

tail -n 1 "$ROOT/semantic_placement_validation.jsonl" | jq .

jq . "$ROOT/orientation_analysis.json"

grep -iE "map_projector|mapproj|heartbeat|exception|error" "$SPZ2_PERSISTENT/Player.log"
```

The full F12 investigation must be run during the Mini-Miner placement tutorial step. It captures
pre/post tutorial, highlight and building-state references, and reports whether those bounded
surfaces remained gameplay-equivalent. It does not validate or execute placement.

The semantic validation record is separate. It starts and stops the registered extractor placer
synchronously, bypasses all human-input trackers, and invokes only the native placement processors
with an unconfirmed semantic coordinate. It never creates or schedules a player action.
Candidate identity is validated through the resolved extractor definition group; the observed
concrete processor output is `ExtractorDefaultInternalVariant`.

The orientation-analysis record runs after that validation through the same F12 operation. It
evaluates `NoRotate`, `RotateCW`, `Rotate180` and `RotateCCW` independently at the same first
highlighted coordinate. Each value starts a fresh native placer lifecycle and is applied before the
line input creates the pivots consumed by the processor. Candidate footprints and output direction
come from native connector data. Occupancy and island building-surface membership come from the
live map; general routing availability remains unknown. An eight-tile cardinal sample is exported
without a usable-space score. After tutorial transition, F12 writes a fresh geometry-only record
for the target from the latest verified full analysis, reading current footprint and output-tile
occupancy without starting the placement lifecycle. The analysis does not rank or select an
orientation.

Expected current gameplay indicators:

- `state.json.schema_version = "1.6"`
- `save_loaded = true` during gameplay
- the Mini-Miner tutorial step exports progress such as `0/4`, `1/4`, and so on
- highlight target geometry may show cells around `x -49..-46, y 5` in the current tutorial save
- `spatial_substrate.json` currently reports `17` islands or chunk groups in the observed tutorial save

Those coordinates and counts are observations from the current local tutorial save. They are not guaranteed for every save or tutorial state.

## Export Files

### state.json

Purpose:

Latest compact-ish live state snapshot.

Current major sections:

- `runtime`
- `reconnaissance`
- `learning_surface`
- `placed_buildings`
- `spatial_substrate` summary and external-file reference
- `coordinate_model`
- `observation_trace`
- `diagnostics`

`state.json` is intentionally bounded. It is not the only heavy map export surface.

### spatial_substrate.json

Purpose:

Larger bounded Space View substrate export in `global_chunk`.

Current content includes:

- islands or chunk groups
- definitions
- positions and orientations
- bounds
- footprint cells

Important space boundary:

- substrate uses `global_chunk`
- placed buildings use `global_tile`
- the mod does not merge or flatten those spaces into one derived placement layer

### events.jsonl

Purpose:

Compact append-only history of meaningful outcome events.

Rules:

- one JSON object per line
- no heartbeat spam
- intended for outcome trace and history
- currently records events such as partial success when tutorial progress and placed-building count change together

## Coordinate Model

Current exported model:

- `global_tile` is the Machine View or building-placement layer
- `global_chunk` is the Space View or island/substrate layer
- runtime relationship export currently confirms `CoordinateConstants.TILES_PER_CHUNK = 20`
- conversion examples are exported as bounded facts
- conversion is not applied to the rest of the export
- chunk-to-tile expansion is not performed
- island or chunk presence does not imply valid tile placement

Observed runtime-backed examples in the current export include:

- chunk origin `global_chunk (-4, 0, 0) -> global_tile (-80, 0, 0)`
- chunk bounds `x -80..-61, y 0..19`

## Highlight Geometry

The mod can export tutorial highlight target geometry when the live tutorial step exposes it through tutorial step or world-indicator entries.

Current Mini-Miner tutorial example from the active local save:

- target label: `Mini-Miner`
- target key: `ExtractorPlacementInitiator`
- coordinate space: `global_tile`
- cell count: `4`
- observed cells:
  `(-49, 5, 0)`, `(-48, 5, 0)`, `(-47, 5, 0)`, `(-46, 5, 0)`
- current source signal:
  `Game.Core.Tutorial.StepExecutors.TSE_CheckIfTilesHaveThisBuilding.Indicator.Entries`

Important boundary:

- this is target or highlight geometry
- it is not a validated placement command
- it is not action execution
- it is not inferred from pixels

In the current implementation, bounds may be computed from exported cells when the runtime path exposes cells but not a dedicated bounds object.

## Relationship to Orielle

`map_projector` is the observation side of a larger private local workflow.

Orielle consumes these exports externally through:

`modules/shapez_gameplay`

Orielle-side tooling includes:

- human summary views
- debug JSON views
- grid rendering
- compact `--prompt-json`
- local LLM review
- dry intention surface

The mod itself contains no Orielle intelligence.

Boundary:

- `map_projector` exports observations.
- Orielle interprets them.
- Any future validator or executor must be designed and implemented separately.

## Known Limitations

- Hotbar key export is still inferred, not runtime keybinding-confirmed.
- Native placement-requirement status is factual and may be incomplete; command execution revalidates native semantics.
- Empty space is not inferred.
- Chunk-to-tile expansion is not applied.
- Current highlight geometry is proven for the active tutorial path, not all tutorials.
- Current coordinate model is factual but not yet used for placement.
- No selected-tool or placement-preview validity export exists yet.
- The command surface is deliberately bounded and never selects strategy.
- No session or run identifier is written into `events.jsonl` yet.
- `state.json` has grown and may need another split later if the compact surface expands further.

## Development Notes

- Prefer small bounded exports.
- Keep heavyweight exports split away from `state.json`.
- New observation probes must stay non-mutating and exception-safe.
- Unknown values should remain `null` or explicitly unavailable.
- Warnings should be explicit and bounded.
- Do not infer from visuals.
- Keep execution fail-closed, revision-bound, creator-controlled, and separate from observation.
- Do not add strategic selection to this repository.

## Useful Commands

```bash
dotnet build mapproj.sln

jq '.schema_version, .learning_surface.highlight_targets' "$SPZ2_PERSISTENT/orielle/shapez2/map_projector/state.json"

jq '.islands.count, .islands.items[0]' "$SPZ2_PERSISTENT/orielle/shapez2/map_projector/spatial_substrate.json"

tail -n 5 "$SPZ2_PERSISTENT/orielle/shapez2/map_projector/events.jsonl"
```

## Future development

| Stage | Work                              | Repo          | Purpose                                              |
| :---: | --------------------------------- | ------------- | ---------------------------------------------------- |
|   1   | Placement validation requirements | mod | Define what makes candidate acceptable               |
|   2   | Action-surface observation        | mod           | Observe selected tool / placement preview / validity |
|   3   | Execution research                | mod/interface | Decide UI automation vs command bridge               |
|   4   | Live-gated proving                | both          | Controlled tutorial step completion                  |
