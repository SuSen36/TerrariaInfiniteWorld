using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void GenerateMountainCaves()
        {
            _ = _region._mountains.Value;
            foreach ((int x, int y) in _region._webMountCaves)
            {
                CaveOpenater(x, y);
                Cavinator((x, y), _random.Next(40, 50));
            }
        }

        private void CaveOpenater(int x, int y)
        {
            double size = _random.Next(7, 12);
            int direction = _random.Next(2) == 0 ? -1 : 1;
            if (_random.Next(10) != 0) direction = x < _settings.Width / 2 ? 1 : -1;
            double cx = x, cy = y, vx = direction, vy = 0.0;
            for (int remaining = 100; remaining > 0; remaining--)
            {
                TileSnapshot center = Cell((int)cx, (int)cy);
                // 即使中心已到无墙格或保护块，最后一步也照常雕刻和消耗随机数。
                if (center.WallType == 0 || (center.HasTile && !TileID.Sets.CanBeClearedDuringGeneration[center.TileType])) remaining = 1;
                CarveMountainStep((cx, cy, size), keepSand: false);
                cx += vx;
                cy += vy;
                vx = Math.Clamp(vx + _random.Next(-10, 11) * 0.05, direction - 0.5, direction + 0.5);
                vy = Math.Clamp(vy + _random.Next(-10, 11) * 0.05, -0.5, 0.0);
            }
        }

        private void Cavinator((int X, int Y) start, int remaining)
        {
            double size = _random.Next(7, 15);
            int direction = _random.Next(2) == 0 ? -1 : 1;
            int length = _random.Next(20, 40);
            double cx = start.X, cy = start.Y, vx = direction, vy = _random.Next(10, 20) * 0.01;
            for (int step = 0; step < length; step++)
            {
                CarveMountainStep((cx, cy, size), keepSand: true);
                cx += vx;
                cy += vy;
                vx = Math.Clamp(vx + _random.Next(-10, 11) * 0.05, direction - 0.5, direction + 0.5);
                vy = Math.Clamp(vy + _random.Next(-10, 11) * 0.05, 0.0, 2.0);
            }
            if (remaining > 0 && (int)cy < _region._rockLayer + 50.0)
                Cavinator(((int)cx, (int)cy), remaining - 1);
        }

        private void CarveMountainStep((double X, double Y, double Size) center, bool keepSand)
        {
            int left = Math.Max(0, (int)(center.X - center.Size * 0.5));
            int right = Math.Min(_settings.Width, (int)(center.X + center.Size * 0.5));
            int top = Math.Max(0, (int)(center.Y - center.Size * 0.5));
            int bottom = Math.Min(_settings.Height, (int)(center.Y + center.Size * 0.5));
            double radius = center.Size * _random.Next(80, 120) * 0.01 * 0.4;
            for (int x = left; x < right; x++)
            {
                double dx = x - center.X;
                for (int y = top; y < bottom; y++)
                {
                    double dy = y - center.Y;
                    // 母本以开方后的 double 比较，圆周上相等的格子保留。
                    if (Math.Sqrt(dx * dx + dy * dy) >= radius) continue;
                    ref TileSnapshot tile = ref Cell(x, y);
                    if (tile.HasTile && TileID.Sets.CanBeClearedDuringGeneration[tile.TileType] && (!keepSand || tile.TileType != TileID.Sand))
                        Cell(x, y, true).HasTile = false;
                }
            }
        }
    }
}
