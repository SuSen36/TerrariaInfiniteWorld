using System;
using System.Drawing;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private bool _treePassageOpen;
        internal int LivingRoomMinX { get; private set; }
        internal int LivingRoomMaxX { get; private set; }

        private void GenerateLivingTrees()
        {
            _ = _region._mountains.Value;
            double scale = _settings.Width / 4200.0;
            int count = _random.Next(0, (int)(2.0 * scale) + 1);
            if (count == 0 && _random.Next(2) == 0) count++;
            if (_settings.Drunk) count += (int)(2.0 * scale);
            else if (_settings.Anniversary) count += (int)(3.0 * scale);
            else if (_settings.Remix) count += (int)(2.0 * scale);

            for (int tree = 0; tree < count; tree++)
            {
                int attempts = 0;
                bool finished = false;
                while (!finished)
                {
                    finished = ++attempts > _settings.Width / 2;
                    int x = _random.Next(BeachDistance, _settings.Width - BeachDistance);
                    if (_settings.Anniversary && !_settings.Remix)
                        x = _random.Next((int)(_settings.Width * 0.15), (int)(_settings.Width * 0.85f));
                    if (Math.Abs(x - _settings.Width / 2) < 200) continue;
                    int y = 0;
                    while (!Cell(x, y).HasTile && y < _region._worldSurface) y++;
                    if (Cell(x, y).TileType != 0 || --y <= 150 || !TreeSiteClear(x, y)) continue;
                    bool nearCave = false;
                    foreach ((int caveX, int _) in _region._webMountCaves) nearCave |= Math.Abs(caveX - x) < 50;
                    if (nearCave) continue;
                    finished = GrowLivingTree(x, y);
                    if (!finished) continue;

                    for (int direction = -1; direction <= 1; direction += 2)
                    {
                        int patchX = x;
                        int neighbors = _random.Next(4);
                        if (_settings.Drunk || _settings.Anniversary) neighbors += _random.Next(2, 5);
                        else if (_settings.Remix) neighbors += _random.Next(1, 6);
                        for (int n = 0; n < neighbors; n++)
                        {
                            patchX += _random.Next(13, 31) * direction;
                            if (Math.Abs(patchX - _settings.Width / 2) < 200) continue;
                            int patchY = y;
                            if (Cell(patchX, patchY).HasTile)
                                while (Cell(patchX, patchY).HasTile) patchY--;
                            else
                            {
                                while (!Cell(patchX, patchY).HasTile) patchY++;
                                patchY--;
                            }
                            // 母本复查主树周围的禁用砖，随后才尝试旁树的新落点。
                            if (TreeSiteClear(x, y)) GrowLivingTree(patchX, patchY, patch: true);
                        }
                    }
                    break;
                }
            }
        }

        private bool TreeSiteClear(int x, int y)
        {
            bool clear = true;
            for (int col = x - 50; col < x + 50 && clear; col++)
                for (int row = y - 50; row < y + 50; row++)
                {
                    ref TileSnapshot tile = ref Cell(col, row);
                    if (!tile.HasTile || tile.TileType is not (41 or 43 or 44 or 189 or 196 or 460 or 481 or 482 or 483)) continue;
                    clear = false;
                    break;
                }
            return clear;
        }

        private bool GrowLivingTree(int i, int j, bool patch = false)
        {
            int num = 0;
            int[] array = new int[1000];
            int[] array2 = new int[1000];
            int[] array3 = new int[1000];
            int[] array4 = new int[1000];
            int num2 = 0;
            int[] array5 = new int[2000];
            int[] array6 = new int[2000];
            bool[] array7 = new bool[2000];
            if (!TreeSolid(i, j + 1))
            {
                return false;
            }
            if (Cell(i, j).HasTile)
            {
                return false;
            }
            TileSnapshot baseTile = Cell(i, j + 1);
            if (baseTile.TileType != 0 && baseTile.TileType != 2 && baseTile.TileType != 1 && baseTile.TileType != 40 && !_settings.StructureRules.IsOre(baseTile.TileType) && (!_settings.Remix || !_settings.NotTheBees || (baseTile.TileType != 60 && baseTile.TileType != 59)))
            {
                return false;
            }
            if (j < 150)
            {
                return false;
            }
            int num3 = i - _random.Next(2, 3);
            int num4 = i + _random.Next(2, 3);
            if (_random.Next(5) == 0)
            {
                if (_random.Next(2) == 0)
                {
                    num3--;
                }
                else
                {
                    num4++;
                }
            }
            int num5 = num4 - num3;
            bool flag = num5 >= 4;
            int num6 = i - 50;
            int num7 = i + 50;
            if (patch)
            {
                num6 = i - 20;
                num7 = i + 20;
                num3 = i - _random.Next(1, 3);
                num4 = i + _random.Next(1, 3);
                flag = num5 >= 4;
            }
            for (int k = num6; k <= num7; k++)
            {
                for (int l = 5; l < j - 5; l++)
                {
                    TileSnapshot tile = Cell(k, l);
                    if (tile.HasTile)
                    {
                        if (!patch)
                        {
                            return false;
                        }
                        int type = tile.TileType;
                        if (type != 2 && type != 0 && type != 1 && type != 191 && type != 192)
                        {
                            return false;
                        }
                    }
                }
            }
            int num8 = num3;
            int num9 = num4;
            int minl = num3;
            int minr = num4;
            bool flag2 = true;
            int num10 = _random.Next(-8, -4);
            int num11 = _random.Next(2);
            int num12 = j;
            int num13 = _random.Next(5, 15);
            _structureBounds = new Rectangle(i, j, 1, 1);
            _treePassageOpen = true;
            while (flag2)
            {
                num10++;
                if (num10 > num13)
                {
                    num13 = _random.Next(5, 15);
                    num10 = 0;
                    array2[num] = num12 + _random.Next(5);
                    if (_random.Next(5) == 0)
                    {
                        num11 = ((num11 == 0) ? 1 : 0);
                    }
                    if (num11 == 0)
                    {
                        array3[num] = -1;
                        array[num] = num3;
                        array4[num] = num4 - num3;
                        if (_random.Next(2) == 0)
                        {
                            num3++;
                        }
                        num8++;
                        num11 = 1;
                    }
                    else
                    {
                        array3[num] = 1;
                        array[num] = num4;
                        array4[num] = num4 - num3;
                        if (_random.Next(2) == 0)
                        {
                            num4--;
                        }
                        num9--;
                        num11 = 0;
                    }
                    if (num8 == num9)
                    {
                        flag2 = false;
                    }
                    num++;
                }
                for (int m = num3; m <= num4; m++)
                {
                    StructureTile(m, num12).TileType = 191;
                    StructureTile(m, num12).HasTile = true;
                    StructureTile(m, num12).HalfBlock = false;
                }
                num12--;
            }
            for (int n = 0; n < num - 1; n++)
            {
                int num14 = array[n] + array3[n];
                int num15 = array2[n];
                int num16 = (int)((double)array4[n] * (1.0 + (double)_random.Next(20, 30) * 0.1));
                StructureTile(num14, num15 + 1).TileType = 191;
                StructureTile(num14, num15 + 1).HasTile = true;
                StructureTile(num14, num15 + 1).HalfBlock = false;
                int num17 = _random.Next(3, 5);
                while (num16 > 0)
                {
                    num16--;
                    StructureTile(num14, num15).TileType = 191;
                    StructureTile(num14, num15).HasTile = true;
                    StructureTile(num14, num15).HalfBlock = false;
                    if (_random.Next(10) == 0)
                    {
                        num15 = ((_random.Next(2) != 0) ? (num15 + 1) : (num15 - 1));
                    }
                    else
                    {
                        num14 += array3[n];
                    }
                    if (num17 > 0)
                    {
                        num17--;
                    }
                    else if (_random.Next(2) == 0)
                    {
                        num17 = _random.Next(2, 5);
                        if (_random.Next(2) == 0)
                        {
                            StructureTile(num14, num15).TileType = 191;
                            StructureTile(num14, num15).HasTile = true;
                            StructureTile(num14, num15).HalfBlock = false;
                            StructureTile(num14, num15 - 1).TileType = 191;
                            StructureTile(num14, num15 - 1).HasTile = true;
                            StructureTile(num14, num15 - 1).HalfBlock = false;
                            array5[num2] = num14;
                            array6[num2] = num15;
                            num2++;
                        }
                        else
                        {
                            StructureTile(num14, num15).TileType = 191;
                            StructureTile(num14, num15).HasTile = true;
                            StructureTile(num14, num15).HalfBlock = false;
                            StructureTile(num14, num15 + 1).TileType = 191;
                            StructureTile(num14, num15 + 1).HasTile = true;
                            StructureTile(num14, num15 + 1).HalfBlock = false;
                            array5[num2] = num14;
                            array6[num2] = num15;
                            num2++;
                        }
                    }
                    if (num16 == 0)
                    {
                        array5[num2] = num14;
                        array6[num2] = num15;
                        num2++;
                    }
                }
            }
            int num18 = (num3 + num4) / 2;
            int num19 = num12;
            int num20 = _random.Next(num5 * 3, num5 * 5);
            int num21 = 0;
            int num22 = 0;
            while (num20 > 0)
            {
                StructureTile(num18, num19).TileType = 191;
                StructureTile(num18, num19).HasTile = true;
                StructureTile(num18, num19).HalfBlock = false;
                if (num21 > 0)
                {
                    num21--;
                }
                if (num22 > 0)
                {
                    num22--;
                }
                for (int num23 = -1; num23 < 2; num23++)
                {
                    if (num23 == 0 || ((num23 >= 0 || num21 != 0) && (num23 <= 0 || num22 != 0)) || _random.Next(2) != 0)
                    {
                        continue;
                    }
                    int num24 = num18;
                    int num25 = num19;
                    int num26 = _random.Next(num5, num5 * 3);
                    if (num23 < 0)
                    {
                        num21 = _random.Next(3, 5);
                    }
                    if (num23 > 0)
                    {
                        num22 = _random.Next(3, 5);
                    }
                    int num27 = 0;
                    while (num26 > 0)
                    {
                        num26--;
                        num24 += num23;
                        StructureTile(num24, num25).TileType = 191;
                        StructureTile(num24, num25).HasTile = true;
                        StructureTile(num24, num25).HalfBlock = false;
                        if (num26 == 0)
                        {
                            array5[num2] = num24;
                            array6[num2] = num25;
                            array7[num2] = true;
                            num2++;
                        }
                        if (_random.Next(5) == 0)
                        {
                            num25 = ((_random.Next(2) != 0) ? (num25 + 1) : (num25 - 1));
                            StructureTile(num24, num25).TileType = 191;
                            StructureTile(num24, num25).HasTile = true;
                            StructureTile(num24, num25).HalfBlock = false;
                        }
                        if (num27 > 0)
                        {
                            num27--;
                        }
                        else if (_random.Next(3) == 0)
                        {
                            num27 = _random.Next(2, 4);
                            int num28 = num24;
                            int num29 = num25;
                            num29 = ((_random.Next(2) != 0) ? (num29 + 1) : (num29 - 1));
                            StructureTile(num28, num29).TileType = 191;
                            StructureTile(num28, num29).HasTile = true;
                            StructureTile(num28, num29).HalfBlock = false;
                            array5[num2] = num28;
                            array6[num2] = num29;
                            array7[num2] = true;
                            num2++;
                            array5[num2] = num28 + _random.Next(-5, 6);
                            array6[num2] = num29 + _random.Next(-5, 6);
                            array7[num2] = true;
                            num2++;
                        }
                    }
                }
                array5[num2] = num18;
                array6[num2] = num19;
                num2++;
                if (_random.Next(4) == 0)
                {
                    num18 = ((_random.Next(2) != 0) ? (num18 + 1) : (num18 - 1));
                    StructureTile(num18, num19).TileType = 191;
                    StructureTile(num18, num19).HasTile = true;
                    StructureTile(num18, num19).HalfBlock = false;
                }
                num19--;
                num20--;
            }
            for (int num30 = minl; num30 <= minr; num30++)
            {
                int num31 = _random.Next(1, 6);
                int num32 = j + 1;
                while (num31 > 0)
                {
                    if (TreeSolid(num30, num32))
                    {
                        num31--;
                    }
                    StructureTile(num30, num32).TileType = 191;
                    StructureTile(num30, num32).HasTile = true;
                    StructureTile(num30, num32).HalfBlock = false;
                    num32++;
                }
                int num33 = num32;
                int num34 = _random.Next(2, num5 + 1);
                for (int num35 = 0; num35 < num34; num35++)
                {
                    num32 = num33;
                    int num36 = (minl + minr) / 2;
                    int num37 = 0;
                    int num38 = 1;
                    num37 = ((num30 >= num36) ? 1 : (-1));
                    if (num30 == num36 || (num5 > 6 && (num30 == num36 - 1 || num30 == num36 + 1)))
                    {
                        num37 = 0;
                    }
                    int num39 = num37;
                    int num40 = num30;
                    num31 = _random.Next((int)((double)num5 * 3.5), num5 * 6);
                    while (num31 > 0)
                    {
                        num31--;
                        num40 += num37;
                        if (Cell(num40, num32).WallType != 244)
                        {
                            StructureTile(num40, num32).TileType = 191;
                            StructureTile(num40, num32).HasTile = true;
                            StructureTile(num40, num32).HalfBlock = false;
                        }
                        num32 += num38;
                        if (Cell(num40, num32).WallType != 244)
                        {
                            StructureTile(num40, num32).TileType = 191;
                            StructureTile(num40, num32).HasTile = true;
                            StructureTile(num40, num32).HalfBlock = false;
                        }
                        if (!Cell(num40, num32 + 1).HasTile)
                        {
                            num37 = 0;
                            num38 = 1;
                        }
                        if (_random.Next(3) == 0)
                        {
                            num37 = ((num39 >= 0) ? ((num39 <= 0) ? _random.Next(-1, 2) : ((num37 == 0) ? 1 : 0)) : ((num37 == 0) ? (-1) : 0));
                        }
                        if (_random.Next(3) == 0)
                        {
                            num38 = ((num38 == 0) ? 1 : 0);
                        }
                    }
                }
            }
            if (_settings.Remix)
            {
                num2 = 0;
            }
            for (int num41 = 0; num41 < num2; num41++)
            {
                int num42 = _random.Next(5, 8);
                num42 = (int)((double)num42 * (1.0 + (double)num5 * 0.05));
                if (array7[num41])
                {
                    num42 = _random.Next(6, 12) + num5;
                }
                int num43 = array5[num41] - num42 * 2;
                int num44 = array5[num41] + num42 * 2;
                int num45 = array6[num41] - num42 * 2;
                int num46 = array6[num41] + num42 * 2;
                double num47 = 2.0 - (double)_random.Next(5) * 0.1;
                for (int num48 = num43; num48 <= num44; num48++)
                {
                    for (int num49 = num45; num49 <= num46; num49++)
                    {
                        if (Cell(num48, num49).TileType == 191)
                        {
                            continue;
                        }
                        if (array7[num41])
                        {
                            double dx = array5[num41] - num48, dy = array6[num41] - num49;
                            if (dx * dx + dy * dy < num42 * 0.9 * (num42 * 0.9))
                            {
                                StructureTile(num48, num49).TileType = 192;
                                StructureTile(num48, num49).HasTile = true;
                                StructureTile(num48, num49).HalfBlock = false;
                            }
                        }
                        else if ((double)Math.Abs(array5[num41] - num48) + (double)Math.Abs(array6[num41] - num49) * num47 < (double)num42)
                        {
                            StructureTile(num48, num49).TileType = 192;
                            StructureTile(num48, num49).HasTile = true;
                            StructureTile(num48, num49).HalfBlock = false;
                        }
                    }
                    if (_random.Next(30) == 0)
                    {
                        int num50 = num45;
                        if (!Cell(num48, num50).HasTile)
                        {
                            for (; !Cell(num48, num50 + 1).HasTile && num50 < num46; num50++)
                            {
                            }
                            if (Cell(num48, num50 + 1).TileType == 192)
                            {
                                PlaceStructureObject(num48, num50, 187, _random.Next(50, 52));
                            }
                        }
                    }
                    if (array7[num41] || _random.Next(15) != 0)
                    {
                        continue;
                    }
                    int num51 = num46;
                    int num52 = num51 + 100;
                    if (Cell(num48, num51).HasTile)
                    {
                        continue;
                    }
                    for (; !Cell(num48, num51 + 1).HasTile && num51 < num52; num51++)
                    {
                    }
                    if (Cell(num48, num51 + 1).TileType == 192)
                    {
                        continue;
                    }
                    if (_random.Next(2) == 0)
                    {
                        PlaceStructureObject(num48, num51, 187, _random.Next(47, 50));
                        continue;
                    }
                    int num53 = _random.Next(2);
                    int x = 72;
                    if (num53 == 1)
                    {
                        x = _random.Next(59, 62);
                    }
                    PlaceStructurePile(num48, num51, x, num53, 185);
                }
            }
            if (flag)
            {
                bool flag3 = false;
                for (int num54 = j; num54 < j + 20 && !((double)num54 >= _region._worldSurface - 2.0); num54++)
                {
                    for (int num55 = minl; num55 <= minr; num55++)
                    {
                        if (Cell(num55, num54).WallType == 0 && !TreeSolid(num55, num54))
                        {
                            flag3 = true;
                        }
                    }
                }
                if (!flag3)
                {
                    GrowLivingTree_MakePassage(j, num5, ref minl, ref minr, patch);
                }
            }
            PlacedStructures.Add((StructureType.LivingTree, i, j, _structureBounds));
            _treePassageOpen = false;
            return true;
        }

        private bool GrowLivingTree_HorizontalTunnel(int i, int j)
        {
            int num = i;
            int num2 = i;
            int num3 = 80;
            bool flag = false;
            int num4 = 1;
            if (_random.Next(2) == 0)
            {
                num4 *= -1;
            }
            for (int k = 0; k < 2; k++)
            {
                flag = false;
                if (num == i && num4 > 0)
                {
                    for (int l = i + 5; l < i + num3; l++)
                    {
                        if (l < 10 || l >= _settings.Width - 10 || j < 10 || j >= _settings.Height - 10)
                        {
                            return false;
                        }
                        if ((double)j < _region._worldSurface)
                        {
                            for (int m = j - 7; m <= j + 7 && Cell(l, m).WallType != 0; m++)
                            {
                            }
                        }
                        if (Cell(l, j).TileType == 48)
                        {
                            flag = true;
                            break;
                        }
                        if (Cell(l, j).TileType == 191)
                        {
                            for (int n = j - 2; n <= j; n++)
                            {
                                if (Cell(l + 2, n).WallType != 244)
                                {
                                    flag = true;
                                }
                            }
                            if (!flag)
                            {
                                k = 2;
                                num2 = l + 2;
                            }
                            break;
                        }
                        if (Cell(l, j).HasTile)
                        {
                            continue;
                        }
                        bool flag2 = true;
                        for (int num5 = j - 2; num5 <= j; num5++)
                        {
                            if ((double)j < _region._worldSurface + 3.0 && (Cell(l + 1, num5).WallType == 0 || Cell(l + 2, num5).WallType == 0 || Cell(l + 3, num5).WallType == 0))
                            {
                                return false;
                            }
                            if (Cell(l, num5).HasTile || Cell(l + 1, num5).HasTile || Cell(l + 2, num5).HasTile)
                            {
                                flag2 = false;
                            }
                        }
                        if (flag2)
                        {
                            k = 2;
                            num2 = l;
                            break;
                        }
                    }
                }
                flag = false;
                if (num2 == i && num4 < 0)
                {
                    for (int num6 = i - 5; num6 > i - num3; num6--)
                    {
                        if (num6 < 10 || num6 >= _settings.Width - 10 || j < 10 || j >= _settings.Height - 10)
                        {
                            return false;
                        }
                        if ((double)j < _region._worldSurface)
                        {
                            for (int num7 = j - 7; num7 <= j + 7 && Cell(num6, num7).WallType != 0; num7++)
                            {
                            }
                        }
                        if (Cell(num6, j).TileType == 48)
                        {
                            flag = true;
                            break;
                        }
                        if (Cell(num6, j).TileType == 191)
                        {
                            for (int num8 = j - 2; num8 <= j; num8++)
                            {
                                if (Cell(num6 - 3, num8).WallType != 244)
                                {
                                    flag = true;
                                }
                            }
                            if (!flag)
                            {
                                k = 2;
                                num = num6 - 2;
                            }
                            break;
                        }
                        if (!Cell(num6, j).HasTile)
                        {
                            bool flag3 = true;
                            for (int num9 = j - 2; num9 <= j; num9++)
                            {
                                if ((double)j < _region._worldSurface + 3.0 && (Cell(num6 - 1, num9).WallType == 0 || Cell(num6 - 2, num9).WallType == 0 || Cell(num6 - 3, num9).WallType == 0))
                                {
                                    return false;
                                }
                                if (Cell(num6, num9).HasTile || Cell(num6 - 1, num9).HasTile || Cell(num6 - 2, num9).HasTile)
                                {
                                    flag3 = false;
                                }
                            }
                            if (flag3)
                            {
                                k = 2;
                                num = num6;
                                break;
                            }
                        }
                    }
                }
                num4 *= -1;
            }
            if (num == num2)
            {
                return false;
            }
            bool flag4 = false;
            bool flag5 = false;
            for (int num10 = j - 5; num10 <= j + 1; num10++)
            {
                for (int num11 = num; num11 <= num2; num11++)
                {
                    int num12 = 2;
                    if (Math.Abs(num11 - num2) > 3 && Math.Abs(num11 - num) > 3)
                    {
                        num12 = 4;
                    }
                    TileSnapshot tile = Cell(num11, num10);
                    if (tile.WallType != 244 && tile.TileType != 19 && tile.TileType != 15 && tile.TileType != 304 && tile.TileType != 21 && tile.TileType != 10)
                    {
                        if (!_settings.StructureRules.IsDungeonWall(tile.WallType) && (!tile.HasTile || (!_settings.StructureRules.IsDungeonWall(Cell(num11, num10 - 1).WallType) && !_settings.StructureRules.IsDungeonWall(Cell(num11, num10 + 1).WallType))))
                        {
                            StructureTile(num11, num10).HasTile = true;
                            StructureTile(num11, num10).TileType = 191;
                            StructureTile(num11, num10).HalfBlock = false;
                        }
                        if (Cell(num11, num10 - 1).TileType == 40)
                        {
                            StructureTile(num11, num10 - 1).TileType = 0;
                        }
                        if (Cell(num11, num10 + 1).TileType == 40)
                        {
                            StructureTile(num11, num10 + 1).TileType = 0;
                        }
                    }
                    if (num10 >= j - num12 && num10 <= j && Cell(num11, num10).TileType != 19 && Cell(num11, num10).TileType != 15 && Cell(num11, num10).TileType != 304 && Cell(num11, num10).TileType != 21 && Cell(num11, num10).TileType != 10 && Cell(num11, num10 - 1).TileType != 15 && Cell(num11, num10 - 1).TileType != 304 && Cell(num11, num10 - 1).TileType != 21 && Cell(num11, num10 - 1).TileType != 10 && Cell(num11, num10 + 1).TileType != 10)
                    {
                        if (!_settings.StructureRules.IsDungeonWall(Cell(num11, num10).WallType))
                        {
                            StructureTile(num11, num10).WallType = 244;
                        }
                        ref TileSnapshot drained = ref StructureTile(num11, num10);
                        drained.LiquidAmount = 0;
                        if (drained.LiquidKind == LiquidKind.Water) drained.LiquidKind = LiquidKind.None;
                        StructureTile(num11, num10).HasTile = false;
                    }
                    if (num10 != j)
                    {
                        continue;
                    }
                    int style = 7;
                    if (_settings.StructureRules.IsDungeonWall(Cell(num11, num10).WallType) || _settings.StructureRules.IsDungeonWall(Cell(num11, num10 - 1).WallType) || _settings.StructureRules.IsDungeonWall(Cell(num11, num10 - 2).WallType))
                    {
                        style = 13;
                    }
                    if (num11 <= num + 4 && !flag4)
                    {
                        if (Cell(num11 - 1, num10).TileType == 10 || Cell(num11 + 1, num10).TileType == 10)
                        {
                            flag4 = true;
                        }
                        else if (_random.Next(3) == 0)
                        {
                            PlaceStructureObject(num11, num10, 10, style);
                            if (Cell(num11, num10).TileType == 10)
                            {
                                flag4 = true;
                            }
                        }
                    }
                    if (num11 < num2 - 4 || flag5)
                    {
                        continue;
                    }
                    if (Cell(num11 - 1, num10).TileType == 10 || Cell(num11 + 1, num10).TileType == 10)
                    {
                        flag5 = true;
                    }
                    else if (_random.Next(3) == 0)
                    {
                        PlaceStructureObject(num11, num10, 10, style);
                        if (Cell(num11, num10).TileType == 10)
                        {
                            flag5 = true;
                        }
                    }
                }
            }
            return true;
        }

        private void GrowLivingTree_MakePassage(int j, int W, ref int minl, ref int minr, bool noSecretRoom = false)
        {
            bool flag = noSecretRoom;
            int num = minl;
            int num2 = minr;
            bool flag2 = false;
            _ = (minl + minr) / 2;
            int num3 = 5;
            int num4 = j - 6;
            int num5 = 50;
            int num6 = _random.Next(400, 700);
            int num7 = 0;
            bool flag3 = true;
            int num8 = _random.Next(5, 16);
            while (num6 > 0)
            {
                num4++;
                num6--;
                num5--;
                int num9 = (minl + minr) / 2;
                if (!Cell(minl, num4).HasTile && Cell(minl, num4).WallType == 244 && !Cell(minr, num4).HasTile && Cell(minr, num4).WallType == 244)
                {
                    num6 = 0;
                    break;
                }
                int num10 = 1;
                if (num4 > j && W <= 4)
                {
                    num10++;
                }
                for (int i = minl - num10; i <= minr + num10; i++)
                {
                    if (_settings.StructureRules.IsDungeonWall(Cell(i, num4).WallType))
                    {
                        flag = true;
                        flag2 = true;
                    }
                    if (i > num9 - 2 && i <= num9 + 1)
                    {
                        if (num4 > j - 4)
                        {
                            if (Cell(i, num4).TileType != 19 && Cell(i, num4).TileType != 15 && Cell(i, num4).TileType != 304 && Cell(i, num4).TileType != 21 && Cell(i, num4).TileType != 10 && Cell(i, num4 - 1).TileType != 15 && Cell(i, num4 - 1).TileType != 304 && Cell(i, num4 - 1).TileType != 21 && Cell(i, num4 - 1).TileType != 10 && Cell(i, num4 + 1).TileType != 10)
                            {
                                StructureTile(i, num4).HasTile = false;
                            }
                            if (!_settings.StructureRules.IsDungeonWall(Cell(i, num4).WallType))
                            {
                                StructureTile(i, num4).WallType = 244;
                            }
                            if (!_settings.StructureRules.IsDungeonWall(Cell(i - 1, num4).WallType) && (Cell(i - 1, num4).WallType > 0 || (double)num4 >= _region._worldSurface))
                            {
                                StructureTile(i - 1, num4).WallType = 244;
                            }
                            if (!_settings.StructureRules.IsDungeonWall(Cell(i + 1, num4).WallType) && (Cell(i + 1, num4).WallType > 0 || (double)num4 >= _region._worldSurface))
                            {
                                StructureTile(i + 1, num4).WallType = 244;
                            }
                            if (num4 == j && i > num9 - 2 && i <= num9 + 1)
                            {
                                StructureTile(i, num4 + 1).HasTile = false;
                                PlaceStructureObject(i, num4 + 1, 19, 23);
                            }
                        }
                    }
                    else
                    {
                        if (Cell(i, num4).TileType != 15 && Cell(i, num4).TileType != 304 && Cell(i, num4).TileType != 21 && Cell(i, num4).TileType != 10 && Cell(i - 1, num4).TileType != 10 && Cell(i + 1, num4).TileType != 10)
                        {
                            if (!_settings.StructureRules.IsDungeonWall(Cell(i, num4).WallType))
                            {
                                StructureTile(i, num4).TileType = 191;
                                StructureTile(i, num4).HasTile = true;
                                StructureTile(i, num4).HalfBlock = false;
                            }
                            if (Cell(i - 1, num4).TileType == 40)
                            {
                                StructureTile(i - 1, num4).TileType = 0;
                            }
                            if (Cell(i + 1, num4).TileType == 40)
                            {
                                StructureTile(i + 1, num4).TileType = 0;
                            }
                        }
                        if (num4 <= j && num4 > j - 4 && i > minl - num10 && i <= minr + num10 - 1)
                        {
                            StructureTile(i, num4).WallType = 244;
                        }
                    }
                }
                num7++;
                if (num7 >= 6)
                {
                    num7 = 0;
                    int num11 = _random.Next(3);
                    if (num11 == 0)
                    {
                        num11 = -1;
                    }
                    if (flag3)
                    {
                        num11 = 2;
                    }
                    if (num11 == -1 && Cell(minl - num3, num4).WallType == 244)
                    {
                        num11 = 1;
                    }
                    else if (num11 == 1 && Cell(minr + num3, num4).WallType == 244)
                    {
                        num11 = -1;
                    }
                    if (num11 == 2)
                    {
                        flag3 = false;
                        int style = 23;
                        if (_settings.StructureRules.IsDungeonWall(Cell(minl, num4 + 1).WallType) || _settings.StructureRules.IsDungeonWall(Cell(minl + 1, num4 + 1).WallType) || _settings.StructureRules.IsDungeonWall(Cell(minl + 2, num4 + 1).WallType))
                        {
                            style = 12;
                        }
                        for (int k = minl; k <= minr; k++)
                        {
                            if (k > num9 - 2 && k <= num9 + 1)
                            {
                                StructureTile(k, num4 + 1).HasTile = false;
                                PlaceStructureObject(k, num4 + 1, 19, style);
                            }
                        }
                    }
                    else
                    {
                        minl += num11;
                        minr += num11;
                    }
                    if (noSecretRoom)
                    {
                        num8--;
                        if (num8 <= 0)
                        {
                            num8 = ((!GrowLivingTree_HorizontalTunnel(num9, num4)) ? _random.Next(2, 11) : _random.Next(5, 21));
                        }
                    }
                    if (num5 <= 0 && !flag)
                    {
                        flag = true;
                        GrowLivingTreePassageRoom(minl, minr, num4);
                    }
                }
                if (flag2)
                {
                    bool flag4 = true;
                    for (int l = minl; l <= minr; l++)
                    {
                        for (int m = num4 + 1; m <= num4 + 2; m++)
                        {
                            if (TreeSolid(l, m))
                            {
                                flag4 = false;
                            }
                        }
                    }
                    if (flag4)
                    {
                        num6 = 0;
                    }
                }
                else
                {
                    if (num5 > 0)
                    {
                        continue;
                    }
                    bool flag5 = true;
                    for (int n = minl; n <= minr; n++)
                    {
                        for (int num12 = num4 + 1; num12 <= num4 + 4; num12++)
                        {
                            if (TreeSolid(n, num12))
                            {
                                flag5 = false;
                            }
                        }
                    }
                    if (flag5)
                    {
                        num6 = 0;
                    }
                }
            }
            minl = num;
            minr = num2;
            _ = (minl + minr) / 2;
            for (int num13 = minl; num13 <= minr; num13++)
            {
                for (int num14 = j - 3; num14 <= j; num14++)
                {
                    StructureTile(num13, num14).HasTile = false;
                    bool flag6 = true;
                    for (int num15 = num13 - 1; num15 <= num13 + 1; num15++)
                    {
                        for (int num16 = num14 - 1; num16 <= num14 + 1; num16++)
                        {
                            TileSnapshot tile = Cell(num15, num16);
                            if (!tile.HasTile && tile.WallType == 0)
                            {
                                flag6 = false;
                            }
                        }
                    }
                    if (flag6 && !_settings.StructureRules.IsDungeonWall(Cell(num13, num14).WallType))
                    {
                        StructureTile(num13, num14).WallType = 244;
                    }
                }
            }
        }

        private void GrowLivingTreePassageRoom(int minl, int minr, int Y)
        {
            int num = _random.Next(2);
            if (num == 0)
            {
                num = -1;
            }
            int num2 = Y - 2;
            int num3 = (minl + minr) / 2;
            if (num < 0)
            {
                num3--;
            }
            if (num > 0)
            {
                num3++;
            }
            int num4 = _random.Next(15, 30);
            int num5 = num3 + num4;
            if (num < 0)
            {
                num5 = num3;
                num3 -= num4;
            }
            for (int i = num3; i < num5; i++)
            {
                for (int j = Y - 20; j < Y + 10; j++)
                {
                    TileSnapshot tile = Cell(i, j);
                    if (tile.WallType == 0)
                    {
                        if (!tile.HasTile && (double)j < _region._worldSurface)
                        {
                            return;
                        }
                    }
                }
            }
            LivingRoomMinX = num3;
            LivingRoomMaxX = num5;
            if (num < 0)
            {
                LivingRoomMinX -= 40;
            }
            else
            {
                LivingRoomMaxX += 40;
            }
            for (int k = num3; k <= num5; k++)
            {
                for (int l = num2 - 2; l <= Y + 2; l++)
                {
                    if (Cell(k - 1, l).TileType == 40)
                    {
                        StructureTile(k - 1, l).TileType = 0;
                    }
                    if (Cell(k + 1, l).TileType == 40)
                    {
                        StructureTile(k + 1, l).TileType = 0;
                    }
                    if (Cell(k, l - 1).TileType == 40)
                    {
                        StructureTile(k, l - 1).TileType = 0;
                    }
                    if (Cell(k, l + 1).TileType == 40)
                    {
                        StructureTile(k, l + 1).TileType = 0;
                    }
                    TileSnapshot tile = Cell(k, l);
                    if (tile.WallType != 244)
                    {
                        if (tile.TileType != 19)
                        {
                            StructureTile(k, l).HasTile = true;
                            StructureTile(k, l).TileType = 191;
                            StructureTile(k, l).HalfBlock = false;
                        }
                    }
                    if (l >= num2 && l <= Y)
                    {
                        ref TileSnapshot drained = ref StructureTile(k, l);
                        drained.LiquidAmount = 0;
                        if (drained.LiquidKind == LiquidKind.Water) drained.LiquidKind = LiquidKind.None;
                        StructureTile(k, l).WallType = 244;
                        StructureTile(k, l).HasTile = false;
                    }
                }
            }
            int i2 = (minl + minr) / 2 + 3 * num;
            PlaceStructureObject(i2, Y, 10, 7);
            int num6 = _random.Next(5, 9);
            int num7 = _random.Next(4, 6);
            if (num < 0)
            {
                num5 = num3 + num6;
                num3 -= num6;
            }
            else
            {
                num3 = num5 - num6;
                num5 += num6;
            }
            num2 = Y - num7;
            for (int m = num3 - 2; m <= num5 + 2; m++)
            {
                for (int n = num2 - 2; n <= Y + 2; n++)
                {
                    if (Cell(m - 1, n).TileType == 40)
                    {
                        StructureTile(m - 1, n).TileType = 40;
                    }
                    if (Cell(m + 1, n).TileType == 40)
                    {
                        StructureTile(m + 1, n).TileType = 40;
                    }
                    if (Cell(m, n - 1).TileType == 40)
                    {
                        StructureTile(m, n - 1).TileType = 40;
                    }
                    if (Cell(m, n + 1).TileType == 40)
                    {
                        StructureTile(m, n + 1).TileType = 40;
                    }
                    TileSnapshot tile = Cell(m, n);
                    if (tile.WallType != 244)
                    {
                        if (tile.TileType != 19)
                        {
                            StructureTile(m, n).HasTile = true;
                            StructureTile(m, n).TileType = 191;
                            StructureTile(m, n).HalfBlock = false;
                        }
                    }
                    if (n >= num2 && n <= Y && m >= num3 && m <= num5)
                    {
                        ref TileSnapshot drained = ref StructureTile(m, n);
                        drained.LiquidAmount = 0;
                        if (drained.LiquidKind == LiquidKind.Water) drained.LiquidKind = LiquidKind.None;
                        StructureTile(m, n).WallType = 244;
                        StructureTile(m, n).HasTile = false;
                    }
                }
            }
            i2 = num3 - 2;
            if (num < 0)
            {
                i2 = num5 + 2;
            }
            PlaceStructureObject(i2, Y, 10, 7);
            int num8 = num5;
            if (num < 0)
            {
                num8 = num3;
            }
            int num9 = 2;
            if (_random.Next(num9) == 0)
            {
                num9 += 2;
                PlaceStructureObject(num8, Y, 15, 5);
                if (num < 0)
                {
                    StructureTile(num8, Y - 1).FrameX += 18;
                    StructureTile(num8, Y).FrameX += 18;
                }
            }
            num8 = num5 - 2;
            if (num < 0)
            {
                num8 = num3 + 2;
            }
            PlaceStructureObject(num8, Y, 304);
            num8 = num5 - 4;
            if (num < 0)
            {
                num8 = num3 + 4;
            }
            if (_random.Next(num9) == 0)
            {
                PlaceStructureObject(num8, Y, 15, 5);
                if (num > 0)
                {
                    StructureTile(num8, Y - 1).FrameX += 18;
                    StructureTile(num8, Y).FrameX += 18;
                }
            }
            num8 = num5 - 7;
            if (num < 0)
            {
                num8 = num3 + 8;
            }
            int contain = 832;
            if (_random.Next(3) == 0)
            {
                contain = 4281;
            }
            if (_settings.Remix)
            {
                int num10 = _random.Next(1, 3);
                for (int num11 = 0; num11 < num10; num11++)
                {
                    bool flag = false;
                    while (!flag)
                    {
                        int num12 = _random.Next(_settings.Width / 8, _settings.Width - _settings.Width / 8);
                        int num13 = _random.Next((int)_region._rockLayer, _settings.Height - 350);
                        if (!NearbyChestExclusion(num12, num13))
                        {
                            flag = PlaceStructureChest(num12, num13, contain, 12);
                        }
                    }
                }
                if (_settings.Crimson)
                {
                    PlaceStructureChest(num8, Y, 0, 14);
                }
                else
                {
                    PlaceStructureChest(num8, Y, 0, 7);
                }
            }
            else
            {
                PlaceStructureChest(num8, Y, contain, 12);
            }
        }
    }
}
