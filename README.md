# Terraria Infinite World

Prototype tModLoader mod for Minecraft-like horizontal infinite exploration in Terraria.

The implementation deliberately avoids replacing Terraria's fixed-size `Main.tile`, `WorldMap`, and `WorldFile` with truly unbounded arrays. Instead, it uses:

- a fixed vanilla active window,
- a `long`-based global X coordinate,
- 200x150 tile chunks aligned to Terraria network sections,
- sidecar chunk persistence,
- recentering when the player approaches the active window edge.

## Current scope

This repository starts with the foundation:

- tModLoader mod skeleton,
- pure .NET chunk coordinate/storage/serialization core,
- world metadata save/load,
- initial world slicing into chunks,
- recenter/load/generate skeleton for single-player horizontal streaming.

Multiplayer, vertical infinity, custom global map UI, and rich biome generation are future milestones.

## Layout

```text
src/TerrariaInfiniteWorld.Core/   Pure .NET chunk model and storage
src/TerrariaInfiniteWorld/        tModLoader integration
tests/TerrariaInfiniteWorld.Tests Core unit tests
```

## Build

Core tests:

```bash
dotnet test TerrariaInfiniteWorld.sln
```

tModLoader mod:

Place or clone this repository under a tModLoader mod source workspace where `../tModLoader.targets` exists, then build `src/TerrariaInfiniteWorld/TerrariaInfiniteWorld.csproj` through tModLoader or `dotnet build`.

## Roadmap

1. M0: repository + tModLoader skeleton.
2. M1: chunk model, serializer, file-backed chunk store.
3. M2: initial vanilla world slicing and reload.
4. M3: horizontal recenter MVP.
5. M4: deterministic terrain generator.
6. M5: active-window map persistence and return visits.
7. M6: modded content compatibility.
8. M7: experimental multiplayer.
