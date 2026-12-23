<p align="center">
  <a href="https://piestyx.dev/game-mods/shapez-2/"><img src="assets/shapez-2.png" width="96" height="96" alt="Map Projector on piestyx.dev"></a>
</p>

![Map Projector](assets/readme-banner.png)

[![.NET](https://img.shields.io/badge/.NET-10.0-512BD4)](https://learn.microsoft.com/en-us/dotnet/) [![language](https://img.shields.io/badge/language-C%23-239120)](https://learn.microsoft.com/en-us/dotnet/csharp/tour-of-csharp/overview) [![OS](https://img.shields.io/badge/OS-Linux-0078D4)](https://kernel.org) [![CPU](https://img.shields.io/badge/CPU-x86__64-FF8C00)](#build-on-linux) [![Licence](https://img.shields.io/badge/licence-0BSD-207164)](LICENSE)

<br><img src="assets/shapez-2.svg" align="center" width="80" height="80" alt=""><br>

# map_projector

I built this for Orielle so I could read part of a Shapez 2 factory and send a move back. For example, I can see where a miner and the Vortex are, work out a conveyor route outside the game and ask Shapez 2 to place it. The game checks whether it fits. You can also just read the snapshots.

## Build on Linux

I use the .NET 10 SDK. You'll need the game's managed assemblies and [Shapez Shifter 0.10.0 or later](manifest.json). From this folder, point Bash at the directory of game DLLs and the loader DLL.

```bash
export SPZ2_PATH="/path/to/shapez 2/shapez 2_Data/Managed"
export SPZ2_SHIFTER="/path/to/ShapezShifter.dll"
dotnet build mapproj.csproj -c Release
```

The build stays in `bin/Release/netstandard2.1/`, even if you've set `SPZ2_PERSISTENT`.

## Install and check

Enable Shapez Shifter and its dependencies in the game. With the game closed, set the persistent data directory and install the two files below. This replaces an existing copy of those files.

```bash
export SPZ2_PERSISTENT="/path/to/Shapez 2 persistent data"
install -Dm644 -t "${SPZ2_PERSISTENT:?Set SPZ2_PERSISTENT first}/mods/mapproj" \
  bin/Release/netstandard2.1/{mapproj.dll,manifest.json}
```

Load a factory with an active delivery objective. Look for `orielle/shapez2/map_projector/state.json` under Unity's persistent data directory. If the game process inherits `SPZ2_PERSISTENT`, the mod uses that base directory for its files. Setting it in a build shell alone won't change a separately launched game.

Check that `game_available` is true and `export_tick` advances roughly every two seconds. If the tick stays at 1, look for `map_projector tick registration failed` in Unity's `Player.log` and check the loader dependencies.

The ordinary snapshot includes active objectives, nearby resource and building tiles, belts, Vortex inputs, island crossings and available actions. Use `objectives` when several lines are active. A missing count is unknown.

## Sending a move

All paths below are relative to the folder containing `state.json`.

- Check `available_actions`. The mod supports `place_mini_miner`, `place_half_destroyer`, `place_conveyor_route`, `place_conveyor_route_elevated` and `delete_building`.
- [Creator control](Control/CreatorControl.cs) in `command_bridge/creator_control/current.json` must be valid and running. Use a fresh `action-` ID, the current snapshot revision and a future UTC expiry. See the [request fields](Models/ActionModels.cs) and [validation rules](Actions/ActionRequestValidator.cs).
- Write the complete request to a temporary file, then rename it to `actions/inbox/<request_id>.json`. Read `actions/results/<request_id>.json`. Reusing an ID won't replace the original outcome. If it's `uncertain`, check the factory before trying another move.

A completed action means the game accepted the request. I still check later snapshots for delivery. Leave `training.json` absent for ordinary play. Its presence selects the [restricted version 2 interface](Control/TrainingBoundary.cs), which also checks the save, game instance, configuration and episode.

## Offline checks

The .NET 10 harness uses temporary files and a fake executor. It needs no game or loader. With both reference paths set, `./tests/build.sh` also checks the solution build and placement results against the game’s event library in a temporary directory.

```bash
dotnet run --project tests/CompanionHarness -- publication
dotnet run --project tests/CompanionHarness -- actions
```

## Workshop

The scripts in `Steam/` publish to the Workshop. You can skip them for local play. They need `STEAM_USER`, a preview at `Steam/preview.png` and the folder to upload as their first argument.

## Licence and credits

My code, documentation and [conveyor icon](assets/shapez-2.svg) are under [0BSD](LICENSE). You can use, change and share them, including commercially, without crediting me.

The optional [Steam publishing files](Steam/) draw on [tobspr Games’ examples](https://github.com/tobspr-games/shapez2-mod-samples) and [Raphdf201’s template](https://github.com/Raphdf201/shapez2-template). Keep [tobspr Games’ MIT notice](Steam/LICENSE) with the adapted files. Raphdf201’s own contributions use [the Unlicense](https://github.com/Raphdf201/shapez2-template/blob/master/LICENSE.txt).

This is an unofficial mod for [Shapez 2](https://shapez2.com/) by tobspr Games. The licence excludes the game, its assets and branding (including the banner), Shapez Shifter and other dependencies.
