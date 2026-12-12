using System;
using System.Collections.Generic;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void GeneratePiles(IReadOnlyList<bool> LateMoss)
        {

                _lateSolid[229] = false;
                _lateSolid[190] = false;
                _lateSolid[196] = false;
                _lateSolid[189] = false;
                _lateSolid[202] = false;
                _lateSolid[460] = false;
                _lateSolid[484] = false;
                if (_settings.NoTraps)
                {
                    _lateSolid[138] = false;
                }
                _smoothFrameTables = CreateSmoothFrameMaterials(_settings);
                Array.Copy(_lateSolid, _smoothFrameTables.Solid, _smoothFrameTables.Solid.Length);
                FramingPiles = true;
                for (int i = 0; (double)i < (double)_settings.Width * 0.06; i++)
                {
                    int num = _settings.Width / 2;
                    bool flag = false;
                    while (!flag && num > 0)
                    {
                        num--;
                        int num2 = _random.Next(25, _settings.Width - 25);
                        int j = _random.Next((int)_region._worldSurface, _settings.Height - 300);
                        while (OceanDepths(num2, j))
                        {
                            num2 = _random.Next(25, _settings.Width - 25);
                            j = _random.Next((int)_region._worldSurface, _settings.Height - 300);
                        }
                        if (!Cell(num2, j).HasTile)
                        {
                            int num3 = 186;
                            for (; !Cell(num2, j + 1).HasTile && j < _settings.Height - 5; j++)
                            {
                            }
                            int num4 = _random.Next(22);
                            if (num4 >= 16 && num4 <= 22)
                            {
                                num4 = _random.Next(22);
                            }
                            if ((Cell(num2, j + 1).TileType == 0 || Cell(num2, j + 1).TileType == 1 || LateMoss[Cell(num2, j + 1).TileType]) && _random.Next(5) == 0)
                            {
                                num4 = _random.Next(23, 29);
                                num3 = 187;
                            }
                            if (j > _settings.Height - 300 || _settings.StructureRules.IsDungeonWall(Cell(num2, j).WallType) || Cell(num2, j + 1).TileType == 30 || Cell(num2, j + 1).TileType == 19 || Cell(num2, j + 1).TileType == 25 || Cell(num2, j + 1).TileType == 203)
                            {
                                num4 = _random.Next(7);
                                num3 = 186;
                            }
                            if (Cell(num2, j + 1).TileType == 147 || Cell(num2, j + 1).TileType == 161 || Cell(num2, j + 1).TileType == 162)
                            {
                                num4 = _random.Next(26, 32);
                                num3 = 186;
                            }
                            if (Cell(num2, j + 1).TileType == 60)
                            {
                                num3 = 187;
                                num4 = _random.Next(6);
                            }
                            if ((Cell(num2, j + 1).TileType == 57 || Cell(num2, j + 1).TileType == 58) && _random.Next(3) < 2)
                            {
                                num3 = 187;
                                num4 = _random.Next(6, 9);
                            }
                            if (Cell(num2, j + 1).TileType == 226)
                            {
                                num3 = 187;
                                num4 = _random.Next(18, 23);
                            }
                            if (Cell(num2, j + 1).TileType == 70)
                            {
                                num4 = _random.Next(32, 35);
                                num3 = 186;
                            }
                            if (Cell(num2, j + 1).TileType == 396 || Cell(num2, j + 1).TileType == 397 || Cell(num2, j + 1).TileType == 404)
                            {
                                num4 = _random.Next(29, 35);
                                num3 = 187;
                            }
                            if (Cell(num2, j + 1).TileType == 368)
                            {
                                num4 = _random.Next(35, 41);
                                num3 = 187;
                            }
                            if (Cell(num2, j + 1).TileType == 367)
                            {
                                num4 = _random.Next(41, 47);
                                num3 = 187;
                            }
                            if (num3 == 186 && num4 >= 7 && num4 <= 15 && _random.Next(75) == 0)
                            {
                                num3 = 187;
                                num4 = 17;
                            }
                            if (_settings.StructureRules.IsDungeonWall(Cell(num2, j).WallType) && _random.Next(3) != 0)
                            {
                                flag = true;
                            }
                            else
                            {
                                if (Cell(num2, j).LiquidKind != LiquidKind.Shimmer)
                                {
                                    PlaceLateObject(num2,j,(ushort)num3,num4);
                                }
                                if (Cell(num2, j).TileType == 186 || Cell(num2, j).TileType == 187)
                                {
                                    flag = true;
                                }
                                if (flag && num3 == 186 && num4 <= 7)
                                {
                                    int num5 = _random.Next(1, 5);
                                    for (int k = 0; k < num5; k++)
                                    {
                                        int num6 = num2 + _random.Next(-10, 11);
                                        int l = j - _random.Next(5);
                                        if (!Cell(num6, l).HasTile)
                                        {
                                            for (; !Cell(num6, l + 1).HasTile && l < _settings.Height - 5; l++)
                                            {
                                            }
                                            int x = _random.Next(12, 36);
                                            PlaceLatePile(num6, l, x, 0, 185);
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                for (int m = 0; (double)m < (double)_settings.Width * 0.01; m++)
                {
                    int num7 = _settings.Width / 2;
                    bool flag2 = false;
                    while (!flag2 && num7 > 0)
                    {
                        num7--;
                        int num8 = _random.Next(25, _settings.Width - 25);
                        int n = _random.Next(_settings.Height - 300, _settings.Height - 10);
                        if (!Cell(num8, n).HasTile)
                        {
                            int num9 = 186;
                            for (; !Cell(num8, n + 1).HasTile && n < _settings.Height - 5; n++)
                            {
                            }
                            int num10 = _random.Next(22);
                            if (num10 >= 16 && num10 <= 22)
                            {
                                num10 = _random.Next(22);
                            }
                            if (n > _settings.Height - 300 || _settings.StructureRules.IsDungeonWall(Cell(num8, n).WallType) || Cell(num8, n + 1).TileType == 30 || Cell(num8, n + 1).TileType == 19)
                            {
                                num10 = _random.Next(7);
                            }
                            if ((Cell(num8, n + 1).TileType == 57 || Cell(num8, n + 1).TileType == 58) && _random.Next(3) < 2)
                            {
                                num9 = 187;
                                num10 = _random.Next(6, 9);
                            }
                            if (Cell(num8, n + 1).TileType == 147 || Cell(num8, n + 1).TileType == 161 || Cell(num8, n + 1).TileType == 162)
                            {
                                num10 = _random.Next(26, 32);
                            }
                            PlaceLateObject(num8,n,(ushort)num9,num10);
                            if (Cell(num8, n).TileType == 186 || Cell(num8, n).TileType == 187)
                            {
                                flag2 = true;
                            }
                            if (flag2 && num9 == 186 && num10 <= 7)
                            {
                                int num11 = _random.Next(1, 5);
                                for (int num12 = 0; num12 < num11; num12++)
                                {
                                    int num13 = num8 + _random.Next(-10, 11);
                                    int num14 = n - _random.Next(5);
                                    if (!Cell(num13, num14).HasTile)
                                    {
                                        for (; !Cell(num13, num14 + 1).HasTile && num14 < _settings.Height - 5; num14++)
                                        {
                                        }
                                        int x2 = _random.Next(12, 36);
                                        PlaceLatePile(num13, num14, x2, 0, 185);
                                    }
                                }
                            }
                        }
                    }
                }
                for (int num15 = 0; (double)num15 < (double)_settings.Width * 0.003; num15++)
                {
                    int num16 = _settings.Width / 2;
                    bool flag3 = false;
                    while (!flag3 && num16 > 0)
                    {
                        num16--;
                        int num17 = 186;
                        int num18 = _random.Next(25, _settings.Width - 25);
                        int num19 = _random.Next(10, (int)_region._worldSurface);
                        while (OceanDepths(num18, num19))
                        {
                            num18 = _random.Next(25, _settings.Width - 25);
                            num19 = _random.Next(10, (int)_region._worldSurface);
                        }
                        if (!Cell(num18, num19).HasTile)
                        {
                            for (; !Cell(num18, num19 + 1).HasTile && num19 < _settings.Height - 5; num19++)
                            {
                            }
                            int num20 = _random.Next(7, 13);
                            if (num19 > _settings.Height - 300 || _settings.StructureRules.IsDungeonWall(Cell(num18, num19).WallType) || Cell(num18, num19 + 1).TileType == 30 || Cell(num18, num19 + 1).TileType == 19 || Cell(num18, num19 + 1).TileType == 25 || Cell(num18, num19 + 1).TileType == 203 || Cell(num18, num19 + 1).TileType == 234 || Cell(num18, num19 + 1).TileType == 112)
                            {
                                num20 = -1;
                            }
                            if (Cell(num18, num19 + 1).TileType == 147 || Cell(num18, num19 + 1).TileType == 161 || Cell(num18, num19 + 1).TileType == 162)
                            {
                                num20 = _random.Next(26, 32);
                            }
                            if (Cell(num18, num19 + 1).TileType == 53)
                            {
                                num17 = 187;
                                num20 = _random.Next(52, 55);
                            }
                            if (Cell(num18, num19 + 1).TileType == 2 || Cell(num18 - 1, num19 + 1).TileType == 2 || Cell(num18 + 1, num19 + 1).TileType == 2)
                            {
                                num17 = 187;
                                num20 = _random.Next(14, 17);
                            }
                            if (Cell(num18, num19 + 1).TileType == 151 || Cell(num18, num19 + 1).TileType == 274)
                            {
                                num17 = 186;
                                num20 = _random.Next(7);
                            }
                            if (num20 >= 0)
                            {
                                PlaceLateObject(num18,num19,(ushort)num17,num20);
                            }
                            if (Cell(num18, num19).TileType == num17)
                            {
                                flag3 = true;
                            }
                        }
                    }
                }
                for (int num21 = 0; (double)num21 < (double)_settings.Width * 0.0035; num21++)
                {
                    int num22 = _settings.Width / 2;
                    bool flag4 = false;
                    while (!flag4 && num22 > 0)
                    {
                        num22--;
                        int num23 = _random.Next(25, _settings.Width - 25);
                        int num24 = _random.Next(10, (int)_region._worldSurface);
                        if (!Cell(num23, num24).HasTile && Cell(num23, num24).WallType > 0)
                        {
                            int num25 = 186;
                            for (; !Cell(num23, num24 + 1).HasTile && num24 < _settings.Height - 5; num24++)
                            {
                            }
                            int num26 = _random.Next(7, 13);
                            if (num24 > _settings.Height - 300 || _settings.StructureRules.IsDungeonWall(Cell(num23, num24).WallType) || Cell(num23, num24 + 1).TileType == 30 || Cell(num23, num24 + 1).TileType == 19)
                            {
                                num26 = -1;
                            }
                            if (Cell(num23, num24 + 1).TileType == 25)
                            {
                                num26 = _random.Next(7);
                            }
                            if (Cell(num23, num24 + 1).TileType == 147 || Cell(num23, num24 + 1).TileType == 161 || Cell(num23, num24 + 1).TileType == 162)
                            {
                                num26 = _random.Next(26, 32);
                            }
                            if (Cell(num23, num24 + 1).TileType == 2 || Cell(num23 - 1, num24 + 1).TileType == 2 || Cell(num23 + 1, num24 + 1).TileType == 2)
                            {
                                num25 = 187;
                                num26 = _random.Next(14, 17);
                            }
                            if (Cell(num23, num24 + 1).TileType == 151 || Cell(num23, num24 + 1).TileType == 274)
                            {
                                num25 = 186;
                                num26 = _random.Next(7);
                            }
                            if (num26 >= 0)
                            {
                                PlaceLateObject(num23,num24,(ushort)num25,num26);
                            }
                            if (Cell(num23, num24).TileType == num25)
                            {
                                flag4 = true;
                            }
                            if (flag4 && num26 <= 7)
                            {
                                int num27 = _random.Next(1, 5);
                                for (int num28 = 0; num28 < num27; num28++)
                                {
                                    int num29 = num23 + _random.Next(-10, 11);
                                    int num30 = num24 - _random.Next(5);
                                    if (!Cell(num29, num30).HasTile)
                                    {
                                        for (; !Cell(num29, num30 + 1).HasTile && num30 < _settings.Height - 5; num30++)
                                        {
                                        }
                                        int x3 = _random.Next(12, 36);
                                        PlaceLatePile(num29, num30, x3, 0, 185);
                                    }
                                }
                            }
                        }
                    }
                }
                for (int num31 = 0; (double)num31 < (double)_settings.Width * 0.6; num31++)
                {
                    int num32 = _settings.Width / 2;
                    bool flag5 = false;
                    while (!flag5 && num32 > 0)
                    {
                        num32--;
                        int num33 = _random.Next(25, _settings.Width - 25);
                        int num34 = _random.Next((int)_region._worldSurface, _settings.Height - 20);
                        if (Cell(num33, num34).WallType == 87 && _random.Next(2) == 0)
                        {
                            num33 = _random.Next(25, _settings.Width - 25);
                            num34 = _random.Next((int)_region._worldSurface, _settings.Height - 20);
                        }
                        while (OceanDepths(num33, num34))
                        {
                            num33 = _random.Next(25, _settings.Width - 25);
                            num34 = _random.Next((int)_region._worldSurface, _settings.Height - 20);
                        }
                        if (!Cell(num33, num34).HasTile)
                        {
                            for (; !Cell(num33, num34 + 1).HasTile && num34 < _settings.Height - 5; num34++)
                            {
                            }
                            int num35 = _random.Next(2);
                            int num36 = _random.Next(36);
                            if (num36 >= 28 && num36 <= 35)
                            {
                                num36 = _random.Next(36);
                            }
                            if (num35 == 1)
                            {
                                num36 = _random.Next(25);
                                if (num36 >= 16 && num36 <= 24)
                                {
                                    num36 = _random.Next(25);
                                }
                            }
                            if (num34 > _settings.Height - 300)
                            {
                                if (num35 == 0)
                                {
                                    num36 = _random.Next(12, 28);
                                }
                                if (num35 == 1)
                                {
                                    num36 = _random.Next(6, 16);
                                }
                            }
                            if (_settings.StructureRules.IsDungeonWall(Cell(num33, num34).WallType) || Cell(num33, num34 + 1).TileType == 30 || Cell(num33, num34 + 1).TileType == 19 || Cell(num33, num34 + 1).TileType == 25 || Cell(num33, num34 + 1).TileType == 203 || Cell(num33, num34).WallType == 87)
                            {
                                if (num35 == 0 && num36 < 12)
                                {
                                    num36 += 12;
                                }
                                if (num35 == 1 && num36 < 6)
                                {
                                    num36 += 6;
                                }
                                if (num35 == 1 && num36 >= 17)
                                {
                                    num36 -= 10;
                                }
                            }
                            if (Cell(num33, num34 + 1).TileType == 147 || Cell(num33, num34 + 1).TileType == 161 || Cell(num33, num34 + 1).TileType == 162)
                            {
                                if (num35 == 0 && num36 < 12)
                                {
                                    num36 += 36;
                                }
                                if (num35 == 1 && num36 >= 20)
                                {
                                    num36 += 6;
                                }
                                if (num35 == 1 && num36 < 6)
                                {
                                    num36 += 25;
                                }
                            }
                            if (Cell(num33, num34 + 1).TileType == 151 || Cell(num33, num34 + 1).TileType == 274)
                            {
                                if (num35 == 0)
                                {
                                    num36 = _random.Next(12, 28);
                                }
                                if (num35 == 1)
                                {
                                    num36 = _random.Next(12, 19);
                                }
                            }
                            if (Cell(num33, num34 + 1).TileType == 368)
                            {
                                if (num35 == 0)
                                {
                                    num36 = _random.Next(60, 66);
                                }
                                if (num35 == 1)
                                {
                                    num36 = _random.Next(47, 53);
                                }
                            }
                            if (Cell(num33, num34 + 1).TileType == 367)
                            {
                                if (num35 == 0)
                                {
                                    num36 = _random.Next(66, 72);
                                }
                                if (num35 == 1)
                                {
                                    num36 = _random.Next(53, 59);
                                }
                            }
                            if (_settings.StructureRules.IsDungeonWall(Cell(num33, num34).WallType) && _random.Next(3) != 0)
                            {
                                flag5 = true;
                            }
                            else if (Cell(num33, num34).LiquidKind != LiquidKind.Shimmer)
                            {
                                flag5 = PlaceLatePile(num33, num34, num36, num35, 185);
                            }
                            if (flag5 && num35 == 1 && num36 >= 6 && num36 <= 15)
                            {
                                int num37 = _random.Next(1, 5);
                                for (int num38 = 0; num38 < num37; num38++)
                                {
                                    int num39 = num33 + _random.Next(-10, 11);
                                    int num40 = num34 - _random.Next(5);
                                    if (!Cell(num39, num40).HasTile)
                                    {
                                        for (; !Cell(num39, num40 + 1).HasTile && num40 < _settings.Height - 5; num40++)
                                        {
                                        }
                                        int x4 = _random.Next(12, 36);
                                        PlaceLatePile(num39, num40, x4, 0, 185);
                                    }
                                }
                            }
                        }
                    }
                }
                for (int num41 = 0; (double)num41 < (double)_settings.Width * 0.02; num41++)
                {
                    int num42 = _settings.Width / 2;
                    bool flag6 = false;
                    while (!flag6 && num42 > 0)
                    {
                        num42--;
                        int num43 = _random.Next(25, _settings.Width - 25);
                        int num44 = _random.Next(15, (int)_region._worldSurface);
                        while (OceanDepths(num43, num44))
                        {
                            num43 = _random.Next(25, _settings.Width - 25);
                            num44 = _random.Next(15, (int)_region._worldSurface);
                        }
                        if (!Cell(num43, num44).HasTile)
                        {
                            for (; !Cell(num43, num44 + 1).HasTile && num44 < _settings.Height - 5; num44++)
                            {
                            }
                            int num45 = _random.Next(2);
                            int num46 = _random.Next(11);
                            if (num45 == 1)
                            {
                                num46 = _random.Next(5);
                            }
                            if (Cell(num43, num44 + 1).TileType == 147 || Cell(num43, num44 + 1).TileType == 161 || Cell(num43, num44 + 1).TileType == 162)
                            {
                                if (num45 == 0 && num46 < 12)
                                {
                                    num46 += 36;
                                }
                                if (num45 == 1 && num46 >= 20)
                                {
                                    num46 += 6;
                                }
                                if (num45 == 1 && num46 < 6)
                                {
                                    num46 += 25;
                                }
                            }
                            if (Cell(num43, num44 + 1).TileType == 2 && num45 == 1)
                            {
                                num46 = _random.Next(38, 41);
                            }
                            if (Cell(num43, num44 + 1).TileType == 151 || Cell(num43, num44 + 1).TileType == 274)
                            {
                                if (num45 == 0)
                                {
                                    num46 = _random.Next(12, 28);
                                }
                                if (num45 == 1)
                                {
                                    num46 = _random.Next(12, 19);
                                }
                            }
                            if (!_settings.StructureRules.IsDungeonWall(Cell(num43, num44).WallType) && Cell(num43, num44 + 1).TileType != 30 && Cell(num43, num44 + 1).TileType != 19 && Cell(num43, num44 + 1).TileType != 41 && Cell(num43, num44 + 1).TileType != 43 && Cell(num43, num44 + 1).TileType != 44 && Cell(num43, num44 + 1).TileType != 481 && Cell(num43, num44 + 1).TileType != 482 && Cell(num43, num44 + 1).TileType != 483 && Cell(num43, num44 + 1).TileType != 45 && Cell(num43, num44 + 1).TileType != 46 && Cell(num43, num44 + 1).TileType != 47 && Cell(num43, num44 + 1).TileType != 175 && Cell(num43, num44 + 1).TileType != 176 && Cell(num43, num44 + 1).TileType != 177 && Cell(num43, num44 + 1).TileType != 53 && Cell(num43, num44 + 1).TileType != 25 && Cell(num43, num44 + 1).TileType != 203)
                            {
                                flag6 = PlaceLatePile(num43, num44, num46, num45, 185);
                            }
                        }
                    }
                }
                for (int num47 = 0; (double)num47 < (double)_settings.Width * 0.15; num47++)
                {
                    int num48 = _settings.Width / 2;
                    bool flag7 = false;
                    while (!flag7 && num48 > 0)
                    {
                        num48--;
                        int num49 = _random.Next(25, _settings.Width - 25);
                        int num50 = _random.Next(15, (int)_region._worldSurface);
                        if (!Cell(num49, num50).HasTile && (Cell(num49, num50).WallType == 2 || Cell(num49, num50).WallType == 40))
                        {
                            for (; !Cell(num49, num50 + 1).HasTile && num50 < _settings.Height - 5; num50++)
                            {
                            }
                            int num51 = _random.Next(2);
                            int num52 = _random.Next(11);
                            if (num51 == 1)
                            {
                                num52 = _random.Next(5);
                            }
                            if (Cell(num49, num50 + 1).TileType == 147 || Cell(num49, num50 + 1).TileType == 161 || Cell(num49, num50 + 1).TileType == 162)
                            {
                                if (num51 == 0 && num52 < 12)
                                {
                                    num52 += 36;
                                }
                                if (num51 == 1 && num52 >= 20)
                                {
                                    num52 += 6;
                                }
                                if (num51 == 1 && num52 < 6)
                                {
                                    num52 += 25;
                                }
                            }
                            if (Cell(num49, num50 + 1).TileType == 2 && num51 == 1)
                            {
                                num52 = _random.Next(38, 41);
                            }
                            if (Cell(num49, num50 + 1).TileType == 151 || Cell(num49, num50 + 1).TileType == 274)
                            {
                                if (num51 == 0)
                                {
                                    num52 = _random.Next(12, 28);
                                }
                                if (num51 == 1)
                                {
                                    num52 = _random.Next(12, 19);
                                }
                            }
                            if ((Cell(num49, num50).LiquidAmount != byte.MaxValue || Cell(num49, num50 + 1).TileType != 53 || Cell(num49, num50).WallType != 0) && !_settings.StructureRules.IsDungeonWall(Cell(num49, num50).WallType) && Cell(num49, num50 + 1).TileType != 30 && Cell(num49, num50 + 1).TileType != 19 && Cell(num49, num50 + 1).TileType != 41 && Cell(num49, num50 + 1).TileType != 43 && Cell(num49, num50 + 1).TileType != 44 && Cell(num49, num50 + 1).TileType != 481 && Cell(num49, num50 + 1).TileType != 482 && Cell(num49, num50 + 1).TileType != 483 && Cell(num49, num50 + 1).TileType != 45 && Cell(num49, num50 + 1).TileType != 46 && Cell(num49, num50 + 1).TileType != 47 && Cell(num49, num50 + 1).TileType != 175 && Cell(num49, num50 + 1).TileType != 176 && Cell(num49, num50 + 1).TileType != 177 && Cell(num49, num50 + 1).TileType != 25 && Cell(num49, num50 + 1).TileType != 203)
                            {
                                flag7 = PlaceLatePile(num49, num50, num52, num51, 185);
                            }
                        }
                    }
                }
                FramingPiles = false;
                _smoothFrameTables = null;
                _lateSolid[190] = true;
                _lateSolid[192] = true;
                _lateSolid[196] = true;
                _lateSolid[189] = true;
                _lateSolid[202] = true;
                _lateSolid[225] = true;
                _lateSolid[460] = true;
                _lateSolid[138] = true;
        }
        internal bool FramingPiles { get; private set; }
        private bool _destroyingPile;

        private void FramePileSquare(int x, int y)
        {
            for (int col = x - 1; col <= x + 1; col++)
                for (int row = y - 1; row <= y + 1; row++)
                    SmoothFrame(col, row, col == x && row == y);
        }

        private void CheckLargePile(int x, int y)
        {
            TileSnapshot part = Cell(x, y);
            int style = part.FrameX / 54;
            int left = x - part.FrameX % 54 / 18;
            int top = y - part.FrameY % 36 / 18;
            int height = part.TileType == 14 && style == 25 ? 1 : 2;
            bool valid = true;
            bool grass = false;
            for (int col = left; col < left + 3; col++)
            {
                TileSnapshot ground = Cell(col, top + height);
                ushort floor = ground.TileType;
                valid &= PileFloor(ground);
                grass |= floor is 2 or 477 or 492;
                valid &= (part.TileType, style) switch
                {
                    (186, >= 26 and <= 31) => TileID.Sets.Snow[floor] || TileID.Sets.Conversion.Ice[floor] || floor is 162 or 224,
                    (186, >= 32 and <= 34) => TileID.Sets.Mud[floor] || floor == 70,
                    (187, <= 5) => TileID.Sets.Mud[floor] || floor is 60 or 226,
                    (187, >= 6 and <= 8) => floor is 57 or 58 or 75 or 76,
                    (187, >= 29 and <= 34) => TileID.Sets.Conversion.Sand[floor] || TileID.Sets.Conversion.HardenedSand[floor] || TileID.Sets.Conversion.Sandstone[floor],
                    _ => true
                };
                for (int row = top; row < top + height; row++)
                {
                    TileSnapshot other = Cell(col, row);
                    valid &= other.HasTile && other.TileType == part.TileType && other.FrameX == style * 54 + (col - left) * 18 && other.FrameY == (row - top) * 18 + part.FrameY / 36 * 36;
                }
            }
            if (!_destroyingPile && part.TileType == 187 && style is >= 14 and <= 16 && !grass)
                for (int col = left; col < left + 3; col++)
                    for (int row = top; row < top + 2; row++)
                    {
                        ref TileSnapshot other = ref Cell(col, row, true);
                        other.FrameX -= 378;
                        other.TileType = 186;
                    }
            if (!_destroyingPile && !valid)
            {
                _destroyingPile = true;
                for (int col = left; col < left + 3; col++)
                    for (int row = top; row < top + 3; row++)
                    {
                        TileSnapshot old = Cell(col, row);
                        if (!old.HasTile || old.TileType != part.TileType) continue;
                        KillPileNeighbor(col, row);
                    }
                if (_version == ChunkGenerator.RegionalSettleLiquidsAgainVersion && part.TileType == 186 && part.FrameX is >= 864 and <= 1170)
                {
                    // Check3x2 在建图期仍计算钱币堆掉落的数量。
                    if (part.FrameX <= 954)
                    {
                        for (int amount = 20; amount <= 40; amount += 10) _random.Next(amount, 100);
                        for (int amount = 20; amount <= 40; amount += 10)
                            if (_random.Next(3) != 0) _random.Next(amount, 100);
                        for (int chance = 2; chance <= 5; chance++)
                            for (int amount = 20; amount <= 40; amount += 10)
                                if (_random.Next(chance) == 0) _random.Next(amount, 100);
                    }
                    else
                    {
                        int scale = part.FrameX <= 1062 ? 10 : 1;
                        int limit = scale == 10 ? 100 : 7;
                        _random.Next(scale, limit);
                        for (int chance = 2; chance <= 5; chance++)
                            if (_random.Next(chance) == 0) _random.Next(chance * scale, limit);
                    }
                }
                _destroyingPile = false;
                for (int col = left - 1; col < left + 4; col++)
                    for (int row = top - 1; row < top + 4; row++) SmoothFrame(col, row);
            }
        }

        private bool PileFloor(TileSnapshot ground) => ground.HasTile && !ground.Inactive && !ground.HalfBlock &&
            ((_latePassSolid?[ground.TileType] ?? LateSolid(ground.TileType)) || _settings.StructureRules.IsSolidTop(ground.TileType)) &&
            (ground.Slope is not (1 or 2) || TileID.Sets.Platforms[ground.TileType] && ground.FrameX / 18 is (>= 0 and <= 7) or (>= 12 and <= 16) or 25 or 26);

        private void KillPileNeighbor(int x, int y)
        {
            ref TileSnapshot tile = ref Cell(x, y, true);
            tile.HasTile = tile.HalfBlock = tile.Inactive = tile.InvisibleBlock = tile.FullbrightBlock = false;
            tile.TileType = tile.TileFrameNumber = tile.TileColor = tile.Slope = 0;
            tile.FrameX = tile.FrameY = -1;
            FramePileSquare(x, y);
        }

        internal void FramePileObject(int x, int y)
        {
            TileSnapshot part = Cell(x, y);
            int type = part.TileType;
            if (type is 14 or 186 or 187 && !_destroyingPile) CheckLargePile(x, y);
            else if (type == 178) FrameExposedGem(x, y);
            else if (type == 165) CheckStoneDecoration(x, y);
            else if (type is 484 or 485 && !_destroyingPile) CheckUnderworldDesertObject(x, y);
            else if (type == 135 && !PileFloor(Cell(x, y + 1))) KillPileNeighbor(x, y);
            else if (type == 19) FrameHellNeighbor(x, y, 0);
            else if (type == 443 && !_destroyingPile) FramePileGeyser(x, y);
            else if (type == 15 && !_destroyingPile)
            {
                int styleY = part.FrameY / 40 * 40, top = part.FrameY % 40 == 18 ? y - 1 : y;
                TileSnapshot upper = Cell(x, top), lower = Cell(x, top + 1), floor = Cell(x, top + 2);
                bool intact = upper.TileType == type && lower.TileType == type && upper.FrameY == styleY && lower.FrameY == styleY + 18;
                if (!intact || !PileFloor(floor) && !_settings.StructureRules.IsPlatform(floor.TileType))
                {
                    _destroyingPile = true;
                    if (upper.HasTile && upper.TileType == type) KillPileNeighbor(x, top);
                    if (lower.HasTile && lower.TileType == type) KillPileNeighbor(x, top + 1);
                    _destroyingPile = false;
                }
            }
            else if (type is 12 or 639 && !_destroyingPile)
            {
                int left = part.FrameX is 0 or 36 ? x : x - 1, top = part.FrameY == 0 ? y : y - 1;
                bool intact = PileFloor(Cell(left, top + 2)) && PileFloor(Cell(left + 1, top + 2));
                for (int index = 0; intact && index < 4; index++)
                {
                    TileSnapshot cell = Cell(left + index / 2, top + index % 2);
                    intact = cell.HasTile && !cell.Inactive && cell.TileType == type;
                }
                if (!intact)
                {
                    _destroyingPile = true;
                    for (int index = 0; index < 4; index++)
                    {
                        int col = left + index / 2, row = top + index % 2;
                        TileSnapshot cell = Cell(col, row);
                        if (cell.HasTile && cell.TileType == type) KillPileNeighbor(col, row);
                    }
                    _destroyingPile = false;
                }
            }
            else if (type is 240 or 440 && !_destroyingPile)
            {
                int left = x - part.FrameX / 18 % 3, top = y - part.FrameY / 18 % 3;
                int frameX = part.FrameX / 54 * 54, frameY = part.FrameY / 54 * 54;
                bool intact = true;
                for (int dx = 0; dx < 3 && intact; dx++)
                    for (int dy = 0; dy < 3 && intact; dy++)
                    {
                        TileSnapshot cell = Cell(left + dx, top + dy);
                        intact = cell.HasTile && cell.TileType == type && cell.WallType != 0 &&
                            cell.FrameX == frameX + dx * 18 && cell.FrameY == frameY + dy * 18;
                    }
                if (!intact)
                {
                    _destroyingPile = true;
                    for (int index = 0; index < 9; index++)
                    {
                        int col = left + index / 3, row = top + index % 3;
                        TileSnapshot cell = Cell(col, row);
                        if (cell.HasTile && cell.TileType == type) KillPileNeighbor(col, row);
                    }
                    _destroyingPile = false;
                }
            }
            else if (type is 10 or 28 or 105 && !_destroyingPile)
            {
                int width = type == 10 ? 1 : 2;
                int height = type == 28 ? 2 : 3;
                int left = x - part.FrameX / 18 % width;
                int top = y - Cell(left, y).FrameY / 18 % height;
                short referenceX = Cell(left, y).FrameX;
                int referenceY = Cell(left, y).FrameY / (height * 18) * height * 18;
                bool valid = type != 10 || LateSupport(left, top - 1) && !_settings.StructureRules.IsSolidTop(Cell(left, top - 1).TileType);
                for (int col = left; col < left + width; col++)
                {
                    TileSnapshot ground = Cell(col, top + height);
                    valid &= type == 105 ? PileFloor(ground) : LateSupport(col, top + height) && (type != 10 || !_settings.StructureRules.IsSolidTop(ground.TileType));
                    for (int row = top; row < top + height; row++)
                    {
                        TileSnapshot cell = Cell(col, row);
                        valid &= cell.HasTile && cell.TileType == type && (type == 10 || cell.FrameY == referenceY + (row - top) * 18 &&
                            (type == 28 ? cell.FrameX / 18 % 2 == col - left : cell.FrameX == referenceX + (col - left) * 18));
                    }
                }
                if (!valid)
                {
                    _destroyingPile = true;
                    for (int k = 0; k < width * height; k++)
                    {
                        int col = left + (type == 105 ? k % width : k / height);
                        int row = top + (type == 105 ? k / width : k % height);
                        TileSnapshot cell = Cell(col, row);
                        if (cell.HasTile && (type == 10 || cell.TileType == type)) KillPileNeighbor(col, row);
                    }
                    _destroyingPile = false;
                }
            }
        }

        private void FramePileGeyser(int x, int y)
        {
            TileSnapshot part = Cell(x, y);
            int style = part.FrameX / 36;
            int left = x - part.FrameX / 18 % 2;
            bool intact = true, floor = true, ceiling = true;
            for (int col = left; col < left + 2; col++)
            {
                TileSnapshot cell = Cell(col, y), below = Cell(col, y + 1), above = Cell(col, y - 1);
                intact &= cell.HasTile && cell.TileType == 443 && cell.FrameY == 0 && cell.FrameX == style * 36 + (col - left) * 18;
                bool flat = LateSolid(below.TileType) && !_settings.StructureRules.IsSolidTop(below.TileType);
                int variant = below.FrameX / 18;
                bool top = TileID.Sets.Platforms[below.TileType] ? !below.HalfBlock && variant is >= 0 and <= 7 || variant is >= 12 and <= 16 or 25 or 26 : LateSolid(below.TileType) && _settings.StructureRules.IsSolidTop(below.TileType);
                floor &= below.HasTile && !below.Inactive && (flat && (!below.HalfBlock && below.Slope == 0 && _settings.StructureRules.AllowsAttachment(below.TileType) || below.Slope is 3 or 4) || top);
                ceiling &= above.HasTile && !above.Inactive && !TileID.Sets.NotReallySolid[above.TileType] && above.Slope is not (3 or 4) &&
                    (LateSolid(above.TileType) && !_settings.StructureRules.IsSolidTop(above.TileType) || above.HalfBlock || above.Slope is 1 or 2);
            }
            if (intact && (floor || ceiling))
            {
                int frame = floor ? style / 2 * 36 : (style - 2) / 2 * 36 + 72;
                for (int col = left; col < left + 2; col++) Cell(col, y, true).FrameX = (short)(frame + (col - left) * 18);
            }
            else
            {
                _destroyingPile = true;
                for (int col = left; col < left + 2; col++)
                    if (Cell(col, y).HasTile && Cell(col, y).TileType == 443) KillPileNeighbor(col, y);
                _destroyingPile = false;
                for (int col = left - 1; col <= left + 2; col++)
                    for (int row = y - 1; row <= y + 1; row++) SmoothFrame(col, row);
            }
        }

        private bool PlaceLatePile(int x, int y, int style, int rowStyle, ushort type)
                {
                    int width = rowStyle == 1 ? 2 : 1;
                    bool valid = Cell(x, y).LiquidKind != LiquidKind.Lava;
                    for (int col = x; col < x + width; col++) valid &= !Cell(col, y).HasTile && LateSupport(col,y+1);
                    if (valid)
                        for (int offset = 0; offset < width; offset++)
                        {
                            ref TileSnapshot tile = ref StructureTile(x + offset, y);
                            tile.HasTile = true;
                            tile.TileType = type;
                            tile.FrameX = (short)((style * width + offset) * 18);
                            tile.FrameY = (short)(rowStyle * 18);
                        }
                 return valid;
        }
    }
}
