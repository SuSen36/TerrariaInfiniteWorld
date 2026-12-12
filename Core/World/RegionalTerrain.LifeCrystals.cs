using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void GenerateLifeCrystals(ushort crackedType, double starGameMultiplier)
        {
            const int border = 40, attemptLimit = 10000;
            double target = (double)(_settings.Width * _settings.Height) * 2E-05;
            if (_settings.Anniversary) target *= 1.2;
            target *= starGameMultiplier;
            int minY = (int)(_region._worldSurface * 2.0 + _region._rockLayer) / 3;
            for (int i = 0; i < (int)target; i++)
            {
                for (int attempt = 0; attempt < attemptLimit; attempt++)
                {
                    int y = _random.Next(minY, _settings.Height - 300);
                    if (_settings.Remix) y = _random.Next(_region._worldSurface, _settings.Height - 400);
                    int x = _random.Next(border, _settings.Width - border);
                    while (y < _settings.Height && (!Cell(x, y).HasTile || !SupportsCrystal(Cell(x, y).TileType))) y++;
                    if (y >= _settings.Height || y < 2) continue;
                    TileSnapshot right = Cell(x, y), left = Cell(x - 1, y);
                    if (!left.HasTile || left.Inactive || right.Inactive || !SupportsCrystal(left.TileType)) continue;
                    TileSnapshot upperRight = Cell(x, y - 2), upperLeft = Cell(x - 1, y - 2);
                    if (upperRight.LiquidType is (ushort)LiquidID.Lava or (ushort)LiquidID.Shimmer || upperLeft.LiquidType == LiquidID.Lava) continue;
                    TileSnapshot lowerRight = Cell(x, y - 1);
                    if (upperRight.HasTile || upperLeft.HasTile || lowerRight.HasTile || Cell(x - 1, y - 1).HasTile) continue;
                    if (lowerRight.WallType is (>= 7 and <= 9) or (>= 94 and <= 99)) continue;
                    for (int col = x - 1; col <= x; col++)
                    {
                        if (Cell(col, y).Slope != 0 || Cell(col, y).HalfBlock)
                        {
                            ref TileSnapshot support = ref Cell(col, y, true);
                            support.Slope = 0;
                            support.HalfBlock = false;
                        }
                        for (int row = y - 2; row < y; row++)
                        {
                            ref TileSnapshot crystal = ref Cell(col, row, true);
                            crystal.HasTile = true;
                            crystal.TileType = 12;
                            crystal.FrameX = (short)((col - x + 1) * 18);
                            crystal.FrameY = (short)((row - y + 2) * 18);
                        }
                    }
                    break;
                }
            }

            bool SupportsCrystal(ushort type) => type != crackedType && type is not (162 or 190 or 192 or 226) &&
                (!_settings.Good || type != 56) && (SolidGenerationMaterial(type) || type is 19 or 239 or 380 or 427);
        }
    }
}
