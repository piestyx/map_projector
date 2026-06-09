# `state.json` Schema `1.5`

`state.json` is the latest observation snapshot written by the mod bridge to:

`<persistent root>/orielle/shapez2/map_projector/state.json`

It is a bounded observation/export surface. It is not a full save dump, not a simulation graph, and not a command channel.

## Runtime

Purpose:
Expose whether the game runtime is available and whether the bridge has high confidence that a gameplay session is loaded.

Key fields:
- `game_available`
- `save_loaded`
- `runtime.probe_attempted`
- `runtime.core_available`
- `runtime.local_player_available`
- `runtime.current_map_handle_available`
- `runtime.gameplay_session_detected`
- `runtime.gameplay_session_signal`
- `runtime.probe_status`

When attempted:
Every heartbeat.

When skipped:
Never skipped, but probe results can remain negative or failed.

Meaning of `null`:
- `gameplay_session_signal` is `null` only when the current state string could not be resolved.

Meaning of empty arrays:
- Not applicable in this section.

Safety boundaries:
- `gameplay_session_detected=true` only when `Game.Orchestration.Game.CurrentState=InGame`.
- `current_map_handle_available=true` does not imply gameplay or save loaded.
- Menu background/runtime objects may expose player or map handles before a real in-game session is proven.

Known limitations:
- Runtime availability is reflection/probe based, not a hard save lifecycle API contract.

## Reconnaissance

Purpose:
Provide gameplay-gated high-level discovery signals about the current map/tutorial environment.

Key fields:
- `reconnaissance.attempted`
- `reconnaissance.gated_by_gameplay_session`
- `reconnaissance.status`
- `reconnaissance.map_summary`
- `reconnaissance.tutorial_or_objective`
- `reconnaissance.highlight_markers`

When attempted:
Only when gameplay session detection succeeds.

When skipped:
- `status=skipped_not_in_gameplay` when the runtime is not confidently in `InGame`.

Meaning of `null`:
- `entity_count`, `island_count`, `building_count`, `instruction_text`, `marker_count`, and `source_signal` remain `null` when the current safe probe path did not expose the value.
- `entity_count` may remain `null` even when `map_summary.available=true`.

Meaning of empty arrays:
- Not applicable in this section.

Safety boundaries:
- Gameplay-gated.
- High-level discovery only.
- Not full map export.
- No full entity list, no grid occupancy, no belt graph, no simulation state.

Known limitations:
- `map_summary.type_name` can be available while counts remain unavailable.
- Tutorial/objective text is a best-effort string probe, not a normalized task model.

## Learning Surface

Purpose:
Expose the current tutorial/objective/task learning surface for an external observer.

Key fields:
- `learning_surface.status`
- `learning_surface.tutorial.step_id`
- `learning_surface.tutorial.instruction_lazy_text`
- `learning_surface.tutorial.instruction_text`
- `learning_surface.tutorial.instruction_text_plain`
- `learning_surface.tutorial.progress_current`
- `learning_surface.tutorial.progress_required`
- `learning_surface.tutorial.progress`
- `learning_surface.tutorial.input_hints`
- `learning_surface.highlight_targets`
- `learning_surface.highlight_targets.items[].placement_geometry_status`
- `learning_surface.highlight_targets.items[].coordinate_space`
- `learning_surface.highlight_targets.items[].bounds`
- `learning_surface.highlight_targets.items[].cells`
- `learning_surface.highlight_targets.items[].placement_geometry_source_signal`
- `learning_surface.available_tools`

When attempted:
Only when gameplay session detection succeeds.

When skipped:
- `status=skipped_not_in_gameplay` when not confidently in gameplay.

Meaning of `null`:
- Tutorial text/progress/tool fields remain `null` when they were not safely resolved from the current provider path.
- Highlight geometry `coordinate_space`, `cell_count`, bounds members, and source signals remain `null` when the current runtime path does not expose them exactly.

Meaning of empty arrays:
- Empty `input_hints`, `highlight_targets.items`, or `available_tools.items` means the section was probed but no bounded items were resolved.

Safety boundaries:
- Gameplay-gated.
- Tutorial/objective/task surface only.
- `instruction_text` preserves rich text when available.
- `instruction_text_plain` is normalized plain text derived from the rich instruction path.
- `progress` is a normalized summary only when current and required counts were found.
- Hotbar key data may be inferred from toolbar path and is not runtime-confirmed keybinding state.
- Highlight geometry is exported only from exact runtime tutorial objects.
- Bounds can be computed from exported cells when no exact runtime bounds member is exposed.
- No valid-placement inference, empty-space inference, or chunk expansion is performed.
- No screen scraping, OCR, detours, or action execution are used.

Known limitations:
- `TutorialManager.HighlightedPlacers` identifies highlighted tools but does not expose geometry on its own.
- Highlight placement coordinates are best-effort and remain unavailable when the active tutorial step does not expose bounded entry geometry.
- Input hints are extracted from rich text tokens and may not cover all runtime hint forms.
- Tool matching is bounded and tutorial-context dependent.

### Highlight Target Geometry

Purpose:
Expose tutorial-highlighted placement geometry only when the runtime already provides bounded coordinates.

Key fields:
- `learning_surface.highlight_targets.items[].placement_geometry_available`
- `learning_surface.highlight_targets.items[].placement_geometry_status`
- `learning_surface.highlight_targets.items[].coordinate_space`
- `learning_surface.highlight_targets.items[].cell_count`
- `learning_surface.highlight_targets.items[].bounds.available`
- `learning_surface.highlight_targets.items[].bounds.coordinate_space`
- `learning_surface.highlight_targets.items[].bounds.bounds_source`
- `learning_surface.highlight_targets.items[].bounds.source_signal`
- `learning_surface.highlight_targets.items[].cells[]`
- `learning_surface.highlight_targets.items[].placement_geometry_source_signal`
- `learning_surface.highlight_targets.items[].warnings`

Status values:
- `unavailable`: no matching runtime geometry provider was found for the highlighted target.
- `count_only`: a bounded geometry count was found, but no cells or bounds were exported.
- `bounds_only`: bounds were exported without per-cell coordinates.
- `cells_available`: cells were exported but no bounds were exported or computed.
- `available`: cells and bounds were exported.
- `failed`: the probe hit an exception and degraded to warnings.

Warning tokens:
- `highlight_geometry_provider_not_found`
- `highlight_geometry_cells_not_found`
- `highlight_geometry_bounds_not_found`
- `highlight_geometry_cells_truncated`
- `highlight_geometry_coordinate_space_unknown`
- `highlight_geometry_probe_failed`
- `highlight_geometry_single_target_inferred`

Meaning of `null`:
- Top-level `coordinate_space` is `null` when the exported geometry does not share one exact known space.
- `bounds.bounds_source` is `null` when bounds are unavailable or came from mixed sources.
- `bounds.source_signal` and `placement_geometry_source_signal` are `null` when no single exact runtime member path can be named.

Meaning of empty arrays:
- `cells=[]` means no per-cell coordinates were exported, even if bounds or counts were available.

Known limitations:
- The current safe geometry path is step-executor entry data such as `TSE_PendingBuildingsDrawer.Entries` and `*.Indicator.Entries`.
- Exported bounds currently fall back to `computed_from_exported_cells` when cells are available but no exact runtime bounds object was found.

## Placed Buildings

Purpose:
Provide a bounded placed-building summary for the currently loaded gameplay map.

Key fields:
- `placed_buildings.attempted`
- `placed_buildings.gated_by_gameplay_session`
- `placed_buildings.available`
- `placed_buildings.status`
- `placed_buildings.count`
- `placed_buildings.max_items`
- `placed_buildings.items`
- `placed_buildings.source_signal`

When attempted:
Only when gameplay session detection succeeds.

When skipped:
- `status=skipped_not_in_gameplay` when not confidently in gameplay.

Meaning of `null`:
- `count` is `null` when the building count could not be read.
- Position/orientation child fields are `null` when transform data was not safely available.

Meaning of empty arrays:
- `items=[]` means no bounded building items were exported, either because none were observed or because the section was unavailable.

Safety boundaries:
- Gameplay-gated.
- Bounded list export only.
- `max_items` is currently `32`.
- Coordinates are `global_tile` when available through the current transform probe path.
- Not full entity export.
- No inventories, simulation state, belt graph, or throughput state.

Known limitations:
- `count` can exceed the number of exported items due to bounding.
- Item order reflects the current observed enumerable order, not a guaranteed placement chronology.

## Spatial Substrate

Purpose:
Expose gameplay-gated spatial substrate facts that are safely reachable from live island/map state.

Key fields:
- `spatial_substrate.attempted`
- `spatial_substrate.gated_by_gameplay_session`
- `spatial_substrate.available`
- `spatial_substrate.status`
- `spatial_substrate.coordinate_space`
- `spatial_substrate.islands`
- `spatial_substrate.external_file`
- `spatial_substrate.limitations`

When attempted:
Only when gameplay session detection succeeds.

When skipped:
- `status=skipped_not_in_gameplay` when not confidently in gameplay.

Meaning of `null`:
- Island `definition_id`, transform coordinates, orientation values, bounds fields, and footprint counts remain `null` when the current safe probe path did not expose them.
- `coordinate_space` remains `null` when the probe could not establish one exact shared space without conversion.

Meaning of empty arrays:
- `spatial_substrate.islands.items=[]` means island items are not inlined into `state.json`.

Safety boundaries:
- Gameplay-gated.
- Read-only reconnaissance only.
- No placement validity inference.
- No empty-space inference.
- No save mutation or entity control.
- Coordinates are exported in the exact runtime space exposed by the current API path and are not converted manually.

Known limitations:
- `state.json` now carries only a compact spatial substrate summary.
- Full island items are written to `spatial_substrate.json`.
- Buildings use `global_tile` while substrate currently uses `global_chunk`; no conversion is performed.

## Coordinate Model

Purpose:
Expose which coordinate spaces are currently observed and which runtime constants or APIs describe relationships between them.

Key fields:
- `coordinate_model.attempted`
- `coordinate_model.available`
- `coordinate_model.status`
- `coordinate_model.observed_spaces`
- `coordinate_model.relationships`
- `coordinate_model.conversion_apis`
- `coordinate_model.conversion_examples`
- `coordinate_model.notes`
- `coordinate_model.limitations`

When attempted:
Every heartbeat.

When skipped:
- Never intentionally skipped, but the section can remain `unavailable` or `failed`.

Meaning of `null`:
- Relationship multipliers remain `null` when no verified runtime constant was exported.
- `source_signal` remains `null` when no safe runtime relationship or API signal was confirmed.
- Conversion example `source`, `target`, or `target_bounds` can remain `null` on unavailable examples.

Meaning of empty arrays:
- Empty relationship, conversion, or example arrays mean no compact facts were exported for that category.

Safety boundaries:
- Read-only metadata reconnaissance only.
- No chunk-to-tile conversion is applied.
- No global chunk expansion is applied.
- No placement validity inference.
- No empty-space inference.

Known limitations:
- Observed spaces are currently `global_tile` for placed buildings and `global_chunk` for substrate.
- Runtime relationship export is limited to compact constants.
- Relationship multipliers are exported only when the runtime constant is resolved and named explicitly by `source_signal`.
- Conversion examples are bounded samples, not a full converted tile map.
- Conversion APIs and conversion examples do not imply tile placement validity.
- `notes` capture design/runtime context and do not drive export logic.

## Observation Trace

Purpose:
Track meaningful change between the previous and current in-memory observation snapshots.

Key fields:
- `observation_trace.available`
- `observation_trace.tick`
- `observation_trace.previous_tick`
- `observation_trace.trace_epoch`
- `observation_trace.reset_reason`
- `observation_trace.current`
- `observation_trace.previous`
- `observation_trace.delta`
- `observation_trace.outcome`
- `observation_trace.recent_events`

When attempted:
During gameplay heartbeats after a valid current observation snapshot can be built.

When skipped:
- Becomes unavailable outside gameplay or when required observation data disappears.

Meaning of `null`:
- Snapshot and delta fields remain `null` when the corresponding values are unknown or not applicable.
- `reset_reason` is `null` during a normal non-reset delta.

Meaning of empty arrays:
- `recent_events=[]` means no bounded trace events are currently retained in memory.

Safety boundaries:
- Previous/current comparison is entirely in-memory.
- Trace resets on non-gameplay/session transitions and selected data-loss/session-shift conditions.
- `recent_events` is bounded, not a durable event history.
- The current `outcome.kind` can return to `none` after a previously observed delta has been absorbed.
- Persistent meaningful event history lives in `events.jsonl`, not in `state.json`.

Known limitations:
- The trace is not replayed from disk after restart.
- Reset heuristics are intentionally conservative and can discard continuity across session transitions.

## Diagnostics

Purpose:
Surface non-fatal probe issues, persistent warnings, and intentionally unsupported feature markers.

Key fields:
- `diagnostics.errors`
- `diagnostics.warnings`
- `diagnostics.unsupported`

When attempted:
Every heartbeat.

When skipped:
Never skipped.

Meaning of `null`:
- Not used here; diagnostics are arrays.

Meaning of empty arrays:
- Empty `errors` or `warnings` means no current bounded diagnostic entries were retained.

Safety boundaries:
- Warnings are not fatal.
- Unsupported markers describe intentionally unimplemented features rather than runtime failures.
- Diagnostics are bounded and de-duplicated in memory.

Known limitations:
- Warning entries persist for the lifetime of the mod process once observed.
- Diagnostics are intended for review/debugging, not as a stable control protocol.
