using System;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class IslandField
    {
        private void CloudIsland(int i, int j, int variant)
        {
            double num = _random.Next(100, 150);
            double num2 = num;
            double num3 = _random.Next(20, 30);
            int num4 = i;
            int num5 = i;
            int num6 = i;
            int num7 = j;
            double centerX = i, centerY = j;
            double speedX = (double)_random.Next(-20, 21) * 0.2;
            double speedY;
            while (speedX > -2.0 && speedX < 2.0)
            {
                speedX = (double)_random.Next(-20, 21) * 0.2;
            }
            speedY = (double)_random.Next(-20, -10) * 0.02;
            while (num > 0.0 && num3 > 0.0)
            {
                num -= (double)_random.Next(4);
                num3 -= 1.0;
                int num8 = (int)(centerX - num * 0.5);
                int num9 = (int)(centerX + num * 0.5);
                int num10 = (int)(centerY - num * 0.5);
                int num11 = (int)(centerY + num * 0.5);
                if (num8 < 0)
                {
                    num8 = 0;
                }
                if (num9 > _settings.Width)
                {
                    num9 = _settings.Width;
                }
                if (num10 < 0)
                {
                    num10 = 0;
                }
                if (num11 > _settings.Height)
                {
                    num11 = _settings.Height;
                }
                num2 = num * (double)_random.Next(80, 120) * 0.01;
                double num12 = centerY + 1.0;
                for (int k = num8; k < num9; k++)
                {
                    if (_random.Next(2) == 0)
                    {
                        num12 += (double)_random.Next(-1, 2);
                    }
                    if (num12 < centerY)
                    {
                        num12 = centerY;
                    }
                    if (num12 > centerY + 2.0)
                    {
                        num12 = centerY + 2.0;
                    }
                    for (int l = num10; l < num11; l++)
                    {
                        if (!((double)l > num12))
                        {
                            continue;
                        }
                        double num13 = Math.Abs((double)k - centerX);
                        double num14 = Math.Abs((double)l - centerY) * 3.0;
                        if (Math.Sqrt(num13 * num13 + num14 * num14) < num2 * 0.4)
                        {
                            if (k < num4)
                            {
                                num4 = k;
                            }
                            if (k > num5)
                            {
                                num5 = k;
                            }
                            if (l < num6)
                            {
                                num6 = l;
                            }
                            if (l > num7)
                            {
                                num7 = l;
                            }
                            Cell(k, l, true).HasTile = true;
                            Cell(k, l, true).TileType = 189;
                            SquareTileFrame(k, l);
                        }
                    }
                }
                centerX += speedX;
                centerY += speedY;
                speedX += (double)_random.Next(-20, 21) * 0.05;
                if (speedX > 1.0)
                {
                    speedX = 1.0;
                }
                if (speedX < -1.0)
                {
                    speedX = -1.0;
                }
                if (speedY > 0.2)
                {
                    speedY = -0.2;
                }
                if (speedY < -0.2)
                {
                    speedY = -0.2;
                }
            }
            int num15 = num4;
            int num17;
            for (num15 += _random.Next(5); num15 < num5; num15 += _random.Next(num17, (int)((double)num17 * 1.5)))
            {
                int num16 = num7;
                while (!Cell(num15, num16).HasTile)
                {
                    num16--;
                }
                num16 += _random.Next(-3, 4);
                num17 = _random.Next(4, 8);
                int num18 = 189;
                if (_random.Next(4) == 0)
                {
                    num18 = variant == 3 ? 460 : 196;
                }
                for (int m = num15 - num17; m <= num15 + num17; m++)
                {
                    for (int n = num16 - num17; n <= num16 + num17; n++)
                    {
                        if (n > num6)
                        {
                            double num19 = Math.Abs(m - num15);
                            double num20 = Math.Abs(n - num16) * 2;
                            if (Math.Sqrt(num19 * num19 + num20 * num20) < (double)(num17 + _random.Next(2)))
                            {
                                Cell(m, n, true).HasTile = true;
                                Cell(m, n, true).TileType = (ushort)num18;
                                SquareTileFrame(m, n);
                            }
                        }
                    }
                }
            }
            num = _random.Next(80, 95);
            num2 = num;
            num3 = _random.Next(10, 15);
            centerX = i;
            centerY = num6;
            speedX = (double)_random.Next(-20, 21) * 0.2;
            while (speedX > -2.0 && speedX < 2.0)
            {
                speedX = (double)_random.Next(-20, 21) * 0.2;
            }
            speedY = (double)_random.Next(-20, -10) * 0.02;
            while (num > 0.0 && num3 > 0.0)
            {
                num -= (double)_random.Next(4);
                num3 -= 1.0;
                int num21 = (int)(centerX - num * 0.5);
                int num22 = (int)(centerX + num * 0.5);
                int num23 = num6 - 1;
                int num24 = (int)(centerY + num * 0.5);
                if (num21 < 0)
                {
                    num21 = 0;
                }
                if (num22 > _settings.Width)
                {
                    num22 = _settings.Width;
                }
                if (num23 < 0)
                {
                    num23 = 0;
                }
                if (num24 > _settings.Height)
                {
                    num24 = _settings.Height;
                }
                num2 = num * (double)_random.Next(80, 120) * 0.01;
                double num25 = centerY + 1.0;
                for (int num26 = num21; num26 < num22; num26++)
                {
                    if (_random.Next(2) == 0)
                    {
                        num25 += (double)_random.Next(-1, 2);
                    }
                    if (num25 < centerY)
                    {
                        num25 = centerY;
                    }
                    if (num25 > centerY + 2.0)
                    {
                        num25 = centerY + 2.0;
                    }
                    for (int num27 = num23; num27 < num24; num27++)
                    {
                        if ((double)num27 > num25)
                        {
                            double num28 = Math.Abs((double)num26 - centerX);
                            double num29 = Math.Abs((double)num27 - centerY) * 3.0;
                            if (Math.Sqrt(num28 * num28 + num29 * num29) < num2 * 0.4 && Cell(num26, num27).TileType == 189)
                            {
                                Cell(num26, num27, true).TileType = variant switch { 3 => 147, 1 => 53, _ => 0 };
                                SquareTileFrame(num26, num27);
                            }
                        }
                    }
                }
                centerX += speedX;
                centerY += speedY;
                speedX += (double)_random.Next(-20, 21) * 0.05;
                if (speedX > 1.0)
                {
                    speedX = 1.0;
                }
                if (speedX < -1.0)
                {
                    speedX = -1.0;
                }
                if (speedY > 0.2)
                {
                    speedY = -0.2;
                }
                if (speedY < -0.2)
                {
                    speedY = -0.2;
                }
            }
            int num30 = num4;
            num30 += _random.Next(5);
            while (num30 < num5)
            {
                int num31 = num7;
                while ((!Cell(num30, num31).HasTile || Cell(num30, num31).TileType != 0) && num30 < num5)
                {
                    num31--;
                    if (num31 < num6)
                    {
                        num31 = num7;
                        num30 += _random.Next(1, 4);
                    }
                }
                if (num30 >= num5)
                {
                    continue;
                }
                num31 += _random.Next(0, 4);
                int num32 = _random.Next(2, 5);
                int num33 = 189;
                for (int num34 = num30 - num32; num34 <= num30 + num32; num34++)
                {
                    for (int num35 = num31 - num32; num35 <= num31 + num32; num35++)
                    {
                        if (num35 > num6)
                        {
                            double num36 = Math.Abs(num34 - num30);
                            double num37 = Math.Abs(num35 - num31) * 2;
                            if (Math.Sqrt(num36 * num36 + num37 * num37) < (double)num32)
                            {
                                Cell(num34, num35, true).TileType = (ushort)num33;
                                SquareTileFrame(num34, num35);
                            }
                        }
                    }
                }
                num30 += _random.Next(num32, (int)((double)num32 * 1.5));
            }
            for (int num38 = num4 - 20; num38 <= num5 + 20; num38++)
            {
                for (int num39 = num6 - 20; num39 <= num7 + 20; num39++)
                {
                    bool flag = true;
                    for (int num40 = num38 - 1; num40 <= num38 + 1; num40++)
                    {
                        for (int num41 = num39 - 1; num41 <= num39 + 1; num41++)
                        {
                            if (!Cell(num40, num41).HasTile)
                            {
                                flag = false;
                            }
                        }
                    }
                    if (flag)
                    {
                        Cell(num38, num39, true).WallType = 73;
                        SquareWallFrame(num38, num39);
                    }
                }
            }
            for (int num42 = num4; num42 <= num5; num42++)
            {
                int num43;
                for (num43 = num6 - 10; !Cell(num42, num43 + 1).HasTile; num43++)
                {
                }
                if (num43 >= num7 || Cell(num42, num43 + 1).TileType != 189)
                {
                    continue;
                }
                if (_random.Next(10) == 0)
                {
                    int num44 = _random.Next(1, 3);
                    for (int num45 = num42 - num44; num45 <= num42 + num44; num45++)
                    {
                        if (Cell(num45, num43).TileType == 189 && WillWaterPlacedHereStayPut(num45, num43))
                        {
                            Cell(num45, num43, true).HasTile = false;
                            FillWater(num45, num43);
                            if (Cell(num45, num43).LiquidKind == LiquidKind.Lava) Cell(num45, num43, true).LiquidKind = Cell(num45, num43).LiquidAmount == 0 ? LiquidKind.None : LiquidKind.Water;
                            SquareTileFrame(num42, num43);
                        }
                        if (Cell(num45, num43 + 1).TileType == 189 && WillWaterPlacedHereStayPut(num45, num43 + 1))
                        {
                            Cell(num45, num43 + 1, true).HasTile = false;
                            FillWater(num45, num43 + 1);
                            if (Cell(num45, num43 + 1).LiquidKind == LiquidKind.Lava) Cell(num45, num43 + 1, true).LiquidKind = Cell(num45, num43 + 1).LiquidAmount == 0 ? LiquidKind.None : LiquidKind.Water;
                            SquareTileFrame(num42, num43 + 1);
                        }
                        if (num45 > num42 - num44 && num45 < num42 + 2 && Cell(num45, num43 + 2).TileType == 189 && WillWaterPlacedHereStayPut(num45, num43 + 2))
                        {
                            Cell(num45, num43 + 2, true).HasTile = false;
                            FillWater(num45, num43 + 2);
                            if (Cell(num45, num43 + 2).LiquidKind == LiquidKind.Lava) Cell(num45, num43 + 2, true).LiquidKind = Cell(num45, num43 + 2).LiquidAmount == 0 ? LiquidKind.None : LiquidKind.Water;
                            SquareTileFrame(num42, num43 + 2);
                        }
                    }
                }
                if (_random.Next(5) == 0 && WillWaterPlacedHereStayPut(num42, num43))
                {
                    FillWater(num42, num43);
                }
                if (Cell(num42, num43).LiquidKind == LiquidKind.Lava) Cell(num42, num43, true).LiquidKind = Cell(num42, num43).LiquidAmount == 0 ? LiquidKind.None : LiquidKind.Water;
                SquareTileFrame(num42, num43);
            }
            int num46 = _random.Next(4);
            for (int num47 = 0; num47 <= num46; num47++)
            {
                int num48 = _random.Next(num4 - 5, num5 + 5);
                int num49 = num6 - _random.Next(20, 40);
                int num50 = _random.Next(4, 8);
                int num51 = 189;
                if (_random.Next(2) == 0)
                {
                    num51 = variant == 3 ? 460 : 196;
                }
                for (int num52 = num48 - num50; num52 <= num48 + num50; num52++)
                {
                    for (int num53 = num49 - num50; num53 <= num49 + num50; num53++)
                    {
                        double num54 = Math.Abs(num52 - num48);
                        double num55 = Math.Abs(num53 - num49) * 2;
                        if (Math.Sqrt(num54 * num54 + num55 * num55) < (double)(num50 + _random.Next(-1, 2)))
                        {
                            Cell(num52, num53, true).HasTile = true;
                            Cell(num52, num53, true).TileType = (ushort)num51;
                            SquareTileFrame(num52, num53);
                        }
                    }
                }
                for (int num56 = num48 - num50 + 2; num56 <= num48 + num50 - 2; num56++)
                {
                    int num57;
                    for (num57 = num49 - num50; !Cell(num56, num57).HasTile; num57++)
                    {
                    }
                    if (WillWaterPlacedHereStayPut(num56, num57))
                    {
                        Cell(num56, num57, true).HasTile = false;
                        FillWater(num56, num57);
                        SquareTileFrame(num56, num57);
                    }
                }
            }
        }

        private void CloudLake(int i, int j)
        {
            double num = _random.Next(100, 150);
            double num2 = num;
            double num3 = _random.Next(20, 30);
            int num4 = i;
            int num5 = i;
            int num6 = i;
            int num7 = j;
            double centerX = i, centerY = j;
            double speedX = (double)_random.Next(-20, 21) * 0.2;
            double speedY;
            while (speedX > -2.0 && speedX < 2.0)
            {
                speedX = (double)_random.Next(-20, 21) * 0.2;
            }
            speedY = (double)_random.Next(-20, -10) * 0.02;
            while (num > 0.0 && num3 > 0.0)
            {
                num -= (double)_random.Next(4);
                num3 -= 1.0;
                int num8 = (int)(centerX - num * 0.5);
                int num9 = (int)(centerX + num * 0.5);
                int num10 = (int)(centerY - num * 0.5);
                int num11 = (int)(centerY + num * 0.5);
                if (num8 < 0)
                {
                    num8 = 0;
                }
                if (num9 > _settings.Width)
                {
                    num9 = _settings.Width;
                }
                if (num10 < 0)
                {
                    num10 = 0;
                }
                if (num11 > _settings.Height)
                {
                    num11 = _settings.Height;
                }
                num2 = num * (double)_random.Next(80, 120) * 0.01;
                double num12 = centerY + 1.0;
                for (int k = num8; k < num9; k++)
                {
                    if (_random.Next(2) == 0)
                    {
                        num12 += (double)_random.Next(-1, 2);
                    }
                    if (num12 < centerY)
                    {
                        num12 = centerY;
                    }
                    if (num12 > centerY + 2.0)
                    {
                        num12 = centerY + 2.0;
                    }
                    for (int l = num10; l < num11; l++)
                    {
                        if (!((double)l > num12))
                        {
                            continue;
                        }
                        double num13 = Math.Abs((double)k - centerX);
                        double num14 = Math.Abs((double)l - centerY) * 3.0;
                        if (Math.Sqrt(num13 * num13 + num14 * num14) < num2 * 0.4)
                        {
                            if (k < num4)
                            {
                                num4 = k;
                            }
                            if (k > num5)
                            {
                                num5 = k;
                            }
                            if (l < num6)
                            {
                                num6 = l;
                            }
                            if (l > num7)
                            {
                                num7 = l;
                            }
                            Cell(k, l, true).HasTile = true;
                            Cell(k, l, true).TileType = 189;
                            SquareTileFrame(k, l);
                        }
                    }
                }
                centerX += speedX;
                centerY += speedY;
                speedX += (double)_random.Next(-20, 21) * 0.05;
                if (speedX > 1.0)
                {
                    speedX = 1.0;
                }
                if (speedX < -1.0)
                {
                    speedX = -1.0;
                }
                if (speedY > 0.2)
                {
                    speedY = -0.2;
                }
                if (speedY < -0.2)
                {
                    speedY = -0.2;
                }
            }
            int num15 = num4;
            int num17;
            for (num15 += _random.Next(5); num15 < num5; num15 += _random.Next(num17, (int)((double)num17 * 1.5)))
            {
                int num16 = num7;
                while (!Cell(num15, num16).HasTile)
                {
                    num16--;
                }
                num16 += _random.Next(-3, 4);
                num17 = _random.Next(4, 8);
                int num18 = 189;
                if (_random.Next(4) == 0)
                {
                    num18 = 196;
                }
                for (int m = num15 - num17; m <= num15 + num17; m++)
                {
                    for (int n = num16 - num17; n <= num16 + num17; n++)
                    {
                        if (n > num6)
                        {
                            double num19 = Math.Abs(m - num15);
                            double num20 = Math.Abs(n - num16) * 2;
                            if (Math.Sqrt(num19 * num19 + num20 * num20) < (double)(num17 + _random.Next(2)))
                            {
                                Cell(m, n, true).HasTile = true;
                                Cell(m, n, true).TileType = (ushort)num18;
                                SquareTileFrame(m, n);
                            }
                        }
                    }
                }
            }
            num = _random.Next(80, 95);
            num2 = num;
            num3 = _random.Next(10, 15);
            centerX = i;
            centerY = num6;
            speedX = (double)_random.Next(-20, 21) * 0.2;
            while (speedX > -2.0 && speedX < 2.0)
            {
                speedX = (double)_random.Next(-20, 21) * 0.2;
            }
            speedY = (double)_random.Next(-20, -10) * 0.02;
            while (num > 0.0 && num3 > 0.0)
            {
                num -= (double)_random.Next(4);
                num3 -= 1.0;
                int num21 = (int)(centerX - num * 0.5);
                int num22 = (int)(centerX + num * 0.5);
                int num23 = num6 - 1;
                int num24 = (int)(centerY + num * 0.5);
                if (num21 < 0)
                {
                    num21 = 0;
                }
                if (num22 > _settings.Width)
                {
                    num22 = _settings.Width;
                }
                if (num23 < 0)
                {
                    num23 = 0;
                }
                if (num24 > _settings.Height)
                {
                    num24 = _settings.Height;
                }
                num2 = num * (double)_random.Next(80, 120) * 0.01;
                double num25 = centerY + 1.0;
                for (int num26 = num21; num26 < num22; num26++)
                {
                    if (_random.Next(2) == 0)
                    {
                        num25 += (double)_random.Next(-1, 2);
                    }
                    if (num25 < centerY)
                    {
                        num25 = centerY;
                    }
                    if (num25 > centerY + 2.0)
                    {
                        num25 = centerY + 2.0;
                    }
                    for (int num27 = num23; num27 < num24; num27++)
                    {
                        if (!((double)num27 > num25 - 2.0))
                        {
                            continue;
                        }
                        double num28 = Math.Abs((double)num26 - centerX);
                        double num29 = Math.Abs((double)num27 - centerY) * 3.0;
                        if (!(Math.Sqrt(num28 * num28 + num29 * num29) < num2 * 0.4) || Cell(num26, num27).TileType != 189)
                        {
                            continue;
                        }
                        Cell(num26, num27, true).HasTile = false;
                        if ((double)num27 > num25 + 1.0)
                        {
                            if (WillWaterPlacedHereStayPut(num26, num27))
                            {
                                FillWater(num26, num27);
                            }
                            if (Cell(num26, num27).LiquidKind == LiquidKind.Honey) Cell(num26, num27, true).LiquidKind = Cell(num26, num27).LiquidAmount == 0 ? LiquidKind.None : LiquidKind.Water;
                            if (Cell(num26, num27).LiquidKind == LiquidKind.Lava) Cell(num26, num27, true).LiquidKind = Cell(num26, num27).LiquidAmount == 0 ? LiquidKind.None : LiquidKind.Water;
                        }
                    }
                }
                centerX += speedX;
                centerY += speedY;
                speedX += (double)_random.Next(-20, 21) * 0.05;
                if (speedX > 1.0)
                {
                    speedX = 1.0;
                }
                if (speedX < -1.0)
                {
                    speedX = -1.0;
                }
                if (speedY > 0.2)
                {
                    speedY = -0.2;
                }
                if (speedY < 0.0)
                {
                    speedY = 0.0;
                }
            }
            for (int num30 = num4 - 20; num30 <= num5 + 20; num30++)
            {
                for (int num31 = num6 - 20; num31 <= num7 + 20; num31++)
                {
                    bool flag = true;
                    for (int num32 = num30 - 1; num32 <= num30 + 1; num32++)
                    {
                        for (int num33 = num31 - 1; num33 <= num31 + 1; num33++)
                        {
                            if (!Cell(num32, num33).HasTile)
                            {
                                flag = false;
                            }
                        }
                    }
                    if (flag)
                    {
                        Cell(num30, num31, true).WallType = 73;
                    }
                }
            }
            for (int num34 = num4; num34 <= num5; num34++)
            {
                int num35;
                for (num35 = num6 - 10; !Cell(num34, num35 + 1).HasTile; num35++)
                {
                }
                if (num35 >= num7 || Cell(num34, num35 + 1).TileType != 189)
                {
                    continue;
                }
                if (_random.Next(10) == 0)
                {
                    int num36 = _random.Next(1, 3);
                    for (int num37 = num34 - num36; num37 <= num34 + num36; num37++)
                    {
                        if (Cell(num37, num35).TileType == 189 && WillWaterPlacedHereStayPut(num37, num35))
                        {
                            Cell(num37, num35, true).HasTile = false;
                            FillWater(num37, num35);
                            if (Cell(num37, num35).LiquidKind == LiquidKind.Lava) Cell(num37, num35, true).LiquidKind = Cell(num37, num35).LiquidAmount == 0 ? LiquidKind.None : LiquidKind.Water;
                            SquareTileFrame(num34, num35);
                        }
                        if (Cell(num37, num35 + 1).TileType == 189 && WillWaterPlacedHereStayPut(num37, num35 + 1))
                        {
                            Cell(num37, num35 + 1, true).HasTile = false;
                            FillWater(num37, num35 + 1);
                            if (Cell(num37, num35 + 1).LiquidKind == LiquidKind.Lava) Cell(num37, num35 + 1, true).LiquidKind = Cell(num37, num35 + 1).LiquidAmount == 0 ? LiquidKind.None : LiquidKind.Water;
                            SquareTileFrame(num34, num35 + 1);
                        }
                        if (num37 > num34 - num36 && num37 < num34 + 2 && Cell(num37, num35 + 2).TileType == 189 && WillWaterPlacedHereStayPut(num37, num35 + 2))
                        {
                            Cell(num37, num35 + 2, true).HasTile = false;
                            FillWater(num37, num35 + 2);
                            if (Cell(num37, num35 + 2).LiquidKind == LiquidKind.Lava) Cell(num37, num35 + 2, true).LiquidKind = Cell(num37, num35 + 2).LiquidAmount == 0 ? LiquidKind.None : LiquidKind.Water;
                            SquareTileFrame(num34, num35 + 2);
                        }
                    }
                }
                if (_random.Next(5) == 0 && WillWaterPlacedHereStayPut(num34, num35))
                {
                    FillWater(num34, num35);
                }
                if (Cell(num34, num35).LiquidKind == LiquidKind.Lava) Cell(num34, num35, true).LiquidKind = Cell(num34, num35).LiquidAmount == 0 ? LiquidKind.None : LiquidKind.Water;
                SquareTileFrame(num34, num35);
            }
            int num38 = _random.Next(1, 4);
            for (int num39 = 0; num39 <= num38; num39++)
            {
                int num40 = _random.Next(num4 - 5, num5 + 5);
                int num41 = num6 - _random.Next(20, 40);
                int num42 = _random.Next(4, 8);
                int num43 = 189;
                if (_random.Next(4) != 0)
                {
                    num43 = 196;
                }
                for (int num44 = num40 - num42; num44 <= num40 + num42; num44++)
                {
                    for (int num45 = num41 - num42; num45 <= num41 + num42; num45++)
                    {
                        double num46 = Math.Abs(num44 - num40);
                        double num47 = Math.Abs(num45 - num41) * 2;
                        if (Math.Sqrt(num46 * num46 + num47 * num47) < (double)(num42 + _random.Next(-1, 2)))
                        {
                            Cell(num44, num45, true).HasTile = true;
                            Cell(num44, num45, true).TileType = (ushort)num43;
                            SquareTileFrame(num44, num45);
                        }
                    }
                }
                for (int num48 = num40 - num42 + 2; num48 <= num40 + num42 - 2; num48++)
                {
                    int num49;
                    for (num49 = num41 - num42; !Cell(num48, num49).HasTile; num49++)
                    {
                    }
                    if (WillWaterPlacedHereStayPut(num48, num49))
                    {
                        Cell(num48, num49, true).HasTile = false;
                        FillWater(num48, num49);
                        SquareTileFrame(num48, num49);
                    }
                }
            }
        }
    }
}
