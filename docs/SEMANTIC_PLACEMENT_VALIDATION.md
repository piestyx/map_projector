# Native Mini-Miner Semantic Placement Validation

## Purpose And Boundary

The WP15 experiment asks the game to validate one explicit highlighted Mini-Miner tile through the
registered native placement processors. It does not confirm placement, construct a player action,
schedule work, or modify the map.

Each distinct F12 press runs the focused call-path inspection, this one-rotation semantic
experiment and the separate all-orientation analysis described in `ORIENTATION_SEMANTICS.md`. The
semantic result is appended to:

`<persistent root>/orielle/shapez2/map_projector/semantic_placement_validation.jsonl`

## Semantic Input

The selected target comes only from the current highlight geometry whose target key is exactly
`ExtractorPlacementInitiator`. Cells are ordered by `z`, then `y`, then `x`; the first cell is used.
Arbitrary coordinates are not accepted.

The probe resolves the registered initiator and requires `CanStartPlacement` to be true. It starts
the registered placer through `EntityPlacementRunner` to obtain the runner-owned pooled placement
data. The resulting types must be:

- `Game.Interaction.EntitiesPlacement.ModularEntityPlacer<OverlappingPlacementData>`;
- `LinePlacementInput<GlobalTileCoordinate, TileDirection, GlobalTilePivot>`;
- `Game.Placement.Data.OverlappingPlacementData`.

This differs from the initial WP15 premise. The preserved runtime diagnostic shows that the
registered extractor uses `LinePlacementInput` and `LineEntityProcessor`, because
`CreateDefaultPlacer` selects the placer from the extractor definition group's
`DefaultPreferredPlacementMode`. The factory's third argument is a tutorial
`BuiltinPlacementOfInterest`, not a single-placement range. The experiment follows the registered
runtime chain and constrains it to one tile by giving start and end the same coordinate.

The runner-created input receives the selected `GlobalTileCoordinate`, `GridRotation.NoRotate`,
`IsFlipped=false`, `UseForce=false`, `Confirmed=false` and `Cancelled=false`.

`PreferredRotation` is assigned before `UpdateDraggedPosition()` creates the line pivots. Native IL
inspection confirms that `LineEntityProcessor` consumes `StartPivot.Direction`; changing the
preference after pivot creation does not rotate the candidate.

The expected building identity is the `IBuildingDefinitionGroup` recovered from the registered
placer's representing definition. Candidate acceptance is based on membership in that group, not a
hard-coded concrete definition ID. Diagnostics record the expected group ID, semantic initiator
identity, representing definition ID and actual candidate definition ID separately.

Runtime evidence also disproved the earlier assumption that the candidate would be named
`ExtractorDefaultVariant`. The registered processor produces the concrete
`ExtractorDefaultInternalVariant`, which is valid because it belongs to the resolved extractor
definition group.

## Native Processor Chain

The probe requires the registered processor list to contain the closed native
`LineEntityProcessor` and records every processor concrete type in execution order. It clears the
pooled placement data and placement errors, derives the read-only layout model from the real map,
and calls the placer's private `ProcessPlacementProcessors` entry point once.

That method is the game's own ordered processor loop. WP15 does not reconstruct processors or call
them in a mod-defined order. Processor outputs remain temporary placement data.

## Human-Input Boundary

No placement tracker is invoked. In particular, the experiment does not call:

- `MousePlacementTracker`;
- `CompletePlacementTracker`;
- `CancelPlacementTracker`;
- any raw mouse or keyboard gameplay input;
- any synthetic confirmation through `InputDownstreamContext`.

F12 is only the developer trigger for the synchronous diagnostic operation.

## Acceptance Invariants

A diagnostic is `validated` only when all of these conditions hold:

- the source cell belongs to current extractor highlight geometry;
- the registered extractor initiator is available and not already placing;
- the placer, input and data types match the bounded Mini-Miner path;
- the native extractor line processor is present and produces exactly one candidate;
- exactly one `BuildingPlacement` and zero `IslandPlacement` values result;
- the candidate belongs to the resolved extractor definition group and its position matches the
  selected cell;
- allowability is neither `InvalidPlacement` nor `ValidPlacementButRequiresAcknowledge`;
- native `WillBePlaced` returns true;
- `CanAfford`, `CanAffordBlueprintCost` and `CanFitChunkLimit` are true;
- no extra building or island removals are requested;
- the placement error collection remains empty;
- confirmation, cancellation, force and flip remain false;
- no placement execution event or newly scheduled player action is observed;
- bounded pre/post map-state hashes and building counts match;
- the runner has no active placer after cleanup.

Any unresolved or failed invariant produces `rejected`; an exception produces `error`.

## Mutation Guard And Cleanup

The probe temporarily subscribes to the runner's valid, invalid and failed placement execution
events. It compares the player-action manager's scheduled-action count and the runner action flag,
then compares pre/post hashes derived from tutorial progress and the bounded placed-building export.
Any change produces a critical log message and rejects the result.

Cleanup always forces confirmation, cancellation and force back to false, stops the registered
placer in `finally`, restores the runner's prior rotation and flip preferences, and unregisters the
temporary event callbacks.

The state hash is deliberately bounded by currently exported tutorial and building evidence. It is
not a complete hash of every internal game object, so manual visual and `state.json` comparison
remain required.

The call-path and semantic records receive the same pre-operation runtime, tutorial and learning
surface snapshot. They therefore cannot disagree about the tutorial step within one F12 operation.

## Manual Validation

1. Build and deploy with `dotnet build mapproj.csproj --no-restore`.
2. Restart or reload Shapez 2 so the rebuilt DLL is loaded.
3. Enter `tutorial.TSExtractorBelts_2_PlaceExtractors` with the Mini-Miner tool available.
4. Preserve the current `state.json` and note the placed-building count.
5. Press F12 once.
6. Preserve the newest lines from `placement_call_path.jsonl` and
   `semantic_placement_validation.jsonl`, and preserve `orientation_analysis.json`.
7. Inspect `Player.log` for `map_projector`, exception, error and mutation-guard messages.
8. Preserve the post-trigger `state.json` and compare tutorial progress, highlighted cells and
   placed buildings with the pre-state.
9. Confirm visually that no building appeared and no placement remains active.

## What This Proves

A `validated` runtime record proves only that the registered native Mini-Miner processor chain can
consume one explicit highlighted semantic coordinate and produce an allowable temporary candidate
without mouse input or player-action scheduling.

## Observed Validation

The manual run recorded at `2026-07-11T15:12:03.626Z` produced `validated` with no rejection
reasons. It selected `global_tile (-49, 5, 0)` and resolved:

- expected definition group: `ExtractorDefaultVariant`;
- concrete definition: `ExtractorDefaultInternalVariant`;
- allowability: `ValidPlacement` (`3`), with `WillBePlaced=true`;
- affordability, blueprint affordability and chunk fit: all true;
- extra building and island removals: zero;
- processor errors: none.

The pre/post state hash was
`1961a1d3dd59f55c5f9cec9b39aa6cd3a7ad0a70f01db6e5a36217478bbd0cfe`.
Placed-building and scheduled-action counts remained zero, all execution-event flags remained
false, and placement cleanup succeeded. The paired call-path record reported the same tutorial
step: `tutorial.TSExtractorBelts_2_PlaceExtractors`.

It does not prove command transport, authorisation integration, confirmation, placement execution,
action acknowledgement, action-to-observation correlation, arbitrary coordinates, other buildings,
or live retained learning.
