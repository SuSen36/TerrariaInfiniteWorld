using System.Collections.Generic;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal (int Count, int Limit)? GrassWallCount { get; private set; }

    private sealed partial class BatchField
    {
        private const int DirtCountLimit = 3500;
        private const int WallSpreadLimit = 5000;
        private static readonly (int X, int Y)[] DirtLinks =
        {
            (-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (-1, 1), (1, -1), (1, 1), (-2, 0), (2, 0)
        };

        private bool DecorationSolid(int x, int y)
        {
            TileSnapshot tile = Cell(x, y);
            return DecorationMaterialSolid(tile.TileType) && tile.HasTile && !tile.Inactive && !tile.HalfBlock && tile.Slope == 0;
        }

        private void GenerateGrassWall(int previousCount)
        {
            int count = previousCount;
            for (int x = 50; x < _settings.Width - 50; x++)
            for (int y = 0; y < _region._worldSurface - 10; y++)
            {
                if (_random.Next(4) != 0) continue;
                TileSnapshot tile = Cell(x, y);
                if (!tile.HasTile || tile.TileType != 2 || tile.WallType is not (2 or 63)) continue;
                bool exposed = false;
                int startX = -1, startY = -1;
                for (int col = x - 1; col <= x + 1; col++)
                for (int row = y - 1; row <= y + 1; row++)
                {
                    ushort wall = Cell(col, row).WallType;
                    if (wall == 0 && !DecorationSolid(col, row)) exposed = true;
                    if (wall is not (2 or 15) || DecorationSolid(col, row)) continue;
                    startX = col;
                    startY = row;
                }
                if (!exposed || startX < 0) continue;
                count = CountGrassWallDirt(startX, startY);
                if (count < DirtCountLimit)
                {
                    ushort wall = (ushort)(_settings.DontStarve && _random.Next(3) != 0 ? 62 : 63);
                    SpreadGrassWall((startX, startY), wall);
                }
            }
            for (int x = 5; x < _settings.Width - 5; x++)
            for (int y = 10; y < _region._worldSurface - 1; y++)
            {
                if (Cell(x, y).WallType == 63 && _random.Next(10) == 0) Cell(x, y, true).WallType = 65;
                if (!Cell(x, y).HasTile || Cell(x, y).TileType != 0) continue;
                bool grassy = false;
                for (int col = x - 1; col <= x + 1 && !grassy; col++)
                for (int row = y - 1; row <= y + 1; row++)
                    if (Cell(col, row).WallType is 63 or 65) { grassy = true; break; }
                if (grassy) SpreadGrass(x, y, 0, 2);
            }
            _region.GrassWallCount = (count, DirtCountLimit);
        }

        private int CountGrassWallDirt(int x, int y)
        {
            Stack<(int X, int Y)> pending = new();
            HashSet<(int, int)> visited = new();
            pending.Push((x, y));
            int count = 0;
            while (pending.Count > 0 && count < DirtCountLimit)
            {
                (int col, int row) = pending.Pop();
                if (col <= 1 || col >= _settings.Width - 1 || row <= 1 || row >= _settings.Height - 1) { count = DirtCountLimit; break; }
                if (!visited.Add((col, row))) continue;
                TileSnapshot tile = Cell(col, row);
                if (tile.HasTile && tile.TileType is 147 or 161 || tile.WallType is 244 or 83 or 3 or 187 or 216) { count = DirtCountLimit; break; }
                if (DecorationSolid(col, row) || tile.WallType is not (2 or 59)) continue;
                count++;
                for (int index = DirtLinks.Length - 1; index >= 0; index--)
                    pending.Push((col + DirtLinks[index].X, row + DirtLinks[index].Y));
            }
            return count;
        }

        private void SpreadGrassWall((int X, int Y) start, ushort wall)
        {
            bool stopsAtAir = _settings.DecorationRules.WallSpreadStopsAtAir[wall];
            Queue<(int X, int Y)> pending = new();
            HashSet<(int, int)> visited = new();
            pending.Enqueue(start);
            int count = 0;
            while (pending.TryDequeue(out (int X, int Y) next))
            {
                (int x, int y) = next;
                if (x < 1 || x >= _settings.Width - 1 || y < 1 || y >= _settings.Height - 1 || !visited.Add(next)) continue;
                TileSnapshot tile = Cell(x, y);
                if (tile.WallType == wall || _settings.DecorationRules.ProtectedWalls[tile.WallType]) continue;
                if (!DecorationSolid(x, y))
                {
                    if (stopsAtAir && tile.WallType == 0 || ++count >= WallSpreadLimit) continue;
                    for (int i = 0; i < (stopsAtAir ? DirtLinks.Length : 4); i++)
                        pending.Enqueue((x + DirtLinks[i].X, y + DirtLinks[i].Y));
                }
                Cell(x, y, true).WallType = wall;
            }
        }
    }
}
