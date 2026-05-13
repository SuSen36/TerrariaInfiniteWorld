# Development plan

## M0/M1/M2 implemented in this first pass

- tModLoader mod skeleton.
- Chunk model for deterministic chunk coordinates.
- 200x150 chunk geometry aligned with Terraria sections.
- Binary chunk serializer with atomic file writes.
- Sidecar chunk store grouped by 32x32 chunk regions.
- Deterministic terrain generator with continuous value-noise surface, dirt/stone layering, and repeatable sand/hardened sand/sandstone beach biomes.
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
- The terrain generator is still a simplified vanilla-style model; it does not yet reproduce every vanilla pass, structure, or biome.

## Next implementation milestones

1. Validate tModLoader API compatibility with the exact target stable version.
2. Add tile entity, chest, sign, and map sidecar persistence.
3. Add dirty chunk tracking instead of flushing every active chunk.
4. Add hooks for player boundary/camera behavior.
5. Add in-game debug overlay for global coordinates and loaded chunk range.
6. Expand deterministic vanilla-style biome and structure generation.
7. Add dedicated save corruption recovery and chunk backup rotation.
