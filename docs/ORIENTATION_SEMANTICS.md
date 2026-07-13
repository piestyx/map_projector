# Native Mini-Miner Orientation Semantics

## Purpose And Boundary

The F12 developer investigation has two explicit non-mutating modes. A
`full_orientation_probe` evaluates every horizontal `GridRotation` supported by the registered
Mini-Miner placer at one current highlighted coordinate. A `geometry_only_observation` reads the
current map at the same target after placement affordances disappear. Neither mode confirms
placement, invokes runner execution, schedules a player action or mutates the map.

The canonical result replaces:

`<persistent root>/orielle/shapez2/map_projector/orientation_analysis.json`

The record schema is `shapez2.orientation_analysis.v3`. Every F12 press writes a fresh capture ID,
timestamp, mode and current revision. A successful full record is also preserved at
`orientation_analysis.latest_full.json`. A narrow
`orientation_analysis.latest_full_reference.json` contains the proven target/output projection and
the SHA-256 of the exact full bytes. Geometry-only mode verifies that digest before using the
projection. A rejected capture replaces the current artefact instead of leaving stale evidence.

The first schema-v3 manual sequence exposed a byte-level defect rather than a model mismatch. The
general atomic writer used `Encoding.UTF8`, which emitted `EF BB BF`; `DataContractJsonSerializer`
then failed at the first byte with `Encountered unexpected character 'ï'`. Orientation artefacts
are now written as BOM-free UTF-8. Reference deserialisation tolerates a legacy BOM, while the
digest continues to cover the complete full-artefact bytes.

## Native Vocabulary

Static inspection of `Game.Core.Coordinates.dll` establishes the complete horizontal rotation set
and native clockwise order:

```text
NoRotate
RotateCW
Rotate180
RotateCCW
```

The probe does not infer output direction from those names. For every generated candidate it reads
the attached `IBuildingConnectorData`, selects native `BuildingItemOutput` connectors, transforms
their pivots through the candidate transform and uses the game's `CounterpartConnector` operation
to identify the adjacent output tile. The record therefore preserves both the native rotation and
the output direction actually produced by the candidate.

The corrected runtime record for target `(-49, 5, 0)` established:

```text
NoRotate  -> East  -> (-48, 5, 0)
RotateCW  -> South -> (-49, 6, 0)
Rotate180 -> West  -> (-50, 5, 0)
RotateCCW -> North -> (-49, 4, 0)
```

This is native connector geometry for the inspected build, not an orientation preference.

## Processor Evaluation

The implementation reuses the WP15 boundaries:

- current tutorial and highlighted geometry from the shared F12 snapshot;
- `ExtractorPlacementInitiator` and its registered modular placer;
- runner-owned `OverlappingPlacementData`;
- native `LinePlacementInput` with start and end constrained to the same tile;
- the placer's existing native processor collection in registered order;
- the resolved extractor definition group rather than a concrete-ID assertion.

The v1 runtime artefact showed that setting `PreferredRotation` after
`LinePlacementInput.UpdateDraggedPosition()` was too late: all four labelled cases retained
`NoRotate` pivots and an east-facing output. Decompiled `LineEntityProcessor` IL confirms that it
consumes `StartPivot.Direction`.

The corrected probe starts and stops a fresh registered runner/placer lifecycle for each rotation.
It applies `PreferredRotation` before `UpdateDraggedPosition()` creates `StartPivot` and
`EndPivot`, records those pivots, then invokes the existing processor collection. Its established
`NoRotate` command and WP15 callers remain unchanged. Every orientation still sets flip, force,
confirmation and cancellation to false. Human-input trackers are not invoked.

For each orientation the record contains candidate count, definition, transform, allowability,
affordability, removals, processor errors, footprint, native item outputs and the derived adjacent
output-tile relationships. A legal placement remains distinct from tutorial alignment.

## Observed And Derived Geometry

The observed local geometry is bounded to eight tiles from the target in each native cardinal
direction. Every sampled tile records:

- coordinate and direction/distance from the target;
- native island building-surface membership;
- current building occupancy;
- current extractor-highlight membership;
- explicitly unavailable general-building and routing availability.

The game defines the horizontal tile basis as:

```text
East  = (+1,  0, 0)
South = ( 0, +1, 0)
West  = (-1,  0, 0)
North = ( 0, -1, 0)
```

`IslandLayoutQuery.IsValidAndFilledTile_G` delegates to the island definition's buildable-tile
query. It does not establish belt or general routing availability. The following relationships are
kept separate:

- the connector-adjacent output tile;
- whether the source footprint or output tile is occupied;
- whether the output tile is another extractor highlight;
- bounded island-surface, occupied, unoccupied and highlighted counts per direction;
- nullable general-building and routing availability, currently `null`.

A highlighted output tile is recorded as a relationship, not labelled a conflict. No sampled fact
is converted into a routing score or orientation preference.

The top-level `current_output_relationships` reevaluates the four connector relationships against
the map at capture time. Geometry-only mode first deserialises the bounded reference, verifies its
digest against the current full artefact and validates its same game-instance identity, target,
complete native mapping and non-mutation evidence. Additional fields in the large full artefact do
not enter the reference parser. It then queries the current map for the full footprint, placed
building definition/variant/orientation and all four output tiles. No occupancy is copied from the
prior record. Output-tile occupancy changes only when that exact adjacent tile contains a building.

Geometry-only mode records `target_source=prior_verified_orientation_target`, the source path and
digest, and that both `placement_lifecycle_started` and `placement_processors_run` are false. It
does not claim current extractor validity or complete orientation coverage.

## Mutation Guard

The probe temporarily subscribes to native valid, invalid and failed execution events. It compares
scheduled-action counts, the runner action flag, placed-building counts and the same bounded state
hash used by semantic validation. Placement is stopped and runner preferences are restored in
`finally`.

The Python evidence boundary accepts the artefact only when:

- all four orientations and results are present in native order;
- lifecycle start, input preference, line pivots and candidate rotations match each request;
- candidate rotations and output directions are unique;
- connector pivots and output tiles form a coherent four-way transform relative to the observed
  `NoRotate` result;
- pre/post hashes, building counts and scheduled-action counts match;
- no execution event, action flag or scheduling change occurred;
- placement state was cleaned up;
- `mutation_performed` is false.

## Tutorial Evidence And Open Questions

Existing evidence establishes four adjacent highlighted extractor tiles and proves that a legal
`NoRotate` placement can trigger wrong-extractor deletion guidance. That guidance identifies a
misaligned result but does not state the expected orientation.

The v1 artefact is retained as defect evidence and is not complete orientation evidence. The
corrected native mapping is established, while these questions remain open:

- whether an output tile coinciding with an adjacent highlighted target is meaningful;
- whether such coincidence is a native conflict, a tutorial relationship or merely geometry;
- whether the intended orientation is target-relative, resource-relative or tutorial-scripted.

No preferred or correct tutorial orientation is encoded.

## Manual Validation

1. Build with `dotnet build mapproj.csproj --no-restore`.
2. Restart Shapez 2 so the rebuilt DLL is loaded.
3. Enter `tutorial.TSExtractorBelts_2_PlaceExtractors` with multiple extractor highlights visible.
4. Preserve `state.json` and its tutorial progress and placed-building count.
5. Press F12 and preserve `orientation_analysis.json` immediately as the before-placement record.
   Confirm `orientation_analysis.latest_full.json` and
   `orientation_analysis.latest_full_reference.json` both exist.
6. Inspect `orientation_analysis.json`, `semantic_placement_validation.jsonl` and
   `placement_call_path.jsonl`.
7. Compare each native output direction and adjacent tile with the visible candidate geometry.
8. Compare the eight-tile directional samples with the exported local map geometry.
9. Run the existing authorised `NoRotate` placement. While deletion guidance is active, press F12
   and preserve the fresh `geometry_only_observation` record. It must cite the prior full artefact
   and must not start the placer. Its terminal `result` is `analysed`; its mode identifies the
   read-only geometry path.
10. Delete the building manually, press F12 again and preserve the reset record.
11. Require distinct capture IDs, strictly increasing timestamps, and a fresh revision or changed
    state hash for each transition.
12. Confirm target and per-orientation source-footprint occupancy are false, true and false, and
    inspect output-tile occupancy separately.
13. From the Orielle repository run:

    ```bash
    uv run orielle-orientation-analysis compare \
      --pre /tmp/orientation-pre.json \
      --placed /tmp/orientation-placed.json \
      --reset /tmp/orientation-reset.json
    ```

14. Confirm every capture has unchanged within-run hashes/counts, zero execution/scheduling events,
    `mutation_performed=false` and completed cleanup.

The native four-orientation mapping is proven. The fresh empty, occupied and reset sequence remains
a separate manual runtime validation; build success alone does not establish it.
