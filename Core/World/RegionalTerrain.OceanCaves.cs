using System;
using System.Collections.Generic;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        internal List<(int X, int Y)> OceanCaveTreasure { get; } = new();

        private void GenerateOceanCaves()
        {
            for (int side = 0; side < 2; side++)
            {
                if ((side == 0 && _settings.DungeonSide > 0) || (side == 1 && _settings.DungeonSide < 0)) continue;
                if (_random.Next(_settings.Remix ? 2 : 3) != 0 && !_settings.Drunk && !_settings.Anniversary) continue;
                int x = _random.Next(55, 95);
                if (side == 1) x = _random.Next(_settings.Width - 95, _settings.Width - 55);
                int y = 0;
                while (y < _settings.Height && !Cell(x, y).HasTile) y++;
                if (y == _settings.Height) throw new InvalidOperationException($"Ocean cave column {x} has no floor.");
                CarveOceanCave(x, y);
            }
        }

        private bool OceanCaveProtected(int x, int y)
        {
            ref TileSnapshot tile = ref Cell(x, y);
            return tile.WallType is 83 or 3 or (>= 7 and <= 9) or (>= 94 and <= 99) ||
                tile.TileType is 203 or 25 or 41 or 43 or 44 or 26 or 31;
        }

        private void CarveOceanCave(int i, int j)
        {
            (int X, int Y) treasure = default;
            double centerX = i, centerY = j, vx, vy;
            if (i < _settings.Width / 2)
            {
                vx = 0.25 + _random.NextDouble() * 0.25;
            }
            else
            {
                vx = -0.35 - _random.NextDouble() * 0.5;
            }
            vy = 0.4 + _random.NextDouble() * 0.25;
            ushort cavityType = 264;
            ushort sand = 53;
            ushort hardenedSand = 397;
            double radius = _random.Next(17, 25);
            double budget = _random.Next(600, 800);
            double minimumRadius = 4.0;
            bool diving = true;
            while (radius > minimumRadius && budget > 0.0)
            {
                bool placeSupport = true;
                bool fillColumn = true;
                bool open = true;
                if (centerX > (double)(BeachDistance - 50) && centerX < (double)(_settings.Width - BeachDistance + 50))
                {
                    radius *= 0.96;
                    budget *= 0.96;
                }
                if (radius < minimumRadius + 2.0 || budget < 20.0)
                {
                    open = false;
                }
                if (diving)
                {
                    radius -= 0.01 + _random.NextDouble() * 0.01;
                    budget -= 0.5;
                }
                else
                {
                    radius -= 0.02 + _random.NextDouble() * 0.02;
                    budget -= 1.0;
                }
                if (open)
                {
                    treasure.X = (int)centerX;
                    treasure.Y = (int)centerY;
                }
                int left = (int)(centerX - radius * 3.0);
                int right = (int)(centerX + radius * 3.0);
                int top = (int)(centerY - radius * 3.0);
                int bottom = (int)(centerY + radius * 3.0);
                if (left < 1)
                {
                    left = 1;
                }
                if (right > _settings.Width - 1)
                {
                    right = _settings.Width - 1;
                }
                if (top < 1)
                {
                    top = 1;
                }
                if (bottom > _settings.Height - 1)
                {
                    bottom = _settings.Height - 1;
                }
                for (int k = left; k < right; k++)
                {
                    for (int l = top; l < bottom; l++)
                    {
                        if (OceanCaveProtected(k, l))
                        {
                            continue;
                        }
                        double dx = k - centerX, dy = l - centerY;
                        double distance = Math.Sqrt(dx * dx + dy * dy);
                        if (open && distance < radius * 0.5 + 1.0)
                        {
                            Cell(k, l, true).TileType = cavityType;
                            Cell(k, l, true).HasTile = false;
                        }
                        else if (distance < radius * 1.5 + 1.0 && Cell(k, l).TileType != cavityType)
                        {
                            if ((double)l < centerY)
                            {
                                if ((vx < 0.0 && (double)k < centerX) || (vx > 0.0 && (double)k > centerX))
                                {
                                    if (distance < radius * 1.1 + 1.0)
                                    {
                                        Cell(k, l, true).TileType = hardenedSand;
                                        if (Cell(k, l).LiquidAmount == byte.MaxValue)
                                        {
                                            Cell(k, l, true).WallType = 0;
                                        }
                                    }
                                    else if (Cell(k, l).TileType != hardenedSand)
                                    {
                                        Cell(k, l, true).TileType = sand;
                                    }
                                }
                            }
                            else if ((vx < 0.0 && k < i) || (vx > 0.0 && k > i))
                            {
                                if (Cell(k, l).LiquidAmount == byte.MaxValue)
                                {
                                    Cell(k, l, true).WallType = 0;
                                }
                                Cell(k, l, true).TileType = sand;
                                Cell(k, l, true).HasTile = true;
                                if (k == (int)centerX && placeSupport)
                                {
                                    placeSupport = false;
                                    int supportHeight = 50 + _random.Next(3);
                                    int sandHeight = 43 + _random.Next(3);
                                    int supportWidth = 20 + _random.Next(3);
                                    int supportLeft = k;
                                    int supportRight = k + supportWidth;
                                    if (vx < 0.0)
                                    {
                                        supportLeft = k - supportWidth;
                                        supportRight = k;
                                    }
                                    if (budget < 100.0)
                                    {
                                        supportHeight = (int)((double)supportHeight * (budget / 100.0));
                                        sandHeight = (int)((double)sandHeight * (budget / 100.0));
                                        supportWidth = (int)((double)supportWidth * (budget / 100.0));
                                    }
                                    if (radius < minimumRadius + 5.0)
                                    {
                                        double scale = (radius - minimumRadius) / 5.0;
                                        supportHeight = (int)((double)supportHeight * scale);
                                        sandHeight = (int)((double)sandHeight * scale);
                                        supportWidth = (int)((double)supportWidth * scale);
                                    }
                                    for (int m = Math.Max(1, supportLeft); m <= Math.Min(_settings.Width - 2, supportRight); m++)
                                    {
                                        for (int n = l; n < Math.Min(_settings.Height, l + supportHeight) && !OceanCaveProtected(m, n); n++)
                                        {
                                            if (n > l + sandHeight)
                                            {
                                                if (SolidCell(m, n) && Cell(m, n).TileType != sand)
                                                {
                                                    break;
                                                }
                                                Cell(m, n, true).TileType = hardenedSand;
                                            }
                                            else
                                            {
                                                Cell(m, n, true).TileType = sand;
                                            }
                                            Cell(m, n, true).HasTile = true;
                                            if (_random.Next(3) == 0)
                                            {
                                                Cell(m - 1, n, true).TileType = sand;
                                                Cell(m - 1, n, true).HasTile = true;
                                            }
                                            if (_random.Next(3) == 0)
                                            {
                                                Cell(m + 1, n, true).TileType = sand;
                                                Cell(m + 1, n, true).HasTile = true;
                                            }
                                        }
                                    }
                                }
                            }
                        }
                        if (distance < radius * 1.3 + 1.0 && l > j - 10)
                        {
                            ref TileSnapshot filled = ref Cell(k, l, true);
                            filled.LiquidAmount = byte.MaxValue;
                            if (filled.LiquidKind == LiquidKind.None) filled.LiquidKind = LiquidKind.Water;
                        }
                        if (!fillColumn || k != (int)centerX || !((double)l > centerY))
                        {
                            continue;
                        }
                        fillColumn = false;
                        int columnStart = Math.Max(0, k - 2);
                        int columnEnd = Math.Min(_settings.Width - 1, k + 2);
                        int rowEnd = Math.Min(_settings.Height, l + 100);
                        for (int column = columnStart; column <= columnEnd; column++)
                        {
                            for (int row = l; row < rowEnd; row++)
                            {
                                if (!OceanCaveProtected(column, row))
                                {
                                    ref TileSnapshot filled = ref Cell(column, row, true);
                                    filled.LiquidAmount = byte.MaxValue;
                                    if (filled.LiquidKind == LiquidKind.None) filled.LiquidKind = LiquidKind.Water;
                                }
                            }
                        }
                    }
                }
                centerX += vx;
                centerY += vy;
                vx += _random.NextDouble() * 0.1 - 0.05;
                vy += _random.NextDouble() * 0.1 - 0.05;
                if (diving)
                {
                    if (centerY > ((double)_region._worldSurface * 2.0 + (double)_region._rockLayer) / 3.0 && centerY > (double)(j + 30))
                    {
                        diving = false;
                    }
                    vy = Math.Clamp(vy, 0.35, 1.0);
                }
                else
                {
                    if (centerX < (double)(_settings.Width / 2))
                    {
                        if (vx < 0.5)
                        {
                            vx += 0.02;
                        }
                    }
                    else if (vx > -0.5)
                    {
                        vx -= 0.02;
                    }
                    if (!open)
                    {
                        if (vy < 0.0)
                        {
                            vy *= 0.95;
                        }
                        vy += 0.04;
                    }
                    else if (centerY < ((double)_region._worldSurface * 4.0 + (double)_region._rockLayer) / 5.0)
                    {
                        if (vy < 0.0)
                        {
                            vy *= 0.97;
                        }
                        vy += 0.02;
                    }
                    else if (vy > -0.1)
                    {
                        vy *= 0.99;
                        vy -= 0.01;
                    }
                    vy = Math.Clamp(vy, -1.0, 1.0);
                }
                if (centerX < (double)(_settings.Width / 2))
                {
                    vx = Math.Clamp(vx, 0.1, 1.0);
                }
                else
                {
                    vx = Math.Clamp(vx, -1.0, -0.1);
                }
            }
            OceanCaveTreasure.Add(treasure);
        }
    }
}
