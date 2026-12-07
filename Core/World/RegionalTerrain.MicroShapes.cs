using System;
using System.Collections.Generic;
using System.Drawing;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private enum MicroSearch { Solid, Sand, AirColumn, SolidFloor, Ceiling }

        private bool FindMicro(Point origin, int dx, int dy, int distance, MicroSearch condition, out Point result)
        {
            result = new Point(int.MaxValue, int.MaxValue);
            for (int step = 0; step < distance; step++)
            {
                int x = origin.X + step * dx, y = origin.Y + step * dy;
                bool any = false, all = true;
                int width = condition is MicroSearch.SolidFloor or MicroSearch.Ceiling ? 6 : 1;
                int height = condition == MicroSearch.AirColumn ? 50 : 1;
                for (int col = x; col < x + width; col++)
                    for (int row = y; row < y + height; row++)
                    {
                        bool valid = col >= 10 && row >= 10 && col < _settings.Width - 10 && row < _settings.Height - 10;
                        if (condition == MicroSearch.Sand)
                            valid = (uint)col < _settings.Width && (uint)row < _settings.Height && Cell(col, row).HasTile && Cell(col, row).TileType == 53;
                        else valid = valid && Cell(col, row).HasTile && LateSolid(Cell(col, row).TileType);
                        any |= valid;
                        all &= valid;
                    }
                if (condition == MicroSearch.SolidFloor ? all : condition == MicroSearch.AirColumn ? !any : any)
                {
                    result = new Point(x, y);
                    break;
                }
            }
            return result.X != int.MaxValue;
        }

        private static void MicroRectangle(Point start, int width, int height, Action<int, int> visit)
        {
            for (int x = start.X; x < start.X + width; x++)
                for (int y = start.Y; y < start.Y + height; y++) visit(x, y);
        }

        private static void MicroDisk(Point center, int radius, Action<int, int> visit, bool slime = false, double scale = 1.0)
        {
            int square = (radius + 1) * (radius + 1);
            int bottom = slime ? (int)(radius * 0.5) - 1 : radius;
            for (int dy = -radius; dy <= bottom; dy++)
            {
                double offset = slime && dy > 0 ? dy * 2.0 : dy;
                int half = (int)Math.Min(radius * scale, scale * Math.Sqrt(square - offset * offset));
                for (int x = center.X - half; x <= center.X + half; x++) visit(x, center.Y + dy);
            }
        }

        private static void MicroMound(Point origin, int width, int height, Action<int, int> visit)
        {
            for (int dx = -width; dx <= width; dx++)
            {
                int column = Math.Min(height, (int)(-(height + 1.0) / (width * width) * (dx + width) * (dx - width)));
                for (int dy = 0; dy < column; dy++) visit(origin.X + dx, origin.Y - dy);
            }
        }

        private void MicroBlotches(int x, int y, int left, int up, int right, int down, double chance, Action<int, int> visit)
        {
            _random.NextDouble();
            if (_random.NextDouble() < chance)
            {
                int x0 = _random.Next(1 - left, 1), x1 = _random.Next(right);
                int y0 = _random.Next(1 - up, 1), y1 = _random.Next(down);
                for (int dx = x0; dx <= x1; dx++)
                    for (int dy = y0; dy <= y1; dy++) visit(x + dx, y + dy);
            }
            else visit(x, y);
        }

        private static void VisitMicroCells(HashSet<Point> cells, Action<int, int> visit, bool outline = false)
        {
            foreach (Point point in cells)
            {
                bool edge = !outline;
                for (int x = point.X - 1; !edge && x <= point.X + 1; x++)
                    for (int y = point.Y - 1; !edge && y <= point.Y + 1; y++) edge = !cells.Contains(new Point(x, y));
                if (edge) visit(point.X, point.Y);
            }
        }

        private void ScanMicroMaterials(Point start, Dictionary<ushort, int> counts, ReadOnlySpan<ushort> kinds)
        {
            foreach (ushort kind in kinds) counts[kind] = 0;
            for (int x = start.X; x < start.X + 50; x++)
                for (int y = start.Y; y < start.Y + 50; y++)
                {
                    ref TileSnapshot tile = ref Cell(x, y);
                    if (tile.HasTile && counts.TryGetValue(tile.TileType, out int count)) counts[tile.TileType] = count + 1;
                }
        }

        private void MicroOreRunner(Point origin, double vx, HashSet<Point> output, Action<int, int> visit)
        {
            double x = origin.X, y = origin.Y, vy = 1, steps = 20;
            while (steps > 0)
            {
                double strength = 10 * (steps / 20);
                steps--;
                int left = Math.Max(1, (int)(x - strength * 0.5));
                int top = Math.Max(1, (int)(y - strength * 0.5));
                int right = Math.Min(_settings.Width, (int)(x + strength * 0.5));
                int bottom = Math.Min(_settings.Height, (int)(y + strength * 0.5));
                for (int col = left; col < right; col++)
                    for (int row = top; row < bottom; row++)
                        if (Math.Abs(col - x) + Math.Abs(row - y) < strength * 0.5 * (1.0 + _random.Next(-10, 11) * 0.015))
                        {
                            output.Add(new Point(col, row));
                            visit(col, row);
                        }
                steps--;
                x += vx; y += vy;
                x += vx; y += vy;
                vx += _random.NextDouble() - 0.5; vy += _random.NextDouble() - 0.5;
                vx = Math.Clamp(vx + (_random.NextDouble() - 0.5), -1, 1);
                vy = Math.Clamp(vy + (_random.NextDouble() - 0.5), -1, 1);
            }
        }

        private void MicroRoot(Point origin, double initial, int distance, Action<int, int> visit)
        {
            double x = origin.X, y = origin.Y, angle = initial;
            const double vertical = 1.5707963705062866;
            for (int step = 0; step < distance * 0.85; step++)
            {
                double t = (double)step / distance;
                int size = (int)(4.0 - 3.0 * t);
                x += Math.Cos(angle); y += Math.Sin(angle);
                angle += (double)(float)_random.NextDouble() - 0.5 + (float)_random.NextDouble() * (initial - vertical) * 0.1 * (1 - t);
                double spread = 2 * (1 - 0.5 * t);
                angle = angle * 0.4 + 0.45 * Math.Clamp(angle, initial - spread, initial + spread) + (initial + (vertical - initial) * t) * 0.15;
                for (int dx = 0; dx < size; dx++)
                    for (int dy = 0; dy < size; dy++) visit((int)x + dx, (int)y + dy);
            }
        }

        private void MicroBranch(Point origin, double angle, int distance, List<Point> ends, Action<int, int> visit)
        {
            int dx = (int)(Math.Cos(angle) * distance), dy = (int)(Math.Sin(angle) * distance);
            double length = Math.Sqrt(dx * dx + dy * dy);
            int size = (int)(length / 6.0), forks = (int)(length / 8.0);
            Point tip = new(origin.X + dx, origin.Y + dy);
            ends.Add(tip);
            Segment(origin, tip, size);
            for (int i = 0; i < forks; i++)
            {
                double t = (i + 1.0) / (forks + 1.0);
                int x = (int)(t * dx), y = (int)(t * dy);
                double rotation = (_random.NextDouble() * 0.5 + 1) * (_random.Next(2) != 0 ? 1 : -1);
                double c = Math.Cos(rotation), s = Math.Sin(rotation);
                Point end = new(origin.X + x + (int)(((dx - x) * c - (dy - y) * s) * 0.75), origin.Y + y + (int)(((dx - x) * s + (dy - y) * c) * 0.75));
                ends.Add(end);
                Segment(new Point(origin.X + x, origin.Y + y), end, size - 1);
            }
            void Segment(Point start, Point end, int width)
            {
                width = Math.Max(1, width);
                for (int x = -(width >> 1); x < width - (width >> 1); x++)
                    for (int y = -(width >> 1); y < width - (width >> 1); y++) Plot(start.X + x, start.Y + y, end.X, end.Y);
            }
            void Plot(int x0, int y0, int x1, int y1)
            {
                if (x0 == x1 && y0 == y1) visit(x0, y0);
                bool steep = Math.Abs(y1 - y0) > Math.Abs(x1 - x0);
                if (steep) { (x0, y0) = (y0, x0); (x1, y1) = (y1, x1); }
                int span = Math.Abs(x1 - x0), rise = Math.Abs(y1 - y0), error = span / 2, y = y0;
                int sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1;
                for (int x = x0; x != x1; x += sx)
                {
                    visit(steep ? y : x, steep ? x : y);
                    error -= rise;
                    if (error < 0)
                    {
                        y += sy;
                        visit(steep ? y : x, steep ? x : y);
                        error += span;
                    }
                }
            }
        }
    }
}
