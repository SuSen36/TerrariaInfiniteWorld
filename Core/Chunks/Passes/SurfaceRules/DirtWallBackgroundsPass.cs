using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>按区域列的随机游走深度铺设地表背景墙。</summary>
public sealed class DirtWallBackgroundsPass : ChunkGenPass
{
    internal const int MaxDirtWallDepth = 10;
    private const int DirtWallCachedColumns = 3;

    public DirtWallBackgroundsPass()
        : base("Dirt Wall Backgrounds", 0.9f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.VanillaSequential)
    {
    }

    internal static byte[] BuildDepths(int width, int seed)
    {
        byte[] depths = new byte[width];
        Random random = new(seed);
        int depth = 0;
        for (int column = 1; column < width - 1; column++)
        {
            depth = Math.Clamp(depth + random.Next(-1, 2), 0, MaxDirtWallDepth);
            depths[column] = (byte)depth;
        }
        return depths;
    }

    public override void Apply(ChunkGenContext ctx)
    {
        int columnStart = ctx.RegionStartX;
        int width = ctx.Region.Settings.Width;
        int surface = ctx.Region.WorldLayers.Surface;
        int rowEnd = Math.Min(ctx.ChunkStartY + ctx.Geometry.Height, surface + MaxDirtWallDepth);
        if (rowEnd > Math.Max(ctx.ChunkStartY, 0))
        {
            RegionalTerrain.SurfaceTileReader neighbors = new(ctx.Region, includeMountains: true);
            byte[] depths = ctx.Region.DirtWallDepths.Value;
            int first = Math.Max(1, columnStart);
            int end = Math.Min(width - 1, columnStart + ctx.Geometry.Width);
            TileSnapshot[] tiles = ctx.Chunk.GenerationTiles;
            int stride = ctx.Chunk.Width;
            // 本次调用只改墙，active 可在相邻三列间复用；每次 Apply 都重新读取输入。
            int cachedRows = rowEnd;
            byte[] activeColumns = new byte[DirtWallCachedColumns * cachedRows];
            Func<int, int, bool> active = IsActive;
            for (int column = first; column < end; column++)
            {
                Array.Clear(activeColumns, ((column + 1) % DirtWallCachedColumns) * cachedRows, cachedRows);
                int limit = Math.Min(rowEnd, surface + depths[column] + 1);
                int x = column - columnStart;
                int firstWall = limit;
                for (int row = 1; row < limit; row++)
                {
                    if (!HasDirtWallRoof((column, row), active)) continue;
                    firstWall = row;
                    break;
                }

                // 上方区块的真实前序只有泥、石、沙；遇到空气时延用上一实块的墙种。
                ushort wall = WallID.DirtUnsafe;
                for (int row = Math.Max(ctx.ChunkStartY, firstWall); row < limit; row++)
                {
                    int y = ctx.LocalY(row);
                    ref TileSnapshot tile = ref tiles[y * stride + x];
                    if (tile.HasTile) wall = tile.TileType == TileID.SnowBlock ? WallID.SnowWallUnsafe : WallID.DirtUnsafe;
                    if (tile.WallType == WallID.JungleUnsafe || tile.WallType == wall) continue;
                    tile.WallType = wall;
                    ctx.Chunk.Dirty = true;
                }
            }

            bool IsActive(int sample, int row)
            {
                int index = (sample % DirtWallCachedColumns) * cachedRows + row;
                byte state = activeColumns[index];
                if (state == 0)
                {
                    int x = sample - columnStart;
                    int y = ctx.LocalY(row);
                    bool occupied = (uint)x < (uint)ctx.Geometry.Width && (uint)y < (uint)ctx.Geometry.Height
                        ? tiles[y * stride + x].HasTile
                        : neighbors.Read(sample, row).Active;
                    state = occupied ? (byte)2 : (byte)1;
                    activeColumns[index] = state;
                }
                return state == 2;
            }
        }
    }

    internal static bool HasDirtWallRoof((int X, int Y) tile, Func<int, int, bool> active)
    {
        (int x, int y) = tile;
        return active(x, y) && active(x, y - 1) &&
            active(x - 1, y) && active(x - 1, y - 1) &&
            active(x + 1, y) && active(x + 1, y - 1);
    }
}
