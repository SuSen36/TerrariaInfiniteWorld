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
        private static readonly Point[] OutlineSteps = { new(1,0), new(-1,0), new(0,1), new(0,-1), new(1,1), new(1,-1), new(-1,1), new(-1,-1) };

        private void PlaceEntrance()
        {
            if (!_settings.Anniversary && _random.NextDouble() <= _settings.DesertEntranceChance)
            {
                int style = _random.Next(4);
                if (style == 0) ChambersEntrance();
                else if (style == 3) PitEntrance();
                else
                {
                    int count = _random.Next(2, 4);
                    for (int i = 1; i <= count; i++)
                    {
                        int radius = style == 2 ? _random.Next(13, 16) : _random.Next(15, 18);
                        int x = Combined.Left + (int)((double)i / (count + 1) * _heights.Length);
                        TunnelEntrance(new Point(x, _heights[x - _mapStart]), radius, style == 1);
                    }
                }
            }
        }

        private void SetEntranceTile(int x, int y, ushort type)
        {
            ref TileSnapshot tile = ref Cell(x, y, true);
            // Actions.SetTile 保留导线、制动器及随机帧号，只重置帧坐标。
            tile.HasTile = true;
            tile.TileType = type;
            tile.WallType = 0;
            tile.WallFrameBits &= 3;
            tile.FrameX = 0;
            tile.FrameY = 0;
            tile.TileColor = tile.WallColor = tile.LiquidAmount = tile.Slope = 0;
            tile.HalfBlock = tile.CheckingLiquid = false;
            tile.InvisibleBlock = tile.InvisibleWall = tile.FullbrightBlock = tile.FullbrightWall = false;
            tile.LiquidType = (ushort)LiquidID.Water;
        }

        private void PlaceEntranceWall(int x, int y, ushort wall)
        {
            Cell(x, y, true).WallType = wall;
            SquareWallFrame(x, y);
            SquareWallFrame(x + 1, y);
            SquareWallFrame(x - 1, y);
            SquareWallFrame(x, y - 1);
            SquareWallFrame(x, y + 1);
        }

        private void Blotches(int x, int y, Action<int,int> action)
        {
            _random.NextDouble();
            if (_random.NextDouble() < 0.3)
            {
                int left = _random.Next(-1, 1), right = _random.Next(2);
                int top = _random.Next(-1, 1), bottom = _random.Next(2);
                for (int i = left; i <= right; i++)
                    for (int j = top; j <= bottom; j++) action(x + i, y + j);
            }
            else action(x, y);
        }

        private static void Circle(Point center, Size radius, Action<int,int> action)
        {
            int extent = (radius.Width + 1) * (radius.Width + 1);
            for (int y = -radius.Height; y <= radius.Height; y++)
            {
                double scaled = (double)radius.Width / radius.Height * y;
                int half = Math.Min(radius.Width, (int)Math.Sqrt(extent - scaled * scaled));
                for (int x = -half; x <= half; x++) action(center.X + x, center.Y + y);
            }
        }

        private void TunnelEntrance(Point origin, int radius, bool anthill)
        {
            HashSet<Point> shape = new();
            int direction = anthill ? -1 : 1, tailY = origin.Y + (anthill ? 6 : 0);
            if (!anthill)
            {
                for (int x = origin.X - radius; x < origin.X + radius; x++)
                    for (int y = origin.Y - 2 * radius; y < origin.Y; y++) TailCell(x, y);
            }
            int end = ((int)((tailY + direction * 1.5 * radius) * 16)) >> 4;
            int last = Math.Abs(end - tailY) - 1;
            for (int i = 0; i <= last; i++)
            {
                double width = radius * (1.0 - (double)i / last);
                int left = (int)((origin.X + direction * width) * 16) >> 4;
                int right = (int)((origin.X - direction * width) * 16) >> 4;
                if (left == right) TailCell(left, tailY + i * direction);
                else for (int x = left; x != right; x -= direction) TailCell(x, tailY + i * direction);
            }
            if (!anthill)
            {
                foreach (Point p in shape)
                    for (int x = p.X - 1; x <= p.X + 1; x++)
                        for (int y = p.Y; y <= p.Y + 2; y++)
                        {
                            if (!Cell(x, y).HasTile) continue;
                            Smooth(x + 1, y); Smooth(x - 1, y); Smooth(x, y + 1); Smooth(x, y - 1); Smooth(x, y);
                        }
            }
            int column = origin.X;
            int first = anthill ? origin.Y - radius - 3 : origin.Y + (int)(radius * 1.5);
            for (int y = first; y < Hive.Top + (origin.Y - _sand.Top) * 2 + 12; y++)
            {
                if (anthill && y < origin.Y) Carve(column, y);
                else Blotches(column, y, Carve);
                Circle(new Point(column, y), new Size(2, 3), Harden);
                if (y % 3 != 0 || anthill && y < origin.Y) continue;
                column += _random.Next(-1, 2);
                Blotches(column, y, Carve);
                if (anthill && y >= origin.Y + 5)
                {
                    Circle(new Point(column, y), new Size(radius, 3), (x, row) => { if (Cell(x, row).WallType != 187) SetEntranceTile(x, row, 53); });
                    Circle(new Point(column, y), new Size(radius - 2, 3), (x, row) => PlaceEntranceWall(x, row, 187));
                }
                Circle(new Point(column, y), new Size(2, 3), Harden);
            }
            if (anthill)
            {
                Circle(new Point(origin.X, tailY - (int)(radius * 1.5) + 3), new Size(radius / 2, radius / 3), (x, y) =>
                {
                    ref TileSnapshot tile = ref Cell(x, y, true);
                    tile.HasTile = tile.Inactive = tile.HalfBlock = false;
                    tile.Slope = 0;
                    for (int i = x - 1; i <= x + 1; i++)
                        for (int j = y - 1; j <= y + 1; j++) PlaceEntranceWall(i, j, 0);
                });
                foreach (Point p in shape) Smooth(p.X, p.Y);
            }
            else foreach (Point p in shape) PlaceEntranceWall(p.X, p.Y + 2, 0);

            void TailCell(int x, int y)
            {
                if (anthill) SetEntranceTile(x, y, 53);
                else Cell(x, y, true) = default;
                shape.Add(new Point(x, y));
            }
            void Carve(int x, int y)
            {
                if (Cell(x, y).HasTile) { Cell(x, y, true) = default; PlaceEntranceWall(x, y, 187); }
            }
            void Harden(int x, int y)
            {
                if (Cell(x, y).HasTile) { SetEntranceTile(x, y, 397); PlaceEntranceWall(x, y, 187); }
            }
        }

        private void PitEntrance()
        {
            int radius = _random.Next(6, 9), center = Combined.Left + Combined.Width / 2;
            for (int dx = -radius - 3; dx < radius + 3; dx++)
            {
                int x = center + dx, top = _heights[x - _mapStart];
                for (int y = top; y <= Hive.Top + 10; y++)
                {
                    double t = Math.Clamp((double)(y - top) / (Hive.Top - _sand.Top), 0, 1);
                    double k = Math.Clamp((t - 0.6) / 0.4, 0, 1);
                    double smooth = 1.0 - Math.Cos(k * 3.1415927410125732) * 0.5 - 0.5;
                    int width = (int)(radius * (t < 0.6 ? 1 : (1 - smooth) * 0.5 + 0.5));
                    if (Math.Abs(dx) < width) Cell(x, y, true) = default;
                    else if (Math.Abs(dx) < width + 3 && t > 0.35)
                        Cell(x, y, true) = new TileSnapshot { HasTile = true, TileType = 397, WallType = Cell(x, y).WallType };
                    double offset = Math.Abs((double)dx / radius);
                    if (Math.Abs(dx) < width + 3 && y - _heights[center - _mapStart] > 15 - 3 * (offset * offset))
                    {
                        Cell(x, y, true).WallType = 187;
                        SquareWallFrame(x, y - 1); SquareWallFrame(x, y);
                    }
                }
            }
            radius += 4;
            for (int dx = -radius; dx < radius; dx++)
                for (int y = 0; y < Math.Min(10, (radius - Math.Abs(dx)) * (radius - Math.Abs(dx))); y++)
                    Cell(center + dx, y + _heights[center + dx - _mapStart], true) = default;
        }

        private void ChambersEntrance()
        {
            int cx = Combined.Left + Combined.Width / 2 + _random.Next(-40, 41), cy = _heights[cx - _mapStart];
            HashSet<Point> mound = new(), chambers = new();
            Circle(new Point(cx, cy + 2), new Size(24, 12), (x, y) => Blotches(x, y, (i, j) => { SetEntranceTile(i, j, 53); mound.Add(new(i, j)); }));
            int dir = _random.Next(2) != 0 ? 1 : -1, count = _random.Next(2, 4);
            List<(Point P, int Direction)> path = new() { (new Point(cx - dir * 26, cy - 8), dir) };
            for (int i = 1; i <= count; i++)
            {
                int y = cy + (int)((double)i / count * (Hive.Top - cy)) + _random.Next(-8, 9);
                int x = cx + dir * _random.Next(20, 41), half = _random.Next(18, 29) / 2;
                Circle(new Point(x, y), new Size(half, 3), (col, row) => Blotches(col, row, (u, v) =>
                { Cell(u, v, true) = default; chambers.Add(new(u, v)); PlaceEntranceWall(u, v, 187); }));
                path.Add((new Point(x - dir * half, y), -dir));
                dir = -dir;
            }
            foreach (Point p in chambers)
                foreach (Point step in OutlineSteps)
                {
                    Point q = new(p.X + step.X, p.Y + step.Y);
                    if (chambers.Contains(q)) continue;
                    for (int x = q.X - 1; x <= q.X + 1; x++)
                        for (int y = q.Y - 1; y <= q.Y + 1; y++)
                        {
                            if (!Cell(x,y).HasTile || Cell(x,y).TileType != 53) continue;
                            SetEntranceTile(x, y, 397); PlaceEntranceWall(x, y, 187);
                        }
                }
            for (int i = 1; i < path.Count; i++)
            {
                (Point a, int left) = path[i - 1]; (Point b, int right) = path[i];
                double width = Math.Abs(b.X - a.X) * 1.5;
                for (double t = 0; t <= 1; t += 0.02)
                {
                    double mx = Lerp(a.X, b.X, t), my = Lerp(a.Y, b.Y, t);
                    int cxPath = (int)Lerp(Lerp(a.X + left * width * t, mx, t), Lerp(mx, b.X + right * width * (1 - t), t), t);
                    int cyPath = (int)Lerp(Lerp(a.Y, my, t), Lerp(my, b.Y, t), t);
                    for (int x = cxPath; x < cxPath + 2; x++)
                        for (int y = cyPath; y < cyPath + 4; y++)
                            if (Cell(x, y).HasTile) Blotches(x, y, Tunnel);
                }
            }
            for (int x = cx - 29; x < cx + 29; x++)
                for (int y = cy - 10; y < cy + 2; y++)
                {
                    if (mound.Contains(new Point(x, y))) continue;
                    for (int u = x - 1; u <= x + 1; u++)
                        for (int v = y - 1; v <= y + 1; v++) PlaceEntranceWall(u, v, 0);
                }

            static double Lerp(double a, double b, double t) => a + (b - a) * t;
            void Tunnel(int x, int y)
            {
                Cell(x, y, true) = default;
                for (int u = x - 1; u <= x + 1; u++)
                    for (int v = y - 1; v <= y + 1; v++)
                    {
                        PlaceEntranceWall(u, v, 187);
                        if (Cell(u,v).HasTile && Cell(u,v).TileType == 53) SetEntranceTile(u, v, 397);
                    }
            }
        }
    }
}
