using System;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private const ushort PileMarble = 367;
        private static readonly byte[] MarbleStatueStyles = { 63, 64, 65, 66, 68, 69, 70, 71, 72, 73, 75, 51, 52, 53, 54, 55, 56, 57, 58, 59, 60, 61, 62, 77, 78, 67, 74, 37, 2 };

        private void GenerateMarblePiles()
        {
            int limit = (int)(5.0 * (_settings.Width / 4200.0));
            int center = _settings.Width / 2, placed = 0;
            for (int attempt = 0; attempt < 80 && _settings.Width > 200; attempt++)
            {
                int x = _random.Next(100, _settings.Width - 100);
                if (Math.Abs(x - center) <= 100) x = _random.Next(100, _settings.Width - 100);
                if (Math.Abs(x - center) <= 100) continue;
                int y = _region._worldSurface / 2;
                while (y <= _region._worldSurface && !SolidCell(x, y)) y++;
                if (y > _region._worldSurface || Cell(x, y).TileType is not (0 or 2) || Cell(x, y).WallType != 0) continue;
                bool occupied = false;
                for (int col = Math.Max(x - 130, 30); col <= Math.Min(x + 130, _settings.Width - 30) && !occupied; col++)
                {
                    for (int row = Math.Max(y - 60, 30); row <= Math.Min(y + 60, _settings.Height - 30); row++)
                    {
                        TileSnapshot tile = Cell(col, row);
                        if (!tile.HasTile || tile.TileType is not (PileMarble or 191)) continue;
                        occupied = true;
                        break;
                    }
                }
                if (occupied) continue;
                PlaceMarblePile(x, y - 1);
                placed++;
                if (placed >= limit) break;
            }
        }

        private void PlaceMarblePile(int x, int y)
        {
            double cx = x, cy = y;
            double vx = _random.NextDouble() * 0.6 - 0.3, vy = _random.NextDouble() * 0.5 + 0.5;
            int radius = _random.Next(2, 4);
            if (_random.Next(10) == 0) radius++;
            int steps = _random.Next(3, 6);
            for (int step = 0; step < steps; step++)
            {
                for (int col = x - radius * 5; col <= x + radius * 5; col++)
                {
                    for (int row = y + radius * 3; row > y - radius * 3; row--)
                    {
                        double limit = radius * _random.Next(70, 91) * 0.01 * 1.2;
                        double dx = cx - col, dy = cy - row;
                        if (dx * dx + dy * dy > 900.0)
                        {
                            cx = x;
                            cy = y;
                            vx = _random.NextDouble() * 0.6 - 0.3;
                            vy = _random.NextDouble() * 0.5 + 0.5;
                            continue;
                        }
                        dx *= 0.25;
                        dy *= 0.8;
                        if (dx * dx + dy * dy >= limit * limit || !Cell(col, row).HasTile) continue;
                        ref TileSnapshot marble = ref Cell(col, row, true);
                        marble.TileType = PileMarble;
                        marble.Slope = 0;
                        marble.HalfBlock = false;
                    }
                }
                cx += vx;
                cy += vy;
                vx += _random.NextDouble() * 0.2 - 0.1;
                vy += (0.1 + _random.NextDouble() * 0.1) * 0.8;
            }
            int statues = 0;
            for (int col = x - radius * 5; col <= x + radius * 5 && statues < 3; col++)
            {
                if (col % 2 == 1 || (statues > 0 && _random.Next(5) != 0)) continue;
                int floor = (int)cy - 20;
                while (floor < _settings.Height && !Cell(col, floor).HasTile) floor++;
                if (floor >= _settings.Height || Cell(col, floor).TileType != PileMarble || Cell(col, floor - 1).HasTile) continue;
                if (PlaceMarbleStatue(col, floor)) statues++;
            }
        }

        private bool PlaceMarbleStatue(int x, int floor)
        {
            int index = _random.Next(2, 44 + MarbleStatueStyles.Length);
            ushort type = index == 34 ? (ushort)349 : (ushort)105;
            int style = index switch { 34 => 0, 43 => 50, >= 44 => MarbleStatueStyles[index - 44], _ => index };
            bool fits = true;
            for (int col = x; col <= x + 1; col++)
            {
                TileSnapshot support = Cell(col, floor);
                bool platform = support.TileType is 19 or 427 or (>= 435 and <= 439);
                fits &= support.HasTile && !support.Inactive && !support.HalfBlock && ((support.TileType != 137 && SolidGenerationMaterial(support.TileType)) || support.TileType is 239 or 380 || platform) &&
                    (support.Slope == 0 || (platform && support.Slope is 1 or 2));
                for (int row = floor - 3; row < floor; row++) fits &= !Cell(col, row).HasTile;
            }
            if (fits)
            {
                for (int dx = 0; dx < 2; dx++)
                {
                    for (int dy = 0; dy < 3; dy++)
                    {
                        ref TileSnapshot tile = ref Cell(x + dx, floor - 3 + dy, true);
                        tile.HasTile = true;
                        tile.TileType = type;
                        tile.FrameX = (short)((style % 55) * 36 + dx * 18);
                        tile.FrameY = (short)((style / 55) * 54 + dy * 18);
                        tile.TileColor = 26;
                    }
                }
            }
            return fits;
        }
    }
}
