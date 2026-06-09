# Coordinate Model

`state.json` schema `1.4` adds a compact `coordinate_model` section.

This section exists to expose what the runtime currently proves about the observer-facing coordinate spaces without applying any conversion.

## Observed Spaces

Current observer-facing spaces:

- `global_tile`
  Used by `placed_buildings`.
  This corresponds to the current Machine View style tile/grid export.

- `global_chunk`
  Used by `spatial_substrate`.
  This corresponds to the current Space View style chunk/grid export.

These spaces are intentionally exported separately.

## Runtime Constants

Current runtime metadata inspection found:

- `Game.Core.Coordinates.CoordinateConstants.TILES_PER_CHUNK`
- `Game.Core.Coordinates.CoordinateConstants.TilesPerIslandLayer`
- `Game.Core.Coordinates.CoordinateConstants.CHUNKS_PER_SUPER_CHUNK`
- `Game.Core.Coordinates.CoordinateConstants.TILES_PER_SUPER_CHUNK`

The current export only uses compact relationship facts that are directly supported by runtime constants.
This means the observer does not need to assume `20x20` from external documentation when the runtime constant is present; it can read the exported multiplier and its `source_signal`.

## Current Relationship Export

When available, the compact relationship exported today is:

- `global_chunk -> global_tile`
- kind: `scale`
- source: `Game.Core.Coordinates.CoordinateConstants.TILES_PER_CHUNK`

This is reported as a runtime fact only.

If the runtime constant cannot be resolved, the relationship remains present but unavailable, and the export does not claim a multiplier.

Relationship export remains separate from conversion examples:

- relationship:
  compact scale fact from runtime constants
- conversion example:
  bounded sample from callable runtime APIs
- applied conversion:
  still not performed on exported gameplay surfaces

## Conversion APIs

The coordinate assembly exposes several related conversion interfaces and methods, including:

- `IConvertibleToGlobalPosition`
- `IConvertibleToLocalPosition`
- `IConvertibleToGlobalPivot`
- `IConvertibleToLocalPivot`
- `IConvertibleToWorldPosition`
- `IConvertibleToWorldVector`
- `IslandTileCoordinate.ToGlobal(GlobalChunkCoordinate)`
- `LocalTileTransform.ToGlobal(GlobalChunkTransform)`

The current probe treats these as side-effect-free value-type APIs when their constructors and signatures are clear enough to call safely.

## Conversion Examples

`coordinate_model.conversion_examples` is bounded and compact.

Current example categories:

- `chunk_origin_to_global_tile`
  Uses `IslandTileCoordinate(0,0,0).ToGlobal(...)` to show exact chunk-origin semantics.

- `chunk_to_global_tile_bounds`
  Uses `GlobalChunkBounds.From(...).ToTileBounds()` to expose the tile-space bounds for a single chunk.

- `island_tile_to_global_tile`
  Uses a small local tile sample to show how island/local tile coordinates become global tile coordinates.

- `local_tile_transform_to_global_tile`
  Uses `LocalTileTransform.ToGlobal(GlobalChunkTransform)` and exports the resulting global tile position.

Preferred sample chunks are:

- origin chunk `(0, 0, 0)`
- one negative chunk observed from live substrate when available
- one positive chunk observed from live substrate when available

No full chunk enumeration is performed.

## Bounds Semantics

The runtime metadata currently exposes:

- `GlobalChunkBounds.ToTileBounds()`
- `GlobalTileBounds.ComputeTilesInVolumeInclusive(...)`

When the converted bounds width and height also match `TILES_PER_CHUNK = 20`, the export records `bounds_semantics = "inclusive_or_runtime_observed"`.
If that proof chain is incomplete, the export falls back to `bounds_semantics = "unknown"`.

## Public Types Inspected

The metadata pass also confirmed public coordinate-space and bounds types relevant to future hardening work, including:

- `ChunkSpace`
- `TileSpace`
- `ChunkDimensions`
- `TileDimensions`
- `SuperChunkCoordinate`
- `SuperChunkBounds`
- `GlobalChunkCoordinate`
- `GlobalTileCoordinate`

## Design Notes

- Islands are composed of chunks.
- Chunks are gameplay-significant Space View substrate units.
- Runtime metadata is treated as authoritative for implementation.
- Devlog wording about chunk size may differ from the runtime constant and is kept as context only.

## Safety Boundaries

- No chunk-to-tile conversion is applied
- No global chunk expansion is applied
- No empty-space inference
- No valid-placement inference
- No game-state mutation

The export is for future observer-side interpretation, not for present conversion or planning.
