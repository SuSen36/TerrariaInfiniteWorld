using System;
using System.Collections.Generic;
using System.Drawing;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        internal int SkyIslandHouseCount;
        private void BuildIslandHouse(int i, int j, int islandStyle)
        {
            bool flag = _settings.Crimson;
            if (_settings.Drunk)
            {
                flag = (_settings.CrimsonLeft && i < _settings.Width / 2) || ((!_settings.CrimsonLeft && i > _settings.Width / 2) ? true : false);
            }
            byte b = 202;
            byte b2 = 82;
            (double X, double Y) val = (i,j);
            int num = 1;
            if (_random.Next(2) == 0)
            {
                num = -1;
            }
            int num2 = _random.Next(7, 12);
            int num3 = _random.Next(5, 7);
            val.X = i + (num2 + 2) * num;
        
            for (int k = j - 15; k < j + 30; k++)
            {
                if (Cell((int)val.X, k).HasTile)
                {
                    val.Y = k - 1;
                    break;
                }
            }
            val.X = i;
            int num4 = (int)(val.X - (double)num2 - 1.0);
            int num5 = (int)(val.X + (double)num2 + 1.0);
            int num6 = (int)(val.Y - (double)num3 - 1.0);
            int num7 = (int)(val.Y + 2.0);
            if (num4 < 0)
            {
                num4 = 0;
            }
            if (num5 > _settings.Width)
            {
                num5 = _settings.Width;
            }
            if (num6 < 0)
            {
                num6 = 0;
            }
            if (num7 > _settings.Height)
            {
                num7 = _settings.Height;
            }
            for (int l = num4; l <= num5; l++)
            {
                for (int m = num6 - 1; m < num7 + 1; m++)
                {
                    if (m != num6 - 1 || (l != num4 && l != num5))
                    {
                        Cell(l, m, true).HasTile = true;
                        Cell(l, m, true).LiquidAmount = 0;
                        Cell(l, m, true).TileType = b;
                        Cell(l, m, true).WallType = 0;
                        Cell(l, m, true).HalfBlock = false;
                        Cell(l, m, true).Slope = 0;
                    }
                }
            }
            num4 = (int)(val.X - (double)num2);
            num5 = (int)(val.X + (double)num2);
            num6 = (int)(val.Y - (double)num3);
            num7 = (int)(val.Y + 1.0);
            if (num4 < 0)
            {
                num4 = 0;
            }
            if (num5 > _settings.Width)
            {
                num5 = _settings.Width;
            }
            if (num6 < 0)
            {
                num6 = 0;
            }
            if (num7 > _settings.Height)
            {
                num7 = _settings.Height;
            }
            for (int n = num4; n <= num5; n++)
            {
                for (int num8 = num6; num8 < num7; num8++)
                {
                    if (num8 != num6 || (n != num4 && n != num5))
                    {
                        if (Cell(n, num8).WallType == 0)
                        {
                            Cell(n, num8, true).HasTile = false;
                            Cell(n, num8, true).WallType = b2;
                        }
                    }
                }
            }
            int num9 = i + (num2 + 1) * num;
            int num10 = (int)val.Y;
            for (int num11 = num9 - 2; num11 <= num9 + 2; num11++)
            {
                Cell(num11, num10, true).HasTile = false;
                Cell(num11, num10 - 1, true).HasTile = false;
                Cell(num11, num10 - 2, true).HasTile = false;
            }
            if (_settings.Remix)
            {
                if (flag)
                {
                    PlaceLateObject(num9, num10, 10, 5);
                }
                else
                {
                    PlaceLateObject(num9, num10, 10, 38);
                }
            }
            else
            {
                PlaceLateObject(num9, num10, 10, 9);
            }
            num9 = i + (num2 + 1) * -num - num;
            for (int num12 = num6; num12 <= num7 + 1; num12++)
            {
                Cell(num9, num12, true).HasTile = true;
                Cell(num9, num12, true).LiquidAmount = 0;
                Cell(num9, num12, true).TileType = b;
                Cell(num9, num12, true).WallType = 0;
                Cell(num9, num12, true).HalfBlock = false;
                Cell(num9, num12, true).Slope = 0;
            }
            int contain = 0;
            int num13 = SkyIslandHouseCount;
            if (num13 > 3)
            {
                num13 = _random.Next(4);
            }
            switch (num13)
            {
            case 0:
                contain = 159;
                break;
            case 1:
                contain = 65;
                break;
            case 2:
                contain = 158;
                break;
            case 3:
                contain = 2219;
                break;
            }
            if (_settings.Good)
            {
                PlaceStructureChest(i, num10 - 3, contain, 2);
            }
            else
            {
                PlaceStructureChest(i, num10 - 3, contain, 13);
            }
            if (islandStyle > 0)
            {
                for (int trial = 0; trial < 100000; trial++)
                {
                    int x = i + _random.Next(-50, 51), y = num10 + _random.Next(21);
                    if (trial < 50000 && Cell(x, y).TileType == 202 || Cell(x, y).HasTile) continue;
                    bool free = LateSupport(x, y + 1) && LateSupport(x + 1, y + 1);
                    for (int dx = 0; dx < 2 && free; dx++)
                        for (int dy = 0; dy < 4; dy++) free &= !Cell(x + dx, y - dy).HasTile;
                    if (!free) continue;
                    for (int dx = 0; dx < 2; dx++)
                        for (int dy = 0; dy < 4; dy++)
                        {
                            ref TileSnapshot part = ref Cell(x + dx, y - 3 + dy, true);
                            part.HasTile = true;
                            part.TileType = 207;
                            part.FrameX = (short)(islandStyle * 36 + dx * 18);
                            part.FrameY = (short)(72 + dy * 18);
                        }
                    break;
                }
            }
            SkyIslandHouseCount++;
            if (!_settings.Remix)
            {
                int num17 = i - num2 / 2 + 1;
                int num18 = i + num2 / 2 - 1;
                int num19 = 1;
                if (num2 > 10)
                {
                    num19 = 2;
                }
                int num20 = (num6 + num7) / 2 - 1;
                for (int num21 = num17 - num19; num21 <= num17 + num19; num21++)
                {
                    for (int num22 = num20 - 1; num22 <= num20 + 1; num22++)
                    {
                        Cell(num21, num22, true).WallType = 21;
                    }
                }
                for (int num23 = num18 - num19; num23 <= num18 + num19; num23++)
                {
                    for (int num24 = num20 - 1; num24 <= num20 + 1; num24++)
                    {
                        Cell(num23, num24, true).WallType = 21;
                    }
                }
            }
            int num25 = i + (num2 / 2 + 1) * -num;
            if (_settings.Remix)
            {
                if (flag)
                {
                    PlaceLateObject(num25, num7 - 1, 14, 5);
                    PlaceLateObject(num25 - 2, num7 - 1, 15, 8);
                    PlaceLateObject(num25 + 2, num7 - 1, 15, 8);
                }
                else
                {
                    PlaceLateObject(num25, num7 - 1, 469, 2);
                    PlaceLateObject(num25 - 2, num7 - 1, 15, 38);
                    PlaceLateObject(num25 + 2, num7 - 1, 15, 38);
                }
            }
            else
            {
                PlaceLateObject(num25, num7 - 1, 14, 7);
                PlaceLateObject(num25 - 2, num7 - 1, 15, 10);
                PlaceLateObject(num25 + 2, num7 - 1, 15, 10);
            }
            Cell(num25 - 2, num7 - 1, true).FrameX += 18;
            Cell(num25 - 2, num7 - 2, true).FrameX += 18;
            if (!_settings.Remix)
            {
                int i2 = num4 + 1;
                int j2 = num6;
                PlaceLateObject(i2, j2, 91, _random.Next(7, 10));
                i2 = num5 - 1;
                j2 = num6;
                PlaceLateObject(i2, j2, 91, _random.Next(7, 10));
                if (num > 0)
                {
                    i2 = num4;
                    j2 = num6 + 1;
                }
                else
                {
                    i2 = num5;
                    j2 = num6 + 1;
                }
                PlaceLateObject(i2, j2, 91, _random.Next(7, 10));
            }
            if (islandStyle == 1)
            {
                int remaining = _random.Next(3, 6);
                for (int attempt = 0; attempt < 100000 && remaining > 0; attempt++)
                {
                    int x = i + _random.Next(-50, 51), y = num10 + _random.Next(-10, 21);
                    if (Cell(x, y).HasTile) continue;
                    GrowPalmTree(x, y + 1);
                    if (Cell(x, y).HasTile) remaining--;
                }
            }
        }
    }
}
