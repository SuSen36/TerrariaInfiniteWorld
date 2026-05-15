# Development plan

## Implemented foundation

- tModLoader mod skeleton.
- Chunk model for deterministic chunk coordinates.
- 200x150 chunk geometry aligned with Terraria sections.
- Binary chunk serializer with atomic file writes.
- Sidecar chunk store grouped by 32x32 chunk regions.
- Chunk sidecar data for vanilla-style persistent world objects: chest inventories/names, sign text, tile entities, weighted pressure plates, saved NPCs/town NPCs, map exploration, liquid update queues, modded tile/wall identities, and tModLoader container extras such as mannequin armor and item frames. Item, NPC, tile-entity, map, mod-block, and container payloads are stored through tModLoader-style tags so modded data is preserved without per-mod hardcoding.
- Vanilla segment generator architecture with safe core width, overlap margins, provider caching, and adjacent-segment prefetch hooks.
- `ModSystem` integration that:
  - stores `originX` in tModLoader world data,
  - slices the active world into chunk files,
  - reloads saved/generated chunks into the active window,
  - attempts single-player horizontal recentering.
- Standard tModLoader ModSources layout with no separate test module.
- Experimental multiplayer layer where the server owns recentering and syncs the active-window origin plus player global positions to clients.

## Known limitations

- This is not yet a fully playable infinite-world release.
- Multiplayer support is experimental. The active window is server-authoritative and player global positions are synchronized, but large tile-section streaming, late-join stress cases, and conflict resolution still need in-game multiplayer validation.
- Bestiary/world-event state outside the active window still needs dedicated serialization passes.
- tModLoader `TileIO` is internal and world-sized, so chunk persistence stores equivalent chunk-local tags for modded tile/wall identities and the world-save container extras that can be scoped to tiles/entities. Mod tile entities still use their own `SaveData`/`LoadData`.
- The recenter implementation is intentionally simple and must be tested inside tModLoader before release.
- The current provider is a compatibility bridge that reads from captured original-world chunks. The temporary-world sandbox approach was removed because independently generated worlds create stitch/seam and loading problems. The preferred next provider should redirect vanilla/mod worldgen boundary assumptions into the active window's long global-X range, so generated terrain is continuous and still uses original/mod generation passes.

## Next implementation milestones

1. Validate tModLoader API compatibility with the exact target stable version.
2. Add bestiary, kill count, and world-event sidecar persistence where those global states need chunk-aware behavior.
3. Add dirty chunk tracking instead of flushing every active chunk.
4. Add hooks for player boundary/camera behavior.
5. Add in-game debug overlay for global coordinates and loaded chunk range.
6. Implement redirected vanilla/mod worldgen passes for exposed active-window strips, avoiding separate temporary-world stitching.
7. Validate and harden multiplayer section streaming, late joins, and multiple players pushing opposite active-window edges.
8. Add dedicated save corruption recovery and chunk backup rotation.
