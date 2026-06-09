# Coordinate Model

`state.json` schema `1.3` adds a compact `coordinate_model` section.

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

These are currently reported as reconnaissance signals only.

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

## Safety Boundaries

- No chunk-to-tile conversion is applied
- No empty-space inference
- No valid-placement inference
- No game-state mutation

The export is for future observer-side interpretation, not for present conversion or planning.
