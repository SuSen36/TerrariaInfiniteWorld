using System;
using System.Collections.Generic;
using System.Drawing;
using ReLogic.Utilities;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private const int LakeCapacity = 50;
    private const int LakesBeachAvoidance = 340;
    internal IReadOnlyList<long> LakeXs { get; private set; } = Array.Empty<long>();
    private readonly List<int> _lakeTunnelXs = new();

    private sealed partial class BatchField
    {
        private void GenerateLakes()
            {

                long regionStart = _geometry.GetChunkStartX(new ChunkCoord(_firstChunk, 0));
                List<long> lakeXs = new();
                _ = _region._tunnels.Value;
                if (_settings.TunnelCapacity > 0 && _settings.Width * 0.0015 >= 1 && _region._lakeTunnelXs.Count == 0)
                    throw new InvalidOperationException("Lakes requires the tunnel centers recorded by BuildTunnels.");
                double num = (double)_settings.Width / 4200.0;
                int num2 = _random.Next((int)(num * 3.0), (int)(num * 6.0));
                for (int i = 0; i < num2; i++)
                {
                    int num3 = _settings.Width / 4;
                    if (lakeXs.Count >= LakeCapacity - 1)
                    {
                        break;
                    }

                    while (num3 > 0)
                    {
                        bool flag = false;
                        num3--;
                        int num4 = _random.Next(LakesBeachAvoidance, _settings.Width - LakesBeachAvoidance);
                        if (_settings.Anniversary && !_settings.Remix)
                        {
                            num4 = _random.Next((int)((double)_settings.Width * 0.15), (int)((double)_settings.Width * 0.85));
                        }
                        else
                        {
                            while ((double)num4 > (double)_settings.Width * 0.45 && (double)num4 < (double)_settings.Width * 0.55)
                            {
                                num4 = _random.Next(LakesBeachAvoidance, _settings.Width - LakesBeachAvoidance);
                            }
                        }
                        long globalX = checked(regionStart + num4);
                        for (int j = 0; j < lakeXs.Count; j++)
                        {
                            if (Math.Abs(globalX - lakeXs[j]) < 150)
                            {
                                flag = true;
                                break;
                            }
                        }
                        for (int k = 0; k < _region._webMountCaves.Count; k++)
                        {
                            if (Math.Abs(num4 - _region._webMountCaves[k].X) < 100)
                            {
                                flag = true;
                                break;
                            }
                        }
                        for (int l = 0; l < _region._lakeTunnelXs.Count; l++)
                        {
                            if (Math.Abs(num4 - _region._lakeTunnelXs[l]) < 100)
                            {
                                flag = true;
                                break;
                            }
                        }
                        if (!flag)
                        {
                            int num5 = (int)_region._surfaceLow - 20;
                            while (!Cell(num4, num5).HasTile)
                            {
                                num5++;
                                if ((double)num5 >= _region._worldSurface || Cell(num4, num5).WallType > 0)
                                {
                                    flag = true;
                                    break;
                                }
                            }
                            if (Cell(num4, num5).TileType == 53)
                            {
                                flag = true;
                            }
                            if (!flag)
                            {
                                int num6 = 50;
                                for (int m = num4 - num6; m <= num4 + num6; m++)
                                {
                                    for (int n = num5 - num6; n <= num5 + num6; n++)
                                    {
                                        if (Cell(m, n).TileType == 203 || Cell(m, n).TileType == 25)
                                        {
                                            flag = true;
                                            break;
                                        }
                                    }
                                }
                                if (!flag)
                                {
                                    int num7 = num5;
                                    num6 = 20;
                                    while (!SolidCell(num4 - num6, num5) || !SolidCell(num4 + num6, num5))
                                    {
                                        num5++;
                                        if ((double)num5 > _region._worldSurface - 50.0)
                                        {
                                            flag = true;
                                        }
                                    }
                                    if (num5 - num7 <= 10)
                                    {
                                        num6 = 60;
                                        for (int num8 = num4 - num6; num8 <= num4 + num6; num8++)
                                        {
                                            int y = num5 - 20;
                                            if (Cell(num8, y).HasTile || Cell(num8, y).WallType > 0)
                                            {
                                                flag = true;
                                            }
                                        }
                                        if (!flag)
                                        {
                                            int num9 = 0;
                                            for (int num10 = num4 - num6; num10 <= num4 + num6; num10++)
                                            {
                                                for (int num11 = num5; num11 <= num5 + num6 * 2; num11++)
                                                {
                                                    if (SolidCell(num10, num11))
                                                    {
                                                        num9++;
                                                    }
                                                }
                                            }
                                            int num12 = (num6 * 2 + 1) * (num6 * 2 + 1);
                                            if (!((double)num9 < (double)num12 * 0.8) && !_region.DesertState.Underground.IntersectsWith(new Rectangle(num4 - 8, num5 - 8, 16, 16)))
                                            {
                                                SonOfLakinater(num4, num5);
                                                lakeXs.Add(globalX);

                                                break;
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                _region.LakeXs = lakeXs.AsReadOnly();
            }
        private void SonOfLakinater(int i, int j, double strengthMultiplier = 1.0)
        {

            bool lava = false;
            if (_settings.Good && _random.Next(3) == 0)
            {
                lava = true;
            }
            double num = (double)_random.Next(15, 31) * strengthMultiplier;
            double num2 = _random.Next(30, 61);
            if (_random.Next(5) == 0)
            {
                num *= 1.3;
                num2 *= 1.3;
            }
            if (_settings.Drunk)
            {
                num *= 1.3;
                num2 *= 1.3;
            }
            Vector2D val = new Vector2D
            {
                X = i,
                Y = j
            };
            double num3 = _random.NextDouble() * 0.002;
            Vector2D val2 = default(Vector2D);
            if (_random.Next(4) != 0)
            {
                val2.X = (double)_random.Next(-15, 16) * 0.01;
            }
            else
            {
                val2.X = (double)_random.Next(-50, 51) * 0.01;
                num3 = _random.NextDouble() * 0.004 + 0.001;
            }
            val2.Y = (double)_random.Next(101) * 0.01;
            double num4 = num;
            double num5 = num2;
            while (num > 3.0 && num2 > 0.0)
            {
                num -= (double)_random.Next(11) * 0.1;
                num2 -= 1.0;
                int num6 = (int)(val.X - num * 4.0);
                int num7 = (int)(val.X + num * 4.0);
                int num8 = (int)(val.Y - num * 3.0);
                int num9 = (int)(val.Y + num * 2.0);
                if (num6 < 0)
                {
                    num6 = 0;
                }
                if (num7 > _settings.Width)
                {
                    num7 = _settings.Width;
                }
                if (num8 < 0)
                {
                    num8 = 0;
                }
                if (num9 > _settings.Height)
                {
                    num9 = _settings.Height;
                }
                num4 = num;
                for (int k = num6; k < num7; k++)
                {
                    for (int l = num8; l < num9; l++)
                    {
                        double value = Math.Abs((double)k - val.X) * 0.6;
                        double value2 = Math.Abs((double)l - val.Y) * 1.4;
                        double value3 = Math.Abs((double)k - val.X) * 0.3;
                        double value4 = Math.Abs((double)l - val.Y) * 5.0;
                        value = value + (value3 - value) * (num2 / num5);
                        value2 = value2 + (value4 - value2) * (num2 / num5);
                        double num10 = Math.Sqrt(value * value + value2 * value2);
                        int num11 = j + 5;
                        if (num10 < num4 * 0.4)
                        {
                            if (l >= j)
                            {
                                if (l <= j + 1)
                                {
                                    if (WillWaterPlacedHereStayPut(k, l))
                                    {
                                        Cell(k, l, true).LiquidAmount = byte.MaxValue;
                                        SetRegionalLava((k, l), lava);
                                    }
                                }
                                else
                                {
                                    Cell(k, l, true).LiquidAmount = byte.MaxValue;
                                    SetRegionalLava((k, l), lava);
                                }
                            }
                            Cell(k, l, true).HasTile = false;
                            if (Cell(k, l).TileType == 59 || Cell(k, l).TileType == 60)
                            {
                                SpreadGrass(k - 1, l, 59, 60);
                                SpreadGrass(k + 1, l, 59, 60);
                                SpreadGrass(k, l + 1, 59, 60);
                            }
                        }
                        else if (l > j + 1 && num10 < num4 && Cell(k, l).LiquidAmount == 0)
                        {
                            if (Math.Abs((double)k - val.X) * 0.8 < num4 && Cell(k, l).WallType > 0 && Cell(k - 1, l).WallType > 0 && Cell(k + 1, l).WallType > 0 && Cell(k, l + 1).WallType > 0)
                            {
                                Cell(k, l, true).HasTile = true;
                            }
                        }
                        else
                        {
                            if (l >= j || num2 != num5 - 1.0 || !((double)l > _region._surfaceLow - 20.0) || TileID.Sets.Clouds[Cell(k, l).TileType])
                            {
                                continue;
                            }
                            value = (double)Math.Abs(k - i) * 0.7;
                            value2 = (double)Math.Abs(l - num11) * 1.35;
                            num10 = Math.Sqrt(value * value + value2 * value2);
                            double num12 = num4 * 0.4;
                            double num13 = (double)Math.Abs(k - i) / (double)(num7 - i);
                            num13 = 1.0 - num13;
                            num13 *= 2.3;
                            num13 *= num13;
                            num13 *= num13;
                            if (l < num11 && value < num12 + (double)Math.Abs(l - num11) * 0.5 * num13)
                            {
                                Cell(k, l, true).HasTile = false;
                                if (Cell(k, l).TileType == 59 || Cell(k, l).TileType == 60)
                                {
                                    SpreadGrass(k - 1, l, 59, 60);
                                    SpreadGrass(k + 1, l, 59, 60);
                                    SpreadGrass(k, l + 1, 59, 60);
                                }
                            }
                        }
                    }
                }
                val += val2;
                val2.X += (double)_random.Next(-100, 101) * num3;
                val2.Y += (double)_random.Next(-100, 101) * 0.01;
                if (val2.X > 1.0)
                {
                    val2.X = 1.0;
                }
                if (val2.X < -1.0)
                {
                    val2.X = -1.0;
                }
                if (val2.Y > 1.0)
                {
                    val2.Y = 1.0;
                }
                double num14 = 0.5 * (1.0 - num2 / num5);
                if (val2.Y < num14)
                {
                    val2.Y = num14;
                }
            }
        }


        private bool WillWaterPlacedHereStayPut(int x, int y)
        {
            TileSnapshot bottom = Cell(x,y+1), left = Cell(x-1,y), right = Cell(x+1,y);
            return (bottom.LiquidAmount == 255 || bottom.HasTile && SolidGenerationMaterial(bottom.TileType)) &&
                   (left.LiquidAmount == 255 || left.HasTile && SolidGenerationMaterial(left.TileType)) &&
                   (right.LiquidAmount == 255 || right.HasTile && SolidGenerationMaterial(right.TileType));
        }
    }
}
