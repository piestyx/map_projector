# Highlight Geometry

## Purpose

`learning_surface.highlight_targets` is a read-only export surface for tutorial-highlighted placement targets.

It exists to answer one narrow question:

- does the live tutorial runtime expose bounded placement geometry for the currently highlighted target?

It does not provide:

- valid-placement inference
- empty-space inference
- placement execution
- deletion
- save mutation
- screen scraping
- OCR
- pixel-based reconstruction

## Runtime Surfaces Inspected

The current probe starts from the same tutorial/runtime objects already used for the learning surface:

- `Game.Tutorial.TutorialManager.CurrentMainStep`
- `Game.Tutorial.TutorialManager.HighlightedPlacers`
- `TutorialStep.TutorialStepExecutors`

Metadata inspection also confirmed nearby tutorial/highlight types:

- `TutorialStep.HighlightedPlacers`
- `TutorialStep.HighlightedTokens`
- `TSE_PendingBuildingsDrawer.Entries`
- `TSE_PendingBuildingsDrawer.Entry.Definition`
- `TSE_PendingBuildingsDrawer.Entry.Transform`
- `TutorialPendingBuildingsWorldIndicator.Entries`
- `TutorialPendingBuildingsWorldIndicator.Entry.Definition`
- `TutorialPendingBuildingsWorldIndicator.Entry.Transform`
- `ITutorialHighlightProvider`
- `Game.Core.Tutorial.ITutorialWorldIndicator`

## What Gets Exported

For each `learning_surface.highlight_targets.items[]` entry, the bridge now exports:

- `placement_geometry_available`
- `placement_geometry_status`
- `coordinate_space`
- `cell_count`
- `bounds`
- `cells`
- `placement_geometry_source_signal`
- `warnings`

### Coordinate-space handling

- Coordinate space is exported exactly as exposed by the runtime member path.
- The probe currently recognizes `global_tile`, `island_tile`, `local_tile`, `global_chunk`, `island_chunk`, and `local_chunk`.
- No manual conversion is performed.
- If one exact shared coordinate space cannot be named, `coordinate_space` remains `null` and `highlight_geometry_coordinate_space_unknown` is emitted.

### Bounds handling

- If exact bounds are exposed by runtime objects, they should be exported directly.
- If cells are exposed but bounds are not, bounds are computed from the exported cells only.
- Computed bounds are marked with:

```json
"bounds_source": "computed_from_exported_cells"
```

## Current Safe Geometry Path

The current probe can safely read geometry from active tutorial step executors when they expose pending-building entries:

- `Game.Core.Tutorial.StepExecutors.TSE_PendingBuildingsDrawer.Entries`
- `Game.Core.Tutorial.StepExecutors.<Executor>.Indicator.Entries`

Each entry is treated as read-only geometry input by reading:

- `Definition`
- `Transform.Position`

The exported `placement_geometry_source_signal` names the exact runtime member path when one stable path is available.

## Known Limitation

`TutorialManager.HighlightedPlacers` only exposes highlighted placer identities such as `ExtractorPlacementInitiator`.

That means the runtime API stops at target identity unless the active `TutorialStep` also exposes a matching executor or world-indicator entry collection with concrete transforms.

If those entry collections are absent, empty, or cannot be matched back to the highlighted target key, the bridge reports the target but leaves geometry unavailable with warnings such as:

- `highlight_geometry_provider_not_found`
- `highlight_geometry_cells_not_found`
- `highlight_geometry_bounds_not_found`

## Deliberate Non-Goals

This export does not:

- infer valid placement tiles
- expand chunk geometry into tiles
- derive coordinates from placed-building deltas
- inspect rendered highlight meshes
- use screen/OCR/pixel analysis
- drive any action or input path
