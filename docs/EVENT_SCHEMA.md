# `events.jsonl` Schema

`events.jsonl` is written to:

`<persistent root>/orielle/shapez2/map_projector/events.jsonl`

It is an append-only compact meaningful event stream.

- One JSON object is written per line.
- `state.json` remains the latest snapshot.
- `events.jsonl` is the compact event history.
- Only classified outcomes are written.
- Heartbeats without classified outcome changes do not append lines.
- Duplicate prevention is in-memory only.
- Append failure does not stop heartbeat export.

## Write Rule

An event line is appended only when the current observation trace outcome is classified and meaningful:

- `partial_success`
- `task_complete`
- `possible_failure_or_recovery`
- `manual_state_change_observed`
- `unknown_change`

`none` is never appended.

## Duplicate Prevention

The bridge keeps the last written event identity in memory and suppresses re-appending the same classified event identity within the running process.

The current identity uses the trace epoch, export tick, outcome kind, delta values, and previous/current tutorial step transition fields. It is intentionally process-local and not persisted across restarts.

## Schema

Example shape:

```json
{
  "schema_version": "event.0.1",
  "export_tick": 92,
  "exported_at_utc": "2026-06-08T10:11:12Z",
  "event_kind": "partial_success",
  "confidence": "observed_progress_delta",
  "trace_epoch": 1,
  "tutorial": {
    "step_id": "tutorial.TSExtractorBelts_2_PlaceExtractors",
    "previous_step_id": null,
    "instruction_text_plain": "Place Mini-Miners on the highlighted areas (1 / 4)",
    "input_hints": [],
    "progress_before": 0,
    "progress_after": 1,
    "progress_required": 4
  },
  "tool": {
    "label": "Mini-Miner",
    "definition_id": "ExtractorDefaultVariant",
    "placement_initiator_id": "ExtractorPlacementInitiator",
    "inferred_hotbar_key": "5"
  },
  "delta": {
    "progress_delta": 1,
    "building_count_delta": 1
  },
  "placed_building": {
    "available": true,
    "definition_id": "ExtractorDefaultInternalVariant",
    "variant_id": null,
    "label": "Mini-Miner",
    "position": {
      "x": -49,
      "y": 5,
      "z": 0,
      "coordinate_space": "global_tile"
    },
    "orientation": "RotateCW"
  },
  "notes": []
}
```

## Field Notes

### Top-level

- `schema_version`: event stream version. Current value is `event.0.1`.
- `export_tick`: heartbeat tick that produced the classified outcome.
- `exported_at_utc`: UTC timestamp for the heartbeat that emitted the line.
- `event_kind`: classified outcome kind.
- `confidence`: classifier confidence label from the current observation trace.
- `trace_epoch`: current in-memory trace epoch.

### `tutorial`

- `step_id`: current tutorial step id when available.
- `previous_step_id`: previous tutorial step id when available.
- `instruction_text_plain`: current normalized plain instruction text when available.
- `input_hints`: current extracted input hint names when available.
- `progress_before`: previous tutorial progress count when available.
- `progress_after`: current tutorial progress count when available.
- `progress_required`: current or previous required progress count when available.

### `tool`

Best-effort current tutorial tool context.

- `label`
- `definition_id`
- `placement_initiator_id`
- `inferred_hotbar_key`

These can be `null` when tool matching is unavailable.

### `delta`

- `progress_delta`
- `building_count_delta`

Unknown delta values remain `null`.

### `placed_building`

Best-effort bounded placed-building summary from the current observation surface.

- `available`
- `definition_id`
- `variant_id`
- `label`
- `position`
- `orientation`

This is not a guaranteed causal placement replay. It is derived from the current bounded placed-building export and can remain unavailable.

### `notes`

Classifier notes copied from the current observation outcome.

## Failure Handling

- If append fails, heartbeat export continues.
- Diagnostics may surface:
  - `event_append_failed`
  - `event_duplicate_suppressed`
  - `event_export_unavailable`
