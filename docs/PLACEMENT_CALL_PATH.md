# Mini-Miner Placement Call-Path Investigation

## Status

Placement execution feasibility remains unresolved. `map_projector` can inspect the placement
context and candidate engine call path. The same F12 operation runs the non-mutating semantic
validation described in `SEMANTIC_PLACEMENT_VALIDATION.md` and the all-orientation analysis in
`ORIENTATION_SEMANTICS.md`; none of these probes creates or schedules a player action.

The developer-only F12 investigation is read-only. Each distinct F12 press triggers one bounded
capture. Complete semantic and orientation processing requires
`tutorial.TSExtractorBelts_2_PlaceExtractors`; after tutorial transition the orientation path may
emit only a geometry capture for the target in the latest verified same-instance full orientation
record. That mode reads current map occupancy without starting placement.
Diagnostics are appended to:

`<persistent root>/orielle/shapez2/map_projector/placement_call_path.jsonl`

## Reused Runtime Surfaces

The investigation uses existing `map_projector` discovery and export helpers rather than a second
reconnaissance implementation:

- `ProbeRuntimeStatus` for game and gameplay-session availability;
- `ProbeLearningSurface` for tutorial progress and highlighted `global_tile` cells;
- `ProbePlacedBuildings` for bounded pre/post building state;
- `TryGetPlayerInteractionOrchestrator` and `TryGetPlacementInitiatorRegistry`;
- `TryResolvePlacementInitiatorId` for reverse registry lookup;
- existing recursive field/property access and current-map discovery.

The required initiator ID is `ExtractorPlacementInitiator`. The runtime investigation records the
closed concrete types it can reach for the initiator, placer, placement runner, placement data,
trackers, processors, player-action manager and map. It records implemented interfaces and only
members with placement-related names. It does not dump assemblies.

## Decompiled Call Chain

Inspection used the installed Shapez 2 `SPZGameAssembly.dll` and `Game.Interaction.dll` together
with the official ShapezShifter references. The known candidate chain is:

```text
ExtractorPlacementInitiator registry entry
  -> concrete IEntityPlacer
  -> EntityPlacementRunner.PreparePlacementData(IEntityPlacer)
  -> IEntityPlacer.Update(..., IPlacementData, PlacementErrors, ...)
  -> EntityPlacementRunner.ExecutePlacementAction()
  -> EntityPlacementRunner.CreatePlacementAction()
  -> EntityPlacementRunner.CreateBuildingPlacementAction()
  -> ActionModifyBuildings
  -> PlayerActionManager.TryScheduleAction(...)
  -> valid, invalid or failed-execution event surface
```

`ExtractorPlacementInitiator` is an initiator registry identifier, not a confirmed CLR type.
The exact closed Mini-Miner placer type is therefore captured at runtime rather than inferred from
the identifier.

The preserved runtime diagnostic resolves a `ModularEntityPlacer<OverlappingPlacementData>` whose
input and first processor are line-oriented. Static inspection confirms that
`CreateDefaultPlacer` selects single, line or area placement from the definition group's
`DefaultPreferredPlacementMode`; the extractor call's numeric third argument is
`BuiltinPlacementOfInterest`, not a placement range. WP15 therefore uses the registered
`LinePlacementInput` and `LineEntityProcessor`, constrained to a single coordinate.

Runtime evidence also resolves the processor-produced building as
`ExtractorDefaultInternalVariant`. This is a concrete member of the extractor definition group;
the earlier expectation that the candidate ID itself would be `ExtractorDefaultVariant` was
incorrect. WP15 validates group membership and records both identities.

## Known Validation Path

`EntityPlacementRunner.PreparePlacementData` obtains the placer's `PlacementDataType` and reuses or
creates an `IPlacementData` instance through its placement-data pool and dependency container.

The current placer updates that data through `IEntityPlacer.Update`. On confirmation, the runner
requires no placement errors before entering the action path. The runner also checks
`IPlacementData.CanAfford`.

`CreateBuildingPlacementAction` obtains building placements and retains placements for which
`BuildingPlacementFeedbackExtensions.WillBePlaced(PlacementAllowability)` is true. The lower action
layer includes `ActionModifyBuildings.CheckPlace`, `IsPossible`, `ExecuteInternal` and
`TryPlaceBuilding`; building placement requirements include `IBuildingPlacementRequirement.Check`.
Extractor-specific evidence includes
`OnlyOnShapeResourcePatchPlacementRequirement.IsValidExtractorPlacement`.

These methods identify candidate validation surfaces. Merely finding them does not prove that an
external caller can construct valid placement data or safely call them.

## Known Execution Path

The building action path constructs placement and deletion payloads plus blueprint cost, then
constructs `ActionModifyBuildings(map, player, ModifyBuildingsPayload, true)`. Execution is handed
to `PlayerActionManager.TryScheduleAction`; the player-action manager later executes scheduled
actions on the game lifecycle.

`EntityPlacementRunner` exposes valid and invalid execution events and an
`OnPlacementFailsToExecuteDueToUnexpectedErrors` interface event. Acceptance by a runner,
scheduled action execution and later observed map state remain distinct evidence stages.

The F12 handler runs from `map_projector`'s existing tick callback, so its reflection occurs on the
same game-thread lifecycle used by the heartbeat. It never calls the action path above.

One shared pre-operation runtime and learning-surface snapshot is constructed before the call-path
and semantic diagnostics run. Both records therefore report the same tutorial step for one F12
operation.

## Mutation Guard

Before and after reflection, the investigation captures:

- tutorial step and progress;
- highlighted cells;
- placed-building count;
- export tick reference.

The diagnostic reports whether the bounded gameplay surfaces are equivalent and always records
`mutation_attempted` as false. This comparison is a guard and diagnostic, not proof that all game
state is identical.

## Missing Links

- The closed concrete `IEntityPlacer` and tracker/processor types for the active Mini-Miner tool
  require one in-game F12 diagnostic.
- The ownership path from `ExtractorPlacementInitiator` to the active placer must be confirmed at
  runtime.
- The supported way to create and update placement data for the highlighted cell is not proven.
- The exact read-only allowability check that can be called without advancing player interaction is
  not proven.
- The required player, viewport and map dependencies are visible, but their safe lifetime and
  invocation contract are not established.
- Correlation between a scheduled action, execution event and later `map_projector` revision is not
  implemented.

## Next Safe Experiment

Run the F12 investigation once in the expected tutorial step and preserve both diagnostic lines,
pre/post `state.json` files and `Player.log`. Confirm that semantic validation produces one expected
building candidate and that every mutation guard remains false. Do not invoke
`ExecutePlacementAction`, create `ActionModifyBuildings`, or schedule a player action; those remain
outside the proven boundary.
