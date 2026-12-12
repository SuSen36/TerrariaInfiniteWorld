using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private const int MaxDirtWallDepth = 10;
    private const int DirtWallCachedColumns = 3;
    private readonly Lazy<byte[]> _dirtWallDepths;

    private byte[] BuildDirtWallDepths()
    {
        byte[] depths = new byte[Settings.Width];
        Random random = new(_regionSeed);
        int depth = 0;
        for (int column = 1; column < Settings.Width - 1; column++)
        {
            depth = Math.Clamp(depth + random.Next(-1, 2), 0, MaxDirtWallDepth);
            depths[column] = (byte)depth;
        }
        return depths;
    }

    internal void ApplyDirtWallBackgrounds(ChunkGenContext ctx)
    {
        int columnStart = ChunkGeometry.FloorMod(ctx.ChunkStartX, Settings.Width);
        int rowEnd = Math.Min(ctx.ChunkStartY + ctx.Geometry.Height, _worldSurface + MaxDirtWallDepth);
        if (rowEnd > Math.Max(ctx.ChunkStartY, 0))
        {
            SurfaceTileReader neighbors = new(this, includeMountains: true);
            byte[] depths = _dirtWallDepths.Value;
            int first = Math.Max(1, columnStart);
            int end = Math.Min(Settings.Width - 1, columnStart + ctx.Geometry.Width);
            TileSnapshot[] tiles = ctx.Chunk.GenerationTiles;
            int stride = ctx.Chunk.Width;
            // 本次调用只改墙，active 可在相邻三列间复用；每次 Apply 都重新读取输入。
            int cachedRows = rowEnd + 1;
            byte[] activeColumns = new byte[DirtWallCachedColumns * cachedRows];
            Func<int, int, bool> active = IsActive;
            for (int column = first; column < end; column++)
            {
                Array.Clear(activeColumns, ((column + 1) % DirtWallCachedColumns) * cachedRows, cachedRows);
                int limit = Math.Min(rowEnd, _worldSurface + depths[column] + 1);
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

    private bool HasDirtWallRoof((int X, int Y) tile, Func<int, int, bool> active)
    {
        (int x, int y) = tile;
        bool roof = false;
        if (active(x, y) && active(x, y - 1))
        {
            bool left = Aligned(x - 1);
            bool right = Aligned(x + 1);
            roof = left && right;
            // 连续世界的隧道顶可能逐列错一格。只在中列下方为空、且两侧各有相接的两层顶时补墙。
            if (!roof && Settings.ColumnMode == TerrainColumnMode.Continuous && y >= 2 && !active(x, y + 1))
                roof = (left || Staggered(x - 1)) && (right || Staggered(x + 1));
        }
        return roof;

        bool Aligned(int column) => active(column, y) && active(column, y - 1);
        bool Staggered(int column) => (active(column, y - 1) && active(column, y - 2)) ||
            (active(column, y) && active(column, y + 1));
    }
}
