# Development plan

## Implemented foundation

- tModLoader mod skeleton.
- Chunk model for deterministic chunk coordinates.
- 200x150 chunk geometry aligned with Terraria sections.
- Binary chunk serializer with atomic file writes.
- Sidecar chunk store grouped by 32x32 chunk regions.
- Chunk sidecar data for vanilla-style persistent world objects: chest inventories/names, sign text, and tile entities. Item and tile-entity payloads are stored through tModLoader `ItemIO`/`SaveData` tags so modded data is preserved without per-mod hardcoding.
- Vanilla segment generator architecture with safe core width, overlap margins, provider caching, and adjacent-segment prefetch hooks.
- `ModSystem` integration that:
  - stores `originX` in tModLoader world data,
  - slices the active world into chunk files,
  - reloads saved/generated chunks into the active window,
  - attempts single-player horizontal recentering.
- Standard tModLoader ModSources layout with no separate test module.

## Known limitations

- This is not yet a fully playable infinite-world release.
- Multiplayer is intentionally not supported.
- Map exploration, liquids-in-flight, weighted pressure plates, bestiary/world-event state outside the active window, and NPC persistence need dedicated serialization passes.
- Modded per-tile data from tModLoader `TileIO` still needs a chunk-local integration pass once redirected generation starts placing modded tiles outside the initial active window.
- The recenter implementation is intentionally simple and must be tested inside tModLoader before release.
- The current provider is a compatibility bridge that reads from captured original-world chunks. The temporary-world sandbox approach was removed because independently generated worlds create stitch/seam and loading problems. The preferred next provider should redirect vanilla/mod worldgen boundary assumptions into the active window's long global-X range, so generated terrain is continuous and still uses original/mod generation passes.

## Next implementation milestones

1. Validate tModLoader API compatibility with the exact target stable version.
2. Add map, liquid-update, weighted-pressure-plate, and NPC sidecar persistence.
3. Add dirty chunk tracking instead of flushing every active chunk.
4. Add hooks for player boundary/camera behavior.
5. Add in-game debug overlay for global coordinates and loaded chunk range.
6. Implement redirected vanilla/mod worldgen passes for exposed active-window strips, avoiding separate temporary-world stitching.
7. Add dedicated save corruption recovery and chunk backup rotation.
