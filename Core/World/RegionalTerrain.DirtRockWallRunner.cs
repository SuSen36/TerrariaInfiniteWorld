using System;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void GenerateDirtRockWallRunner()
        {
            for (int attempt = 0; attempt < _settings.Width; attempt++)
            {
                int x = _random.Next(10, _settings.Width - 10), y = _random.Next(10, _region._worldSurface);
                if (Cell(x, y).WallType != 2) continue;
                double strength = _random.Next(2, 6), steps = _random.Next(5, 50);
                double cx = x, cy = y, vx = _random.Next(-10, 11) * 0.1, vy = _random.Next(-10, 11) * 0.1;
                for (double remaining = steps; remaining > 0; remaining--)
                {
                    double radius = strength * (remaining / steps) * 0.5;
                    int right = Math.Min(_settings.Width, (int)(cx + radius));
                    int bottom = Math.Min(_settings.Height, (int)(cy + radius));
                    for (int col = Math.Max(0, (int)(cx - radius)); col < right; col++)
                        for (int row = Math.Max(0, (int)(cy - radius)); row < bottom; row++)
                        {
                            double limit = strength * 0.5 * (1.0 + _random.Next(-10, 11) * 0.015);
                            if (Math.Abs(col - cx) + Math.Abs(row - cy) < limit && Cell(col, row).WallType == 2)
                                Cell(col, row, true).WallType = 59;
                        }
                    cx += vx;
                    cy += vy;
                    vx = Math.Clamp(vx + _random.Next(-10, 11) * 0.05, -1, 1);
                    vy = Math.Clamp(vy + _random.Next(-10, 11) * 0.05, -1, 1);
                }
            }
        }
    }
}
