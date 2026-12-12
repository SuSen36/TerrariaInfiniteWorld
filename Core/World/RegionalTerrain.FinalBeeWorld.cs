using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void FinishNotTheBees()
        {
            if (!_settings.NotTheBees)
            {
                return;
            }
            int num = FinalCloudBottom();
            for (int k = 25; k < _settings.Width - 25; k++)
            {
                for (int l = 25; l < _settings.Height - 25; l++)
                {
                    bool candidate = _region._finalPassIndex!.Has(FinalMask.Special, k, l);
                    bool wet = _region._finalPassIndex.Has(FinalMask.AnyLiquid, k, l);
                    if (!candidate && !wet)
                    {
                        _random.Next(-2, 3);
                        _ = l > _region._rockLayer + 20.0 + _random.Next(-2, 3) && l <= _region._holeLavaLine - 18 - _random.Next(-2, 3) &&
                            (k < BeachDistance + 180 - _random.Next(-2, 3) || k > _settings.Width - BeachDistance - 180 + _random.Next(-2, 3));
                        if (l > num && _random.Next(_settings.Good ? 150 : 25) == 0) PlaceFinalLarva(k, l);
                        continue;
                    }
                    if (Cell(k, l).TileType == 571)
                    {
                        FrameDecorationTile(k, l);
                    }
                    int num2 = 20;
                    if (_settings.Remix)
                    {
                        num2 = 10;
                    }
                    if (Cell(k, l).TileType == 25 || (_settings.Remix && Cell(k, l).TileType == 23 && (double)l < _region._worldSurface))
                    {
                        for (int m = k - num2; m <= k + num2; m++)
                        {
                            for (int n = l - num2; n <= l + num2; n++)
                            {
                                if (Cell(m, n).TileType == 60)
                                {
                                    if (Cell(m, n + 1).TileType == 444)
                                    {
                                        KillDecorationTile(m, n + 1);
                                    }
                                    Cell(m, n, true).TileType = 661;
                                    if (Cell(m, n - 1).TileType == 61 || Cell(m, n - 1).TileType == 74)
                                    {
                                        Cell(m, n - 1, true).HasTile = false;
                                        PlaceGroundPlant((m, n - 1), 24);
                                    }
                                }
                                else if (Cell(m, n - 1).TileType == 233 || Cell(m, n - 1).TileType == 82)
                                {
                                    KillDecorationTile(m, n - 1);
                                }
                            }
                        }
                    }
                    else if (Cell(k, l).TileType == 203 || (_settings.Remix && Cell(k, l).TileType == 199 && (double)l < _region._worldSurface))
                    {
                        for (int num3 = k - num2; num3 <= k + num2; num3++)
                        {
                            for (int num4 = l - num2; num4 <= l + num2; num4++)
                            {
                                if (Cell(num3, num4).TileType == 60)
                                {
                                    if (Cell(num3, num4 + 1).TileType == 444)
                                    {
                                        KillDecorationTile(num3, num4 + 1);
                                    }
                                    Cell(num3, num4, true).TileType = 662;
                                    if (Cell(num3, num4 - 1).TileType == 61 || Cell(num3, num4 - 1).TileType == 74)
                                    {
                                        Cell(num3, num4 - 1, true).HasTile = false;
                                        PlaceGroundPlant((num3, num4 - 1), 201);
                                    }
                                    else if (Cell(num3, num4 - 1).TileType == 233 || Cell(num3, num4 - 1).TileType == 82)
                                    {
                                        KillDecorationTile(num3, num4 - 1);
                                    }
                                }
                            }
                        }
                    }
                    if (Cell(k, l).TileType == 382 || Cell(k, l).TileType == 52)
                    {
                        Cell(k, l, true).TileType = 62;
                    }
                    if (l > _region._holeLavaLine + _random.Next(-2, 3) + 2)
                    {
                        if (!_settings.Remix)
                        {
                            SpreadGrass(k, l, 59, 70);
                        }
                    }
                    else
                    {
                        SpreadGrass(k, l, 59, 60);
                    }
                    if ((double)l > _region._rockLayer + 20.0 + (double)_random.Next(-2, 3) && l <= _region._holeLavaLine + 2 - 20 - _random.Next(-2, 3) && (k < BeachDistance + 200 - 20 - _random.Next(-2, 3) || k > _settings.Width - BeachDistance - 200 + 20 + _random.Next(-2, 3)))
                    {
                        if (Cell(k, l).LiquidAmount > 0)
                        {
                            if (Cell(k, l).LiquidType is (ushort)LiquidID.Honey or (ushort)LiquidID.Lava) Cell(k, l, true).LiquidType = (ushort)LiquidID.Water;
                        }
                        if (Cell(k, l).TileType == 59)
                        {
                            bool flag = false;
                            for (int num5 = k - 1; num5 <= k + 1; num5++)
                            {
                                for (int num6 = l - 1; num6 <= l + 1; num6++)
                                {
                                    if (Cell(num5, num6).TileType == 60)
                                    {
                                        flag = true;
                                    }
                                }
                            }
                            if (!flag)
                            {
                                if ((double)l < (_region._rockLayer + (double)_region._holeLavaLine) / 2.0)
                                {
                                    Cell(k, l, true).TileType = 161;
                                }
                                else
                                {
                                    Cell(k, l, true).TileType = 147;
                                }
                            }
                        }
                    }
                    if (!_settings.Remix)
                    {
                        if ((Cell(k, l).TileType == 7 || Cell(k, l).TileType == 166 || Cell(k, l).TileType == 6 || Cell(k, l).TileType == 167) && (double)l > ((double)_region._holeLavaLine + _region._rockLayer * 2.0) / 3.0 + (double)_random.Next(-2, 3) + 2.0)
                        {
                            Cell(k, l, true).TileType = 0;
                        }
                    }
                    else if (!_settings.Remix && (Cell(k, l).TileType == 123 || Cell(k, l).TileType == 40) && (double)l > ((double)_region._holeLavaLine + _region._rockLayer) / 2.0 + (double)_random.Next(-2, 3) + 2.0)
                    {
                        Cell(k, l, true).TileType = 1;
                    }
                    if (l <= num || (Cell(k, l).LiquidAmount != 0 && (Cell(k, l).LiquidType is (ushort)LiquidID.Lava or (ushort)LiquidID.Shimmer)))
                    {
                        continue;
                    }
                    if (_settings.Good)
                    {
                        if (_random.Next(150) == 0)
                        {
                            PlaceFinalLarva(k, l);
                        }
                    }
                    else if (_random.Next(25) == 0)
                    {
                        PlaceFinalLarva(k, l);
                    }
                }
            }
            RefreshFinalIndex();
            for (int num7 = 20; num7 < num; num7++)
            {
                for (int num8 = 20; num8 <= _settings.Width - 20; num8++)
                {
                    if (!_region._finalPassIndex!.Has(FinalMask.Special, num8, num7) && !_region._finalPassIndex.Has(FinalMask.AnyLiquid, num8, num7) &&
                        !(_settings.Remix && _region._finalPassIndex.Has(FinalMask.Active, num8, num7))) continue;
                    if (Cell(num8, num7).LiquidType == LiquidID.Honey) Cell(num8, num7, true).LiquidType = (ushort)LiquidID.Water;
                    if (Cell(num8, num7).TileType == 375)
                    {
                        Cell(num8, num7, true).TileType = 373;
                    }
                    if (!_settings.Remix)
                    {
                        if (Cell(num8, num7).TileType == 60)
                        {
                            Cell(num8, num7, true).TileType = 2;
                            if (_random.Next(2) == 0)
                            {
                                GrowTreeWithSettings(num8, num7, 616);
                            }
                            else
                            {
                                GrowTreeWithSettings(num8, num7, 596);
                            }
                            if (!Cell(num8, num7 - 1).HasTile)
                            {
                                PlaceGroundPlant((num8, num7 - 1), 3);
                            }
                        }
                        if (Cell(num8, num7).TileType == 59)
                        {
                            Cell(num8, num7, true).TileType = 0;
                        }
                    }
                    else
                    {
                        GrowTree(num8, num7);
                    }
                }
            }
        }

        private void PlaceFinalLarva(int x, int y)
        {
            if (!PreparePlantPlacement((x, y), 231)) return;
            bool fits = true;
            for (int col = x - 1; col <= x + 1; col++)
            {
                for (int row = y - 2; row <= y; row++) fits &= !Cell(col, row).HasTile;
                fits &= LateSupport(col, y + 1);
            }
            if (fits)
                for (int col = x - 1; col <= x + 1; col++)
                for (int row = y - 2; row <= y; row++)
                {
                    ref TileSnapshot part = ref Cell(col, row, true);
                    part.HasTile = true;
                    part.TileType = 231;
                    part.FrameX = (short)((col - x + 1) * 18);
                    part.FrameY = (short)((row - y + 2) * 18);
                }
            FrameDecorationSquare(x, y);
            if (Cell(x, y).HasTile) FrameDecorationSquare(x, y);
        }
    }
}
