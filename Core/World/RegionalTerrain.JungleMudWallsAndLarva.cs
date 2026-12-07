using System;
using System.Collections.Generic;
using System.Drawing;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void GenerateJungleMudWalls()
        {
            SuffixCandidates suffix = _region._suffixCandidates!;
            int min = 0, max = 0, end = _region._worldSurface + 20;
            bool foundLeft = false;
            long origin = _geometry.GetChunkStartX(new ChunkCoord(_firstChunk, 0));
            foreach ((long globalX, ulong[]?[] groups) in suffix.Columns)
            {
                int x = ChunkGeometry.FloorMod(globalX, _settings.Width);
                if (x < 5 || x > _settings.Width - 5) continue;
                foreach (int y in SuffixCandidates.Rows(groups[1]))
                {
                    if (y >= end) break;
                    if (Cell(x, y) is not { HasTile: true, TileType: 60 }) continue;
                    if (!foundLeft && x < _settings.Width - 5) { min = x; foundLeft = true; }
                    if (x > 5) max = x;
                    break;
                }
            }
            _region.InitialLateJungleBounds = (checked(origin + min), checked(origin + max));
            for (int x = min; x <= max; x++)
            {
                if (x >= min + 3 && x <= max - 3)
                {
                    if (suffix.Columns.TryGetValue(checked(origin + x), out ulong[]?[]? groups))
                        foreach (int y in SuffixCandidates.Rows(groups[7])) Cell(x, y, true).WallType = 15;
                    continue;
                }
                // 边缘即使没有可写的墙也逐行消耗两次条件随机。
                for (int y = 0; y < end; y++)
                {
                    if ((x < min + 2 || x > max - 2) && _random.Next(2) == 0) continue;
                    if (_random.Next(3) != 0 && Cell(x, y).WallType is 2 or 59) Cell(x, y, true).WallType = 15;
                }
            }
        }

        private void GenerateLarva()
        {
            foreach (GlobalTilePosition position in _region.HiveLarvae)
            {
                int x = ChunkGeometry.FloorMod(position.X, _settings.Width), y = position.Y;
                bool supported = true;
                for (int col = x - 1; col <= x + 1; col++)
                {
                    for (int row = y - 2; row <= y; row++) Cell(col, row, true).HasTile = false;
                    ref TileSnapshot ground = ref Cell(col, y + 1, true);
                    ground.HasTile = true;
                    ground.TileType = 225;
                    ground.Slope = 0;
                    ground.HalfBlock = false;
                    supported &= !ground.Inactive;
                }
                if (!PreparePlantPlacement((x, y), 231)) continue;
                if (supported)
                {
                    for (int col = x - 1; col <= x + 1; col++)
                    for (int row = y - 2; row <= y; row++)
                    {
                        ref TileSnapshot part = ref Cell(col, row, true);
                        part.HasTile = true;
                        part.TileType = 231;
                        part.FrameX = (short)((col - x + 1) * 18);
                        part.FrameY = (short)((row - y + 2) * 18);
                    }
                }
                FrameDecorationSquare(x, y);
                if (Cell(x, y).HasTile) FrameDecorationSquare(x, y);
            }
        }
    }
}
