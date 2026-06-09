# `spatial_substrate.json` Schema `spatial_substrate.0.1`

`spatial_substrate.json` is written to:

`<persistent root>/orielle/shapez2/map_projector/spatial_substrate.json`

It contains the full bounded spatial substrate payload that is no longer inlined into `state.json`.

## Relationship To `state.json`

`state.json` remains the compact latest heartbeat snapshot.

`state.json.spatial_substrate` now contains:
- status/availability summary
- island count summary
- `items_inlined=false`
- a compact `external_file` reference

`spatial_substrate.json` contains:
- the same bounded island payload previously inlined into `state.json`
- island bounds
- footprint cells
- per-island warnings
- substrate diagnostics

The split exists to keep `state.json` small for cheap/latest-state consumers while preserving the bounded spatial payload for consumers that explicitly want it.

## Top-Level Fields

Key fields:
- `schema_version`
- `source`
- `export_tick`
- `exported_at_utc`
- `gated_by_gameplay_session`
- `available`
- `status`
- `coordinate_space`
- `islands`
- `limitations`
- `diagnostics`

## Islands

`islands.items[]` is the full bounded island payload.

Current item shape:
- `index`
- `type_name`
- `definition_id`
- `transform_available`
- `position`
- `orientation`
- `bounds`
- `footprint`
- `source_signal`
- `warnings`

Bounds and footprint remain best-effort, read-only reconnaissance surfaces.

## Coordinate Spaces

Current known split:
- placed buildings use `global_tile`
- spatial substrate currently uses `global_chunk`

No chunk-to-tile conversion is performed.
No coordinate normalization is performed across these sections.

## Safety Boundaries

- No valid-placement inference
- No empty-space inference
- No command or control surface
- No save mutation
- No full unbounded entity dump

## Main Menu / Non-Gameplay Behavior

When gameplay is not proven, the file still exists and remains valid JSON.

Expected compact non-gameplay shape:
- `available=false`
- `status="skipped_not_in_gameplay"`
- `islands.items=[]`

## Diagnostics

`diagnostics.warnings` and `diagnostics.errors` mirror bounded export/probe issues relevant to the substrate payload.
