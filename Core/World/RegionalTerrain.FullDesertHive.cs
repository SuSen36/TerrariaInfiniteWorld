using System;
using System.Collections.Generic;
using System.Drawing;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal sealed partial class DesertField
    {
        internal Rectangle HiveBounds { get; private set; }

        private List<(double X, double Y)[]> BuildClusters()
        {
            int rx = _columns / 2 - 1, ry = _clusterRows / 2 - 1;
            bool[,] occupied = new bool[_columns, _clusterRows];
            for (int y = 0; y <= ry * 2; y++)
            {
                double t = (double)rx / ry * (y - ry);
                int radius = Math.Min(rx, (int)Math.Sqrt((rx + 1) * (rx + 1) - t * t));
                for (int x = rx - radius; x <= rx + radius; x++) occupied[x, y] = _random.Next(2) == 0;
            }
            List<List<Point>> groups = new();
            int[,] indices = new int[_columns, _clusterRows];
            for (int x = 0; x < _columns; x++)
            {
                for (int y = 0; y < _clusterRows; y++)
                {
                    indices[x, y] = -1;
                    if (!occupied[x, y] || _random.Next(2) != 0) continue;
                    List<Point> group = new();
                    Search(x, y, 2, group);
                    if (group.Count > 2) groups.Add(group);
                }
            }
            for (int i = 0; i < groups.Count; i++)
                foreach (Point p in groups[i]) indices[p.X, p.Y] = i;
            foreach (List<Point> group in groups)
            {
                foreach (Point p in group)
                {
                    int id = indices[p.X, p.Y];
                    if (id == -1) break;
                    if (p.X > 0) Claim(p.X - 1, p.Y, id);
                    if (p.X + 1 < _columns) Claim(p.X + 1, p.Y, id);
                    if (p.Y > 0) Claim(p.X, p.Y - 1, id);
                    if (p.Y + 1 < _clusterRows) Claim(p.X, p.Y + 1, id);
                }
            }
            foreach (List<Point> group in groups) group.Clear();
            for (int x = 0; x < _columns; x++)
                for (int y = 0; y < _clusterRows; y++)
                    if (indices[x, y] >= 0) groups[indices[x, y]].Add(new Point(x, y));
            List<(double X, double Y)[]> clusters = new();
            foreach (List<Point> group in groups)
            {
                if (group.Count < 4) continue;
                (double, double)[] cluster = new (double, double)[group.Count];
                for (int i = 0; i < group.Count; i++)
                    cluster[i] = (group[i].X + (_random.NextDouble() - 0.5) * 0.5, group[i].Y + (_random.NextDouble() - 0.5) * 0.5);
                clusters.Add(cluster);
            }
            return clusters;

            void Search(int x, int y, int depth, List<Point> cells)
            {
                cells.Add(new Point(x, y));
                occupied[x, y] = false;
                if (depth > 0)
                {
                    if (x > 0 && occupied[x - 1, y]) Search(x - 1, y, depth - 1, cells);
                    if (x + 1 < _columns && occupied[x + 1, y]) Search(x + 1, y, depth - 1, cells);
                    if (y > 0 && occupied[x, y - 1]) Search(x, y - 1, depth - 1, cells);
                    if (y + 1 < _clusterRows && occupied[x, y + 1]) Search(x, y + 1, depth - 1, cells);
                }
            }
            void Claim(int x, int y, int id)
            {
                int old = indices[x, y];
                if (old >= 0 && old != id)
                {
                    int owner = _random.Next(2) == 0 ? -1 : id;
                    foreach (Point p in groups[old]) indices[p.X, p.Y] = owner;
                }
            }
        }

        private void PlaceClusters()
        {
            List<(double X, double Y)[]> clusters = BuildClusters();
            Rectangle area = Rectangle.Inflate(Hive, HiveMargin, HiveMargin);
            ulong fast = unchecked((ulong)_fileSeed) ^ FastSeed(57005);
            // 行候选保留原簇顺序；横向距离仅随列变化，不能改变逐点求和顺序。
            int[][] rowCandidates = new int[area.Height][];
            List<int> candidates = new();
            for (int row = 0; row < area.Height; row++)
            {
                double gy = (area.Top + row - Hive.Y - 1.0) / Hive.Height * _clusterRows;
                candidates.Clear();
                for (int i = 0; i < clusters.Count; i++)
                    if (Math.Abs(clusters[i][0].Y - gy) <= 10.0) candidates.Add(i);
                rowCandidates[row] = candidates.ToArray();
            }
            double[][] horizontalSquares = new double[clusters.Count][];
            bool[] active = new bool[clusters.Count];
            for (int i = 0; i < clusters.Count; i++) horizontalSquares[i] = new double[clusters[i].Length];
            List<Point> smooth = new();
            int left = _settings.Width, right = 0, high = _settings.Height, low = 0;
            for (int x = area.Left; x < area.Right; x++)
            {
                int dx = x - Hive.X;
                double gx = (dx - 2.0) / Hive.Width * _columns;
                for (int i = 0; i < clusters.Count; i++)
                {
                    (double X, double Y)[] cluster = clusters[i];
                    active[i] = Math.Abs(cluster[0].X - gx) <= 10.0;
                    if (!active[i]) continue;
                    double[] squares = horizontalSquares[i];
                    for (int point = 0; point < cluster.Length; point++)
                    {
                        double delta = cluster[point].X - gx;
                        squares[point] = delta * delta;
                    }
                }
                for (int y = area.Top; y < area.Bottom; y++)
                {
                    if (x < 1 || x >= _settings.Width - 1 || y < 1 || y >= _settings.Height - 1) continue;
                    int bits, roll;
                    do { fast = FastSeed(fast); bits = (int)(fast >> 17); roll = bits % 3; } while (unchecked(bits - roll + 2) < 0);
                    ushort sand = roll == 0 ? (ushort)397 : (ushort)53;
                    int dy = y - Hive.Y, strongest = -1;
                    double gy = (dy - 1.0) / Hive.Height * _clusterRows, first = 0, second = 0;
                    foreach (int i in rowCandidates[y - area.Top])
                    {
                        if (!active[i]) continue;
                        (double X, double Y)[] cluster = clusters[i];
                        double[] squares = horizontalSquares[i];
                        double sum = 0;
                        for (int point = 0; point < cluster.Length; point++)
                        {
                            double delta = cluster[point].Y - gy;
                            sum += 1.0 / (squares[point] + delta * delta);
                        }
                        if (sum > first) { second = first; first = sum; strongest = i; }
                        else if (sum > second) second = sum;
                    }
                    double total = first + second;
                    double nx = (dx - 2.0) / Hive.Width * 2 - 1, ny = (dy - 1.0) / Hive.Height * 2 - 1;
                    bool fringe = Math.Sqrt(nx * nx + ny * ny) >= 0.8;
                    if (total <= 0.25 && fringe) continue;
                    left = Math.Min(left, x); right = Math.Max(right, x);
                    high = Math.Min(high, y); low = Math.Max(low, y);
                    if (total <= 0.7 && fringe)
                    {
                        ulong modifier = unchecked((ulong)(dx + 2654435769u + ((long)dy << 6)) + ((ulong)dy >> 2));
                        int draw = unchecked((int)(FastSeed(fast ^ FastSeed(modifier)) >> 16));
                        if ((float)draw * 4.656613E-10f >= (total - 0.25) / 0.45) continue;
                    }
                    ref TileSnapshot tile = ref Cell(x, y, true);
                    byte liquid = tile.LiquidAmount;
                    bool dry = !_settings.Remix || y <= _region._rockLayer + _random.Next(-1, 2);
                    if (total > 3.5)
                    {
                        tile = default;
                        if (dry) { tile.WallType = 187; if (strongest % 15 == 2) { tile.HasTile = true; tile.TileType = 404; } }
                        smooth.Add(new Point(x,y));
                    }
                    else
                    {
                        bool sandstone = total > 1.8;
                        bool unsafeWall = sandstone || fringe && total <= 0.7;
                        if (dry) tile.WallType = unsafeWall ? (ushort)187 : (ushort)216;
                        if (unsafeWall && y < _region._worldSurface || !unsafeWall && dry) tile.LiquidAmount = 0;
                        else if (unsafeWall && !_settings.Remix) tile.LiquidType = (ushort)LiquidID.Lava;
                        if (!fringe || tile.HasTile)
                        {
                            tile = new TileSnapshot { HasTile = true, TileType = sandstone ? (ushort)396 : sand, WallType = tile.WallType };
                            smooth.Add(new Point(x, y));
                        }
                    }
                    if (_settings.Remix) tile.LiquidAmount = liquid;
                }
            }
            HiveBounds = Rectangle.FromLTRB(left, high, right + 1, low + 1);
            foreach (Point p in smooth) Smooth(p.X, p.Y);
            for (int x = area.Left; x < area.Right; x++)
            {
                for (int y = Math.Max(1, area.Top); y < Math.Min(area.Bottom, _settings.Height - 2); y++)
                {
                    if (Cell(x,y).TileType == 53 && (!Solid(x, y + 1) || !Solid(x, y + 2))) Cell(x, y, true).TileType = 397;
                }
            }
        }

        private bool Solid(int x, int y)
        {
            ref TileSnapshot tile = ref Cell(x, y);
            return tile.HasTile && tile.TileType is not (484 or 485 or 165 or 187) && !tile.HalfBlock && tile.Slope == 0;
        }

        private void Smooth(int x, int y)
        {
            ref TileSnapshot tile = ref Cell(x, y);
            if (tile.HasTile && tile.TileType is not (484 or 485 or 165 or 187))
            {
                int mask = (Cell(x, y - 1).HasTile ? 8 : 0) | (Cell(x, y + 1).HasTile ? 4 : 0) |
                    (Cell(x - 1, y).HasTile ? 2 : 0) | (Cell(x + 1, y).HasTile ? 1 : 0);
                ref TileSnapshot changed = ref Cell(x, y, true);
                changed.HalfBlock = mask == 4;
                changed.Slope = mask switch { 10 => 3, 9 => 4, 6 => 1, 5 => 2, _ => 0 };
            }
        }
    }
}
