# Development plan

## Implemented foundation

- tModLoader mod skeleton.
- Chunk model for deterministic chunk coordinates.
- 200x150 chunk geometry aligned with Terraria sections.
- Binary chunk serializer with atomic file writes.
- Sidecar chunk store grouped by 32x32 chunk regions.
- Vanilla world-template generator that reuses captured vanilla tiles for newly streamed regions instead of hand-rolling terrain rules.
- `ModSystem` integration that:
  - stores `originX` in tModLoader world data,
  - slices the active world into chunk files,
  - reloads saved/generated chunks into the active window,
  - attempts single-player horizontal recentering.
- Standard tModLoader ModSources layout with no separate test module.

## Known limitations

- This is not yet a fully playable infinite-world release.
- Multiplayer is intentionally not supported.
- Chest, sign, tile entity, wiring machine state, map exploration, liquids-in-flight, and NPC persistence need dedicated serialization passes.
- The recenter implementation is intentionally simple and must be tested inside tModLoader before release.
- New regions currently repeat captured vanilla world segments rather than invoking the whole vanilla `WorldGen.GenerateWorld` pipeline per chunk. A future segment provider should run vanilla worldgen in an isolated buffer and remap edge-only biomes like beaches into ordinary reusable segment biomes.

## Next implementation milestones

1. Validate tModLoader API compatibility with the exact target stable version.
2. Add tile entity, chest, sign, and map sidecar persistence.
3. Add dirty chunk tracking instead of flushing every active chunk.
4. Add hooks for player boundary/camera behavior.
5. Add in-game debug overlay for global coordinates and loaded chunk range.
6. Build an isolated vanilla segment provider for reusable worldgen segments and ordinary beach biome remapping.
7. Add dedicated save corruption recovery and chunk backup rotation.
