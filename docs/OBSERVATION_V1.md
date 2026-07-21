# Observation V1

Observation V1 describes the factual export half of the private Shapez 2 map projector integration. Command validation and execution exist separately; the observation path is not an in-game decision-maker.

## Proven

- Linux `.NET` build/deploy/load works locally.
- The private local mod loads as `mapproj.dll`.
- Heartbeat export writes `state.json`.
- Unity `persistentDataPath` fallback works when `SPZ2_PERSISTENT` is not set.
- Gameplay/menu gating distinguishes `InMainMenu` from `InGame`.
- The tutorial learning surface exports step id, instruction text, plain text, progress, input hints, and tool affordance context.
- Manual outcome tracing works through the in-memory observation trace.
- Placed-building summary exports bounded building observations including definition, label, position, and orientation when available.
- The codebase has been refactored into focused files rather than a monolithic `Main.cs`.

## Known Limitations

- Highlighted placement coordinates are not always available through the current safe provider path.
- Hotbar key data is inferred from toolbar path, not confirmed from runtime keybinding state.
- Command ingestion is outside this observation contract and is implemented by a separate strict bridge.
- There is no input automation.
- There is no save mutation.
- There is no full entity export.
- There is no belt graph export.
- There is no Orielle integration.
- There is no GSAMA integration.
- There are no Sharp Detour hooks.

## Architecture Boundary

- This document covers the observation/export boundary.
- The mod is not Orielle's brain.
- The mod does not decide actions.
- The mod does not learn.
- The mod does not plan.
- Ordinary extractor candidates are exported as a complete factual set; no preferred candidate is exported.
- External Orielle/controller components are expected to consume exports and reason outside the game process.

## Event Surface

Observation V1 now includes a compact append-only `events.jsonl` stream for classified meaningful outcomes.

- `state.json` remains the latest snapshot.
- `events.jsonl` is compact event history.
- Only classified outcomes are appended.
- Heartbeats without meaningful classified change do not append event lines.

## Next Intended Stage

The next stage after this docs/events pass should be an external consumer/observer prototype that reads the exported state and event stream outside the game. The next step is not more in-mod intelligence.
