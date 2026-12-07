using System;
using System.Collections.Generic;
using System.Drawing;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private static readonly short[] WaterTreasureItems = [863, 186, 277, 187, 4404];
        internal int JungleLootIndex { get; private set; }

        private void GenerateSurfaceChests()
        {
            for (int i = 0; i < (int)((double)_settings.Width * 0.005); i++)
            {
                bool flag = false;
                int num = 0;
                while (!flag)
                {
                    int num2 = _random.Next(200, _settings.Width - 200);
                    int num3 = _random.Next((int)_region._surfaceLow, (int)_region._worldSurface);
                    if (_settings.Remix)
                    {
                        num3 = _random.Next(_settings.Height - 400, _settings.Height - 150);
                    }
                    else
                    {
                        while (OceanDepths(num2, num3))
                        {
                            num2 = _random.Next(300, _settings.Width - 300);
                            num3 = _random.Next((int)_region._surfaceLow, (int)_region._worldSurface);
                        }
                    }
                    bool flag2 = false;
                    if (!Cell(num2, num3).HasTile)
                    {
                        if (Cell(num2, num3).WallType == 2 || Cell(num2, num3).WallType == 59 || Cell(num2, num3).WallType == 244 || _settings.Remix)
                        {
                            flag2 = true;
                        }
                    }
                    else
                    {
                        int num4 = 50;
                        int num5 = num2;
                        int num6 = num3;
                        int num7 = 1;
                        for (int j = num5 - num4; j <= num5 + num4; j += 2)
                        {
                            for (int k = num6 - num4; k <= num6 + num4; k += 2)
                            {
                                if ((double)k < _region._worldSurface && !Cell(j, k).HasTile && Cell(j, k).WallType == 244 && _random.Next(num7) == 0)
                                {
                                    num7++;
                                    flag2 = true;
                                    num2 = j;
                                    num3 = k;
                                }
                            }
                        }
                    }
                    if (flag2 && PlaceStructureChest(num2, num3, 0, -1, nearCheck: true))
                    {
                        flag = true;
                    }
                    else
                    {
                        num++;
                        if (num >= 2000)
                        {
                            flag = true;
                        }
                    }
                }
            }
        }

        private void GenerateJungleChestPlacement(IReadOnlyList<Point> huts, int itemIndex)
        {
            JungleLootIndex = itemIndex;
            foreach (Point hut in huts)
            {
                int contain = (JungleLootIndex % 4) switch { 0 => 211, 1 => 212, 2 => 213, _ => 964 };
                if (_random.Next(50) == 0) contain = 753;
                else if (_random.Next(15) == 0) contain = 2292;
                else if (_random.Next(20) == 0) contain = 3017;
                JungleLootIndex++;
                if (PlaceStructureChest(hut.X + _random.Next(2), hut.Y, contain, 10)) continue;
                for (int x = hut.X - 1; x <= hut.X + 1; x++)
                    for (int y = hut.Y; y <= hut.Y + 2; y++)
                    {
                        ClearChestTile(x, y);
                    }
                for (int x = hut.X - 1; x <= hut.X + 1; x++)
                    for (int y = hut.Y; y <= hut.Y + 3 && y < _settings.Height; y++)
                    {
                        if (!Cell(x, y).HalfBlock && Cell(x, y).Slope == 0) continue;
                        ref TileSnapshot tile = ref Cell(x, y, true);
                        tile.Slope = 0;
                        tile.HalfBlock = false;
                    }
                PlaceStructureChest(hut.X, hut.Y, contain, 10);
            }
        }

        private static bool BreaksForChest(ushort type) => type is 3 or 24 or 28 or 32 or 51 or 52 or 61 or 62 or 69 or 71 or 73 or 74 or 81 or 82 or 83 or 84 or 110 or 113 or 115 or 165 or 184 or 185 or 186 or 187 or 201 or 205 or 227 or 231 or 233 or 236 or 254 or 324 or 352 or 382 or 444 or 454 or 485 or 518 or 519 or 528 or 529 or 530 or 549 or 624 or 636 or 637 or 638 or 655;

        private void ClearChestTile(int x, int y)
        {
            ref TileSnapshot tile = ref Cell(x, y);
            if (tile.HasTile && SmoothCanKill(x, y))
            {
                Cell(x, y, true);
                ushort type = tile.TileType;
                tile.HasTile = tile.HalfBlock = tile.Inactive = tile.InvisibleBlock = tile.FullbrightBlock = false;
                tile.FrameX = tile.FrameY = -1;
                tile.Slope = tile.TileColor = tile.TileFrameNumber = 0;
                if (_settings.StructureRules.BlocksWaterDrawing(type)) SquareWallFrame(x, y);
                tile.TileType = 0;
                FrameStructureNeighbors(x, y);
            }
        }

        private void GenerateWaterChests(IReadOnlyList<(int X, int Y)> treasures)
        {
            for (int i = 0; i < treasures.Count; i++)
            {
                int contain = WaterTreasureItems[_random.Next(WaterTreasureItems.Length)];
                bool flag = false;
                double num = 2.0;
                while (!flag && num < 50.0)
                {
                    num += 0.1;
                    int num2 = _random.Next(treasures[i].X - (int)num, treasures[i].X + (int)num + 1);
                    int num3 = _random.Next(treasures[i].Y - (int)num / 2, treasures[i].Y + (int)num / 2 + 1);
                    num2 = ((num2 >= _settings.Width) ? ((int)((double)num2 + num / 2.0)) : ((int)((double)num2 - num / 2.0)));
                    if (Cell(num2, num3).LiquidAmount > 250 && (Cell(num2, num3).LiquidKind == LiquidKind.Water || _settings.NotTheBees || _settings.Remix))
                    {
                        flag = PlaceStructureChest(num2, num3, contain, 17, trySlope: true);
                    }
                }
            }
            int num4 = 0;
            double num5 = (double)_settings.Width / 4200.0;
            for (int j = 0; (double)j < 9.0 * num5; j++)
            {
                int num6 = 0;
                num4++;
                int maxValue = 10;
                if (_settings.Anniversary)
                {
                    maxValue = 7;
                }
                if (_random.Next(maxValue) == 0)
                {
                    num6 = 863;
                }
                else
                {
                    switch (num4)
                    {
                    case 1:
                        num6 = 186;
                        break;
                    case 2:
                        num6 = 4404;
                        break;
                    case 3:
                        num6 = 277;
                        break;
                    default:
                        num6 = 187;
                        num4 = 0;
                        break;
                    }
                }
                bool flag2 = false;
                int num7 = 0;
                while (!flag2)
                {
                    int num8 = _random.Next(50, _settings.Width - 50);
                    int num9 = _random.Next(1, (_settings.Height - 200));
                    while (Cell(num8, num9).LiquidAmount < 250 || (Cell(num8, num9).LiquidKind != LiquidKind.Water && !_settings.NotTheBees && !_settings.Remix))
                    {
                        num8 = _random.Next(50, _settings.Width - 50);
                        num9 = _random.Next(50, (_settings.Height - 200));
                    }
                    flag2 = PlaceStructureChest(num8, num9, num6, 17, trySlope: num8 < BeachDistance || num8 > _settings.Width - BeachDistance);
                    num7++;
                    if (num7 > 10000)
                    {
                        break;
                    }
                }
                flag2 = false;
                num7 = 0;
                while (!flag2)
                {
                    int num10 = _random.Next(50, _settings.Width - 50);
                    int num11 = _random.Next((int)_region._worldSurface, (_settings.Height - 200));
                    while (Cell(num10, num11).LiquidAmount < 250 || (Cell(num10, num11).LiquidKind != LiquidKind.Water && !_settings.NotTheBees))
                    {
                        num10 = _random.Next(50, _settings.Width - 50);
                        num11 = _random.Next((int)_region._worldSurface, (_settings.Height - 200));
                    }
                    flag2 = PlaceStructureChest(num10, num11, num6, 17, trySlope: num10 < BeachDistance || num10 > _settings.Width - BeachDistance);
                    num7++;
                    if (num7 > 10000)
                    {
                        break;
                    }
                }
            }
        }
    }
}
