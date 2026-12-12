using System.Collections.Generic;
using System.Drawing;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private static readonly Point[] WallOutlineOffsets =
        {
            new(1, 0), new(-1, 0), new(0, 1), new(0, -1), new(1, 1), new(1, -1), new(-1, 1), new(-1, -1)
        };
        private static readonly byte[,] WallPhlebasVariants = { { 1, 3, 1 }, { 0, 2, 0 }, { 1, 1, 3 }, { 0, 0, 2 } };

        private void GenerateWallVariety(Point shimmerCenter, ushort crackedType)
        {
            const int capacity = 1000, shimmerRadius = 150;
            int remaining = (int)(300.0 * ((double)(_settings.Width * _settings.Height) / 5040000.0));
            HashSet<Point> shape = new();
            Queue<Point> pending = new();
            while (remaining > 0)
            {
                int x = _random.Next(2, _settings.Width - 2), y = _random.Next(_region._lastSurface, _settings.Height - 190);
                long dx = x - shimmerCenter.X, dy = y - shimmerCenter.Y;
                if (dx * dx + dy * dy < shimmerRadius * shimmerRadius) continue;
                TileSnapshot floor = Cell(x, y), entrance = Cell(x, y - 1);
                int wallBase;
                if (floor.TileType == 60) wallBase = 204;
                else if (floor.TileType != 1 || entrance.WallType != 0) continue;
                else if (_settings.Remix) wallBase = y > _region.Rock[^1] ? 196 : y > _region._holeLavaLine && _random.Next(2) == 0 ? 208 : 212;
                else wallBase = y < _region.Rock[^1] ? 196 : y >= _region._holeLavaLine ? 208 : 212;
                ushort wall = (ushort)(wallBase + _random.Next(4));
                if (!floor.HasTile || entrance.HasTile) continue;

                pending.Clear();
                shape.Clear();
                pending.Enqueue(new Point(x, y - 1));
                bool invalid = false;
                while (pending.Count > 0 && shape.Count < capacity && !invalid)
                {
                    Point p = pending.Dequeue();
                    TileSnapshot t = Cell(p.X, p.Y);
                    if (t.HasTile && !t.Inactive && t.TileType != crackedType && t.TileType is not (162 or 190 or 192 or 226) && SolidGenerationMaterial(t.TileType)) continue;
                    if (!shape.Add(p)) continue;
                    // 区域边界会截断搜索，跨界洞室不能按本区的封闭洞室铺墙。
                    if (_settings.ColumnMode == TerrainColumnMode.Continuous && (p.X == 1 || p.X == _settings.Width - 2))
                    {
                        invalid = true;
                        break;
                    }
                    foreach (Point offset in WallOutlineOffsets)
                    {
                        TileSnapshot near = Cell(p.X + offset.X, p.Y + offset.Y);
                        if (near.HasTile && near.TileType is 147 or 161 or 396 or 397 or 70 or 191) invalid = true;
                    }
                    if (p.X + 1 < _settings.Width - 1) pending.Enqueue(new Point(p.X + 1, p.Y));
                    if (p.X > 1) pending.Enqueue(new Point(p.X - 1, p.Y));
                    if (p.Y + 1 < _settings.Height - 1) pending.Enqueue(new Point(p.X, p.Y + 1));
                    if (p.Y > 1) pending.Enqueue(new Point(p.X, p.Y - 1));
                }
                if (invalid || shape.Count <= 50) continue;
                while (pending.Count > 0 && shape.Contains(pending.Peek())) pending.Dequeue();
                if (pending.Count > 0) continue;

                // FloodFill 以 y-1 为原点，OuterOutline 按 y 投影。重复的外缘写入也会重抽墙帧。
                foreach (Point p in shape)
                {
                    PlaceVarietyWall(new Point(p.X, p.Y + 1), wall);
                    foreach (Point offset in WallOutlineOffsets)
                    {
                        Point neighbor = new(p.X + offset.X, p.Y + offset.Y);
                        if (!shape.Contains(neighbor)) PlaceVarietyWall(new Point(neighbor.X, neighbor.Y + 1), wall);
                    }
                }
                remaining--;
            }
        }

        private void PlaceVarietyWall(Point p, ushort wall)
        {
            if (p.Y < _settings.Height && Cell(p.X, p.Y).WallType != 87)
            {
                Cell(p.X, p.Y, true).WallType = wall;
                FrameGenerationWall(p.X, p.Y);
                FrameGenerationWall(p.X + 1, p.Y);
                FrameGenerationWall(p.X - 1, p.Y);
                FrameGenerationWall(p.X, p.Y - 1);
                FrameGenerationWall(p.X, p.Y + 1);
            }
        }

        internal void FrameGenerationWall(int x, int y)
        {
            for (int col = x - 1; col <= x + 1; col++)
            {
                for (int row = y - 1; row <= y + 1; row++)
                {
                    if (col <= 0 || col >= _settings.Width - 1 || row <= 0 || row >= _settings.Height - 1) continue;
                    ref TileSnapshot t = ref Cell(col, row);
                    if (t.WallType == 0)
                    {
                        if (t.WallColor == 0 && !t.FullbrightWall && !t.InvisibleWall) continue;
                        Cell(col, row, true).WallColor = 0;
                        t.FullbrightWall = t.InvisibleWall = false;
                        continue;
                    }
                    int mask = (Connects(col, row - 1) ? 1 : 0) | (Connects(col - 1, row) ? 2 : 0) |
                        (Connects(col + 1, row) ? 4 : 0) | (Connects(col, row + 1) ? 8 : 0);
                    int variant = t.WallFrameBits & 3;
                    if (t.WallType is 146 or 147 or 167 or 179) variant = WallPhlebasVariants[row % 4, col % 3];
                    else if (t.WallType is 185 or 224 or 274 or (>= 323 and <= 330)) variant = (col & 1) + 2 * (row & 1);
                    else if (col == x && row == y)
                    {
                        variant = _random.Next(3);
                        if (t.WallType == 21 && _random.Next(2) == 0) variant = 2;
                    }
                    ushort bits = JungleField.DesertWallFrame(mask, col, row, variant);
                    if (t.WallFrameBits != bits) Cell(col, row, true).WallFrameBits = bits;
                }
            }

            bool Connects(int col, int row)
            {
                ref TileSnapshot near = ref Cell(col, row);
                return !near.InvisibleWall && (near.WallType != 0 || near.HasTile && near.TileType == 54);
            }
        }
    }
}
