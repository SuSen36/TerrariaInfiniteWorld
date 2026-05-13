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
- recenter/load/generate skeleton for single-player horizontal streaming,
- continuous vanilla-style deterministic terrain with beach bands generated as ordinary repeatable biomes instead of fixed map-edge oceans.

Multiplayer, vertical infinity, custom global map UI, and full vanilla biome/structure parity are future milestones.

## tModLoader layout

```text
TerrariaInfiniteWorld.csproj   tModLoader project file
build.txt                      tModLoader build metadata
description.txt                workshop/mod browser description
TerrariaInfiniteWorld.cs        Mod entry point
Core/                          Chunk model, storage, and generation code
Systems/                       tModLoader systems and tile adapters
```

## Build

Clone or copy this folder directly into `Documents/My Games/Terraria/tModLoader/ModSources/TerrariaInfiniteWorld`.

The expected layout is the same as a normal tModLoader mod source folder: `../tModLoader.targets` must exist next to the mod folder. Build through the tModLoader in-game mod sources menu, open `TerrariaInfiniteWorld.sln` in Visual Studio, or run `dotnet build TerrariaInfiniteWorld.csproj` from inside this folder in that workspace.

## Roadmap

1. M0: repository + tModLoader skeleton.
2. M1: chunk model, serializer, file-backed chunk store.
3. M2: initial vanilla world slicing and reload.
4. M3: horizontal recenter MVP.
5. M4: deterministic terrain generator.
6. M5: active-window map persistence and return visits.
7. M6: modded content compatibility.
8. M7: experimental multiplayer.
