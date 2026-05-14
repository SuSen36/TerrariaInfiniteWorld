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
- chunk sidecar persistence for tiles plus vanilla-style persistent objects: chests, signs, tile entities, weighted pressure plates, saved NPCs/town NPCs, map exploration, liquid update queues, modded tile/wall identities, and tModLoader container extras such as mannequin armor and item frames. Item, NPC, tile-entity, map, mod-block, and container payloads are stored through tModLoader-style tags instead of per-mod hardcoded fields,
- recenter/load/generate skeleton for single-player horizontal streaming,
- vanilla segment architecture for cached, overlapped worldgen-compatible source ranges,
- experimental multiplayer synchronization for server-owned active-window origin and player global positions.

The segment generator is designed to avoid hand-written terrain rules. Infinite X maps into cached vanilla source ranges with an overlap margin and only consumes each range's safe core area. The current provider reads from captured original-world chunks as a compatibility fallback. The next generation direction is a continuous redirected worldgen provider: run vanilla and mod `ModifyWorldGenTasks` passes against a normal active window while redirecting boundary/global-X assumptions into long-based infinite coordinates, instead of stitching separate temporary worlds together. Multiplayer is now an experimental server-authoritative prototype; vertical infinity, custom global map UI, and full redirected vanilla/mod worldgen are future milestones.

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
5. M4: vanilla segment/template generator.
6. M5: dirty chunk tracking and return-visit polish.
7. M6: deeper modded content compatibility.
8. M7: experimental multiplayer.
