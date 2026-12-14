using System.Collections.Generic;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void GenerateWoodTreeWalls()
        {
            // 地牢入口树和生命树都可能留下191，包括已变为空气的格。按母本列优先顺序观察前一个墙写入。
            SortedSet<(int X, int Y)> candidates = new();
            for (int i = _region._publishedLayers - 1; i >= 0; i--)
            {
                PassLayer field = _region._batch[i]!;
                if (field._version == ChunkGenerator.RegionalShiniesVersion) continue;
                foreach ((ChunkCoord owner, (int Index, TileSnapshot Tile)[] changes) in field.Changes)
                {
                    int left = checked((int)_geometry.GetChunkStartX(owner)), top = _geometry.GetChunkStartY(owner);
                    foreach ((int index, TileSnapshot tile) in changes)
                    {
                        if (tile.TileType != 191) continue;
                        int x = left + index / _geometry.Height, y = top + index % _geometry.Height;
                        candidates.Add((x, y));
                        candidates.Add((x - 1, y));
                        candidates.Add((x + 1, y));
                        candidates.Add((x, y - 1));
                        candidates.Add((x, y + 1));
                    }
                }
            }
            foreach ((int x, int y) in candidates)
            {
                if (x < 25 || x >= _settings.Width - 25 || y < 25 || y >= _region._worldSurface) continue;
                TileSnapshot center = Cell(x, y);
                if (center.TileType != 191 && Cell(x - 1, y).TileType != 191 && Cell(x + 1, y).TileType != 191
                    && Cell(x, y - 1).TileType != 191 && Cell(x, y + 1).TileType != 191) continue;
                bool enclosed = true;
                for (int col = x - 1; col <= x + 1; col += 2)
                    for (int row = y - 1; row <= y + 1; row += 2)
                    {
                        TileSnapshot tile = Cell(col, row);
                        enclosed &= tile.TileType == 191 || tile.WallType == 244;
                    }
                if (enclosed && center.WallType != 244) Cell(x, y, true).WallType = 244;
            }
        }
    }
}
