using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private const int MaxDirtWallDepth = 10;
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
            for (int column = first; column < end; column++)
            {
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
                    TileSnapshot tile = ctx.Chunk[x, y];
                    if (tile.HasTile) wall = tile.TileType == TileID.SnowBlock ? WallID.SnowWallUnsafe : WallID.DirtUnsafe;
                    if (tile.WallType == WallID.JungleUnsafe || tile.WallType == wall) continue;
                    tile.WallType = wall;
                    ctx.Chunk[x, y] = tile;
                }
            }

            bool HasActiveTriplet(int column, int row)
            {
                bool active = true;
                int y = ctx.LocalY(row);
                for (int sample = column - 1; sample <= column + 1 && active; sample++)
                {
                    int x = sample - columnStart;
                    active = (uint)x < (uint)ctx.Geometry.Width && (uint)y < (uint)ctx.Geometry.Height
                        ? ctx.Chunk[x, y].HasTile
                        : neighbors.Read(sample, row).Active;
                }
                return active;
            }
        }
    }
}
