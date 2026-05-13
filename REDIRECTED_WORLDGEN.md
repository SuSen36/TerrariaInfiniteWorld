# Redirected vanilla/mod worldgen plan

## Goal

Generate new horizontal terrain from the same vanilla and mod world-generation passes that normally fill a Terraria world, while keeping the infinite-world active window continuous. This replaces the temporary-world sandbox idea, which made each segment independent and therefore created loading and seam problems.

## Direction

1. Keep the fixed-size active window and `long` global X coordinate.
2. Treat every unloaded strip entering the active window as a redirected generation range.
3. Run vanilla and mod generation code against the normal `Main.tile` buffer, but expose redirected coordinates:
   - local `Main.tile[x, y]` writes stay inside the active window,
   - global X metadata tracks `windowOriginX + x`,
   - edge checks that assume `x < 250` or `x > Main.maxTilesX - 250` are redirected to biome decisions for the current global range instead of hard world borders.
4. Keep mod compatibility by preserving tModLoader's `ModifyWorldGenTasks` pipeline instead of reimplementing terrain rules.
5. Persist generated strips to the sidecar chunk store before the window moves.

## Implementation sketch

- Add a redirected provider that works on exposed strips, not independent worlds.
- Add a small generation context containing origin X, requested chunk range, and biome-boundary policy.
- Wrap selected generation passes with a guard that limits destructive writes to the requested strip plus overlap.
- Convert the beach/ocean special case from "left/right world edge" into a normal biome-range decision driven by global X.
- Preserve the existing `OriginalWorldSegmentProvider` as fallback until redirected passes are proven stable.

## First implemented step

- `GlobalRange` models the exposed global-X range that needs generation.
- `RedirectedWorldgenContext` carries active-window origin, dimensions, overlap, seed, and local/global X conversion helpers.
- `IRedirectedWorldgenProvider` is wired into `InfiniteWorldSystem.Recenter` before the window origin moves.
- `RedirectedWorldgenProvider` currently exposes the safe entry point and pass planner only; chunk restoration still falls back to `OriginalWorldSegmentProvider` until pass-by-pass redirected tile writing is implemented.
- `RedirectedWorldgenPassPlanner` lists the initial vanilla passes that are candidates for strip-safe redirected generation.

## Risks

- Vanilla `WorldGen` is not fully coordinate-pure; many passes read global `Main.maxTilesX`, `GenVars`, structures, and random state.
- Some mod passes may directly assume finite world edges. They should still run, but may need compatibility shims when they read edge-only constants.
- This should be developed pass-by-pass, starting with surface terrain and caves before structures/chests/tile entities.
