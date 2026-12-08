using System;
using System.Collections.Generic;
using System.Drawing;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private readonly List<(int X, int Y)> _dunePyramidCandidates = new();
    private readonly List<(int X, int Y)> _oceanPyramidCandidates = new();
    internal int? PyramidDungeonX { get; set; }

    private sealed partial class BatchField
    {
        private void GeneratePyramids()
        {
            _ = _region._ocean.Value;
            List<(int X, int Y)> candidates = [.. _region._dunePyramidCandidates, .. _region._oceanPyramidCandidates];
            Rectangle desert = _region.DesertState.Underground;
            if (_settings.Anniversary) Pyramid(desert.Left + desert.Width / 2, desert.Top - 10);
            for (int i = 0; i < candidates.Count; i++)
            {
                (int x, int y) = candidates[i];
                if (x <= 300 || x >= _settings.Width - 300 || (_settings.Anniversary && desert.Contains(x, y))) continue;
                int dungeonX = _region.PyramidDungeonX ?? throw new InvalidOperationException("Pyramids requires the generated dungeon X.");
                if (_settings.DungeonSide < 0 && x < dungeonX + _settings.Width * 0.15 ||
                    _settings.DungeonSide > 0 && x > dungeonX - _settings.Width * 0.15) continue;
                while (!Cell(x, y).HasTile && y < _region._worldSurface) y++;
                if (y >= _region._worldSurface || Cell(x, y).TileType != 53) continue;
                int distance = _settings.Width;
                for (int prior = 0; prior < i; prior++) distance = Math.Min(distance, Math.Abs(x - candidates[prior].X));
                if (distance >= (_settings.Drunk ? 110 : 220)) Pyramid(x, y - 1);
            }
        }

        private bool Pyramid(int i, int j)
        {
            ushort num = 151;
            TileSnapshot origin = Cell(i, j);
            if (origin.TileType == 151 || origin.WallType == 151)
            {
                return false;
            }
            _structureBounds = new Rectangle(i, j, 1, 1);
            int num2 = j - _random.Next(0, 7);
            int num3 = _random.Next(9, 13);
            int num4 = 1;
            int num5 = j + _random.Next(75, 125);
            for (int k = num2; k < num5; k++)
            {
                for (int l = i - num4; l < i + num4 - 1; l++)
                {
                    StructureTile(l, k).TileType = num;
                    StructureTile(l, k).HasTile = true;
                    StructureTile(l, k).HalfBlock = false;
                    StructureTile(l, k).Slope = 0;
                }
                num4++;
            }
            for (int m = i - num4 - 5; m <= i + num4 + 5; m++)
            {
                for (int n = j - 1; n <= num5 + 1; n++)
                {
                    bool flag = true;
                    for (int num6 = m - 1; num6 <= m + 1; num6++)
                    {
                        for (int num7 = n - 1; num7 <= n + 1; num7++)
                        {
                            if (Cell(num6, num7).TileType != num)
                            {
                                flag = false;
                            }
                        }
                    }
                    if (flag)
                    {
                        StructureTile(m, n).WallType = 34;
                        SquareWallFrame(m, n);
                    }
                }
            }
            int num8 = 1;
            if (_random.Next(2) == 0)
            {
                num8 = -1;
            }
            int num9 = i - num3 * num8;
            int num10 = j + num3;
            int num11 = _random.Next(5, 8);
            bool flag2 = true;
            int num12 = _random.Next(20, 30);
            while (flag2)
            {
                flag2 = false;
                bool flag3 = false;
                for (int num13 = num10; num13 <= num10 + num11; num13++)
                {
                    int num14 = num9;
                    if (Cell(num14, num13 - 1).TileType == 53)
                    {
                        flag3 = true;
                    }
                    if (Cell(num14, num13).TileType == num)
                    {
                        StructureTile(num14, num13 + 1).WallType = 34;
                        StructureTile(num14 + num8, num13).WallType = 34;
                        StructureTile(num14, num13).HasTile = false;
                        flag2 = true;
                    }
                    if (flag3)
                    {
                        StructureTile(num14, num13).TileType = 53;
                        StructureTile(num14, num13).HasTile = true;
                        StructureTile(num14, num13).HalfBlock = false;
                        StructureTile(num14, num13).Slope = 0;
                    }
                }
                num9 -= num8;
            }
            num9 = i - num3 * num8;
            bool flag4 = true;
            bool flag5 = false;
            flag2 = true;
            while (flag2)
            {
                for (int num15 = num10; num15 <= num10 + num11; num15++)
                {
                    int x = num9;
                    StructureTile(x, num15).HasTile = false;
                }
                num9 += num8;
                num10++;
                num12--;
                if (num10 >= num5 - num11 * 2)
                {
                    num12 = 10;
                }
                if (num12 <= 0)
                {
                    bool flag6 = false;
                    if (!flag4 && !flag5)
                    {
                        flag5 = true;
                        flag6 = true;
                        int num16 = _random.Next(7, 13);
                        int num17 = _random.Next(23, 28);
                        int num18 = num17;
                        int num19 = num9;
                        while (num17 > 0)
                        {
                            for (int num20 = num10 - num16 + num11; num20 <= num10 + num11; num20++)
                            {
                                if (num17 == num18 || num17 == 1)
                                {
                                    if (num20 >= num10 - num16 + num11 + 2)
                                    {
                                        StructureTile(num9, num20).HasTile = false;
                                    }
                                }
                                else if (num17 == num18 - 1 || num17 == 2 || num17 == num18 - 2 || num17 == 3)
                                {
                                    if (num20 >= num10 - num16 + num11 + 1)
                                    {
                                        StructureTile(num9, num20).HasTile = false;
                                    }
                                }
                                else
                                {
                                    StructureTile(num9, num20).HasTile = false;
                                }
                            }
                            num17--;
                            num9 += num8;
                        }
                        int num21 = num9 - num8;
                        int num22 = num21;
                        int num23 = num19;
                        if (num21 > num19)
                        {
                            num22 = num19;
                            num23 = num21;
                        }
                        int num24 = _random.Next(3);
                        if (num24 == 0)
                        {
                            num24 = _random.Next(3);
                        }
                        if (_settings.Anniversary && num24 == 0)
                        {
                            num24 = 1;
                        }
                        switch (num24)
                        {
                        case 0:
                            num24 = 848;
                            break;
                        case 1:
                            num24 = 857;
                            break;
                        case 2:
                            num24 = 934;
                            break;
                        }
                        PlaceStructureChest((num22 + num23) / 2, num10, num24, 1);
                        int num25 = _random.Next(1, 10);
                        for (int num26 = 0; num26 < num25; num26++)
                        {
                            int i2 = _random.Next(num22, num23);
                            int j2 = num10 + num11;
                            PlaceStructurePile(i2, j2, _random.Next(16, 19), 1, 185);
                        }
                        PlaceStructureObject(num22 + 2, num10 - num16 + num11 + 1, 91, _random.Next(4, 7));
                        PlaceStructureObject(num22 + 3, num10 - num16 + num11, 91, _random.Next(4, 7));
                        PlaceStructureObject(num23 - 2, num10 - num16 + num11 + 1, 91, _random.Next(4, 7));
                        PlaceStructureObject(num23 - 3, num10 - num16 + num11, 91, _random.Next(4, 7));
                        for (int num27 = num22; num27 <= num23; num27++)
                        {
                            PlaceStructurePot(num27, num10 + num11, 28, _random.Next(25, 28));
                        }
                    }
                    if (flag4)
                    {
                        flag4 = false;
                        num8 *= -1;
                        num12 = _random.Next(15, 20);
                    }
                    else if (flag6)
                    {
                        num12 = _random.Next(10, 15);
                    }
                    else
                    {
                        num8 *= -1;
                        num12 = _random.Next(20, 40);
                    }
                }
                if (num10 >= num5 - num11)
                {
                    flag2 = false;
                }
            }
            int num28 = _random.Next(100, 200);
            int num29 = _random.Next(500, 800);
            flag2 = true;
            int num30 = num11;
            num12 = _random.Next(10, 50);
            if (num8 == 1)
            {
                num9 -= num30;
            }
            int num31 = _random.Next(5, 10);
            while (flag2)
            {
                num28--;
                num29--;
                num12--;
                for (int num32 = num9 - num31 - _random.Next(0, 2); num32 <= num9 + num30 + num31 + _random.Next(0, 2); num32++)
                {
                    int y = num10;
                    if (num32 >= num9 && num32 <= num9 + num30)
                    {
                        StructureTile(num32, y).HasTile = false;
                    }
                    else
                    {
                        StructureTile(num32, y).TileType = num;
                        StructureTile(num32, y).HasTile = true;
                        StructureTile(num32, y).HalfBlock = false;
                        StructureTile(num32, y).Slope = 0;
                    }
                    if (num32 >= num9 - 1 && num32 <= num9 + 1 + num30)
                    {
                        StructureTile(num32, y).WallType = 34;
                    }
                }
                num10++;
                num9 += num8;
                if (num28 <= 0)
                {
                    flag2 = false;
                    for (int num33 = num9 + 1; num33 <= num9 + num30 - 1; num33++)
                    {
                        if (Cell(num33, num10).HasTile)
                        {
                            flag2 = true;
                        }
                    }
                }
                if (num12 < 0)
                {
                    num12 = _random.Next(10, 50);
                    num8 *= -1;
                }
                if (num29 <= 0)
                {
                    flag2 = false;
                }
            }
            PlacedStructures.Add((StructureType.Pyramid, i, j, _structureBounds));
            return true;
        }
    }
}
