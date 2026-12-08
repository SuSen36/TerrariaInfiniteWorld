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
            byte[] activeColumns = new byte[DirtWallCachedColumns * rowEnd];
            for (int column = first; column < end; column++)
            {
                Array.Clear(activeColumns, ((column + 1) % DirtWallCachedColumns) * rowEnd, rowEnd);
                int limit = Math.Min(rowEnd, _worldSurface + depths[column] + 1);
                int x = column - columnStart;
                int firstWall = limit;
                bool previousTriplet = false;
                for (int row = 0; row < limit; row++)
                {
                    bool triplet = HasActiveTriplet(column, row);
                    // 连续两行各三格 active 时，第二行就是母本首次写墙的行。
                    if (previousTriplet && triplet)
                    {
                        firstWall = row;
                        break;
                    }
                    previousTriplet = triplet;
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

            bool HasActiveTriplet(int column, int row)
            {
                bool active = true;
                int y = ctx.LocalY(row);
                for (int sample = column - 1; sample <= column + 1 && active; sample++)
                {
                    int index = (sample % DirtWallCachedColumns) * rowEnd + row;
                    byte state = activeColumns[index];
                    if (state == 0)
                    {
                        int x = sample - columnStart;
                        active = (uint)x < (uint)ctx.Geometry.Width && (uint)y < (uint)ctx.Geometry.Height
                            ? tiles[y * stride + x].HasTile
                            : neighbors.Read(sample, row).Active;
                        activeColumns[index] = active ? (byte)2 : (byte)1;
                    }
                    else
                    {
                        active = state == 2;
                    }
                }
                return active;
            }
        }
    }
}
