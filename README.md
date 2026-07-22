# map_projector

`map_projector` is Orielle's small local Shapez 2 interface. It has two production jobs:

1. write a compact useful game snapshot;
2. execute one bounded native gameplay action requested by Orielle.

Planning, character expression, memory and learning belong to Python. The companion never chooses
an extractor, orientation or conveyor route.

## Local interface

The mod writes:

```text
<persistent data>/orielle/shapez2/map_projector/state.json
```

Snapshot schema `orielle.shapez2.snapshot.1` contains the current ordinary delivery objective,
relevant map tiles, placed buildings, observed belt paths, Vortex inputs, Mini-Miner placement
options, native island-notch transitions and currently available action kinds. Tiles are bounded to
the active resource-to-Vortex area and coordinates without an island, building or resource fact are
omitted.

`conveyor_placeable` means the tile is an empty native building surface. The actual conveyor
placement attempt remains authoritative for full path semantics, affordability and connector
behaviour.

Orielle writes one request to:

```text
actions/inbox/<request_id>.json
```

and reads one result from:

```text
actions/results/<request_id>.json
```

Supported high-level actions are:

- `place_mini_miner` with one coordinate and native orientation;
- `place_conveyor_route` with one ordered route and endpoint directions;
- `delete_building` with one observed coordinate and expected definition.

The conveyor request is processed as one native path-placement action. The companion does not
replace the requested route and does not expose a separate preflight operation.

Requests carry a request identifier, a gameplay-fact snapshot revision and an expiry. The existing
creator running/paused/stopped record remains enforced. A small on-disk ledger prevents a request
from being executed twice after a crash.

## Development

```bash
dotnet build mapproj.sln --no-restore
dotnet run --project tests/CompanionHarness/CompanionHarness.csproj -- request
dotnet run --project tests/CompanionHarness/CompanionHarness.csproj -- snapshot
```
