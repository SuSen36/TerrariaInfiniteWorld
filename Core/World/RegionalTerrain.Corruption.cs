using System;
using System.Collections.Generic;
using ReLogic.Utilities;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private readonly Dictionary<ChunkCoord, (int Index, TileSnapshot Tile)[]> _evilSurface = new();

    internal void ApplyCorruptionSurface(ChunkGenContext ctx)
    {
        int left = ChunkGeometry.FloorMod(ctx.ChunkStartX, Settings.Width);
        ChunkCoord owner = ctx.Geometry.GetChunkCoord(left, ctx.ChunkStartY);
        if (_evilSurface.TryGetValue(owner, out (int Index, TileSnapshot Tile)[]? entries))
        {
            foreach ((int index, TileSnapshot tile) in entries)
                ctx.Chunk.SetTileWithoutDirty(index / ctx.Geometry.Height, index % ctx.Geometry.Height, tile);
        }
    }

    private sealed partial class BatchField
    {
        private void GenerateCorruption()
            {
                if (_settings.DungeonLocation <= 0 || _settings.DungeonLocation >= _settings.Width)
                    throw new InvalidOperationException("Corruption requires Reset dungeonLocation.");
                int num = _settings.Width;
                int num2 = 0;
                int num3 = _settings.Width;
                int num4 = 0;
                for (int x = 0; x < _settings.Width; x++)
                {
                    bool jungle = false;
                    bool ice = false;
                    for (int y = 0; y < _region._worldSurface;)
                    {
                        ReadOnlySpan<TileSnapshot> column = ReadStoneColumn(x, y, _region._worldSurface - y);
                        foreach (ref readonly TileSnapshot tile in column)
                        {
                            if (jungle && ice) break;
                            if (!tile.HasTile) continue;
                            jungle |= tile.TileType == TileID.JungleGrass;
                            ice |= tile.TileType is TileID.SnowBlock or TileID.IceBlock;
                        }
                        y += column.Length;
                    }
                    if (jungle)
                    {
                        num = Math.Min(x, num);
                        num2 = x;
                    }
                    if (ice)
                    {
                        num3 = Math.Min(x, num3);
                        num4 = x;
                    }
                }
                int num5 = 10;
                num -= num5;
                num2 += num5;
                num3 -= num5;
                num4 += num5;
                int num6 = 500;
                int num7 = 100;
                bool both = _settings.Drunk || _settings.BothEvils;
                bool flag = _settings.Crimson;
                double num8 = (double)_settings.Width * 0.00045;
                if (_settings.Remix)
                {
                    num8 *= 2.0;
                }
                else if (_settings.Anniversary)
                {
                    num6 *= 2;
                    num7 *= 2;
                }
                if (both)
                {
                    flag = true;
                    if (!_settings.BothEvils) num8 /= 2.0;
                }
                if (flag)
                {

                    for (int k = 0; (double)k < num8; k++)
                    {
                        int num9 = num3;
                        int num10 = num4;
                        int num11 = num;
                        int num12 = num2;

                        bool flag2 = false;
                        int num13 = 0;
                        int num14 = 0;
                        int num15 = 0;
                        while (!flag2)
                        {
                            flag2 = true;
                            int num16 = _settings.Width / 2;
                            int num17 = 200;
                            if (both)
                            {
                                num17 = 100;
                                num13 = ((!_settings.CrimsonLeft) ? _random.Next((int)((double)_settings.Width * 0.5), _settings.Width - num6) : _random.Next(num6, (int)((double)_settings.Width * 0.5)));
                            }
                            else
                            {
                                num13 = _random.Next(num6, _settings.Width - num6);
                            }
                            num14 = num13 - _random.Next(200) - 100;
                            num15 = num13 + _random.Next(200) + 100;
                            if (num14 < BeachDistance)
                            {
                                num14 = BeachDistance;
                            }
                            if (num15 > _settings.Width - BeachDistance)
                            {
                                num15 = _settings.Width - BeachDistance;
                            }
                            if (num13 < num14 + 50)
                            {
                                num13 = num14 + 50;
                            }
                            if (num13 > num15 - 50)
                            {
                                num13 = num15 - 50;
                            }
                            if (_settings.DungeonSide < 0 && num14 < 400)
                            {
                                num14 = 400;
                            }
                            else if (_settings.DungeonSide > 0 && num14 > _settings.Width - 400)
                            {
                                num14 = _settings.Width - 400;
                            }
                            if (num14 < _settings.DungeonLocation + num7 && num15 > _settings.DungeonLocation - num7)
                            {
                                flag2 = false;
                            }
                            if (!_settings.Remix)
                            {
                                if (!_settings.Anniversary)
                                {
                                    if (num13 > num16 - num17 && num13 < num16 + num17)
                                    {
                                        flag2 = false;
                                    }
                                    if (num14 > num16 - num17 && num14 < num16 + num17)
                                    {
                                        flag2 = false;
                                    }
                                    if (num15 > num16 - num17 && num15 < num16 + num17)
                                    {
                                        flag2 = false;
                                    }
                                }
                                if (num13 > _region.DesertState.Underground.X && num13 < _region.DesertState.Underground.X + _region.DesertState.Underground.Width)
                                {
                                    flag2 = false;
                                }
                                if (num14 > _region.DesertState.Underground.X && num14 < _region.DesertState.Underground.X + _region.DesertState.Underground.Width)
                                {
                                    flag2 = false;
                                }
                                if (num15 > _region.DesertState.Underground.X && num15 < _region.DesertState.Underground.X + _region.DesertState.Underground.Width)
                                {
                                    flag2 = false;
                                }
                                if (num14 < num10 && num15 > num9)
                                {
                                    num9++;
                                    num10--;
                                    flag2 = false;
                                }
                                if (num14 < num12 && num15 > num11)
                                {
                                    num11++;
                                    num12--;
                                    flag2 = false;
                                }
                            }
                        }
                        CrimStart(num13, (int)_region._surfaceLow - 10);
                        for (int l = num14; l < num15; l++)
                        {
                            for (int m = (int)_region._surfaceLow; (double)m < _region._worldSurface - 1.0; m++)
                            {
                                if (Cell(l, m).HasTile)
                                {
                                    int num18 = m + _random.Next(10, 14);
                                    for (int n = m; n < num18; n++)
                                    {
                                        if (Cell(l, n).TileType == 60 && l >= num14 + _random.Next(5) && l < num15 - _random.Next(5))
                                        {
                                            Cell(l, n, true).TileType = 662;
                                        }
                                    }
                                    break;
                                }
                            }
                        }
                        ConvertEvilSurface((num14, num15), true);
                        int num22 = _random.Next(10, 15);
                        for (int num23 = 0; num23 < num22; num23++)
                        {
                            int num24 = 0;
                            bool flag4 = false;
                            int num25 = 0;
                            while (!flag4)
                            {
                                num24++;
                                int x = _random.Next(num14 - num25, num15 + num25);
                                int num26 = _random.Next((int)(_region._worldSurface - (double)(num25 / 2)), (int)(_region._worldSurface + 100.0 + (double)num25));
                                while (OceanDepths(x, num26))
                                {
                                    x = _random.Next(num14 - num25, num15 + num25);
                                    num26 = _random.Next((int)(_region._worldSurface - (double)(num25 / 2)), (int)(_region._worldSurface + 100.0 + (double)num25));
                                }
                                if (num24 > 100)
                                {
                                    num25++;
                                    num24 = 0;
                                }
                                if (!Cell(x, num26).HasTile)
                                {
                                    for (; !Cell(x, num26).HasTile; num26++)
                                    {
                                    }
                                    num26--;
                                }
                                else
                                {
                                    while (Cell(x, num26).HasTile && (double)num26 > _region._worldSurface)
                                    {
                                        num26--;
                                    }
                                }
                                if ((num25 > 10 || (Cell(x, num26 + 1).HasTile && Cell(x, num26 + 1).TileType == 203)) && !IsTileNearby(x, num26, 26, 3))
                                {
                                    PlaceAltar(x, num26, 26, 1);
                                    if (Cell(x, num26).TileType == 26)
                                    {
                                        flag4 = true;
                                    }
                                }
                                if (num25 > 100)
                                {
                                    flag4 = true;
                                }
                            }
                        }
                    }
                    CrimPlaceHearts();
                }
                if (both)
                {
                    flag = false;
                }
                if (!flag)
                {

                    for (int num27 = 0; (double)num27 < num8; num27++)
                    {
                        int num28 = num3;
                        int num29 = num4;
                        int num30 = num;
                        int num31 = num2;
                        double value2 = (double)num27 / num8;

                        bool flag5 = false;
                        int num32 = 0;
                        int num33 = 0;
                        int num34 = 0;
                        while (!flag5)
                        {
                            flag5 = true;
                            int num35 = _settings.Width / 2;
                            int num36 = 200;
                            num32 = ((!both) ? _random.Next(num6, _settings.Width - num6) : (_settings.CrimsonLeft ? _random.Next((int)((double)_settings.Width * 0.5), _settings.Width - num6) : _random.Next(num6, (int)((double)_settings.Width * 0.5))));
                            num33 = num32 - _random.Next(200) - 100;
                            num34 = num32 + _random.Next(200) + 100;
                            if (num33 < BeachDistance)
                            {
                                num33 = BeachDistance;
                            }
                            if (num34 > _settings.Width - BeachDistance)
                            {
                                num34 = _settings.Width - BeachDistance;
                            }
                            if (num32 < num33 + 50)
                            {
                                num32 = num33 + 50;
                            }
                            if (num32 > num34 - 50)
                            {
                                num32 = num34 - 50;
                            }
                            if (num33 < _settings.DungeonLocation + num7 && num34 > _settings.DungeonLocation - num7)
                            {
                                flag5 = false;
                            }
                            if (!_settings.Remix)
                            {
                                if (!_settings.Anniversary)
                                {
                                    if (num32 > num35 - num36 && num32 < num35 + num36)
                                    {
                                        flag5 = false;
                                    }
                                    if (num33 > num35 - num36 && num33 < num35 + num36)
                                    {
                                        flag5 = false;
                                    }
                                    if (num34 > num35 - num36 && num34 < num35 + num36)
                                    {
                                        flag5 = false;
                                    }
                                }
                                if (num32 > _region.DesertState.Underground.X && num32 < _region.DesertState.Underground.X + _region.DesertState.Underground.Width)
                                {
                                    flag5 = false;
                                }
                                if (num33 > _region.DesertState.Underground.X && num33 < _region.DesertState.Underground.X + _region.DesertState.Underground.Width)
                                {
                                    flag5 = false;
                                }
                                if (num34 > _region.DesertState.Underground.X && num34 < _region.DesertState.Underground.X + _region.DesertState.Underground.Width)
                                {
                                    flag5 = false;
                                }
                                if (num33 < num29 && num34 > num28)
                                {
                                    num28++;
                                    num29--;
                                    flag5 = false;
                                }
                                if (num33 < num31 && num34 > num30)
                                {
                                    num30++;
                                    num31--;
                                    flag5 = false;
                                }
                            }
                        }
                        int num37 = 0;
                        for (int num38 = num33; num38 < num34; num38++)
                        {
                            if (num37 > 0)
                            {
                                num37--;
                            }
                            if (num38 == num32 || num37 == 0)
                            {
                                for (int num39 = (int)_region._surfaceLow; (double)num39 < _region._worldSurface - 1.0; num39++)
                                {
                                    if (Cell(num38, num39).HasTile || Cell(num38, num39).WallType > 0)
                                    {
                                        if (num38 == num32)
                                        {
                                            num37 = 20;
                                            ChasmRunner(num38, num39, _random.Next(150) + 150, makeOrb: true);
                                        }
                                        else if (_random.Next(35) == 0 && num37 == 0)
                                        {
                                            num37 = 30;
                                            bool makeOrb = true;
                                            ChasmRunner(num38, num39, _random.Next(50) + 50, makeOrb);
                                        }
                                        break;
                                    }
                                }
                            }
                            for (int num40 = (int)_region._surfaceLow; (double)num40 < _region._worldSurface - 1.0; num40++)
                            {
                                if (Cell(num38, num40).HasTile)
                                {
                                    int num41 = num40 + _random.Next(10, 14);
                                    for (int num42 = num40; num42 < num41; num42++)
                                    {
                                        if (Cell(num38, num42).TileType == 60 && num38 >= num33 + _random.Next(5) && num38 < num34 - _random.Next(5))
                                        {
                                            Cell(num38, num42, true).TileType = 661;
                                        }
                                    }
                                    break;
                                }
                            }
                        }
                        ConvertEvilSurface((num33, num34), false);
                        for (int num46 = num33; num46 < num34; num46++)
                        {
                            for (int num47 = 0; num47 < _settings.Height - 50; num47++)
                            {
                                if (Cell(num46, num47) is { HasTile: true, TileType: 31 })
                                {
                                    int num48 = num46 - 13;
                                    int num49 = num46 + 13;
                                    int num50 = num47 - 13;
                                    int num51 = num47 + 13;
                                    for (int num52 = num48; num52 < num49; num52++)
                                    {
                                        if (num52 > 10 && num52 < _settings.Width - 10)
                                        {
                                            for (int num53 = num50; num53 < num51; num53++)
                                            {
                                                if (Math.Abs(num52 - num46) + Math.Abs(num53 - num47) < 9 + _random.Next(11) && _random.Next(3) != 0 && Cell(num52, num53).TileType != 31)
                                                {
                                                    Cell(num52, num53, true).HasTile = true;
                                                    Cell(num52, num53, true).TileType = 25;
                                                    if (Math.Abs(num52 - num46) <= 1 && Math.Abs(num53 - num47) <= 1)
                                                    {
                                                        Cell(num52, num53, true).HasTile = false;
                                                    }
                                                }
                                                if (Cell(num52, num53).TileType != 31 && Math.Abs(num52 - num46) <= 2 + _random.Next(3) && Math.Abs(num53 - num47) <= 2 + _random.Next(3))
                                                {
                                                    Cell(num52, num53, true).HasTile = false;
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                foreach ((ChunkCoord key, HashSet<int> indices) in _surfaceWrites)
                {
                    JungleBlock block = _blocks[checked((int)key.X) * _rows + key.Y]!;
                    List<(int Index, TileSnapshot Tile)> entries = new(indices.Count);
                    foreach (int index in indices)
                        if (!block.Dirty[index]) entries.Add((index, block.Tiles[index]));
                    if (entries.Count != 0) _region._evilSurface.Add(key, entries.ToArray());
                }
                _surfaceWrites.Clear();
            }
        private void ChasmRunnerSideways(int i, int j, int direction, int steps)
        {

            double num = steps;
            Vector2D val = new Vector2D
            {
                X = i,
                Y = j
            };
            Vector2D val2 = new Vector2D
            {
                X = (double)_random.Next(10, 21) * 0.1 * (double)direction,
                Y = (double)_random.Next(-10, 10) * 0.01
            };
            double num2 = _random.Next(5) + 7;
            while (num2 > 0.0)
            {
                if (num > 0.0)
                {
                    num2 += (double)_random.Next(3);
                    num2 -= (double)_random.Next(3);
                    if (num2 < 7.0)
                    {
                        num2 = 7.0;
                    }
                    if (num2 > 20.0)
                    {
                        num2 = 20.0;
                    }
                    if (num == 1.0 && num2 < 10.0)
                    {
                        num2 = 10.0;
                    }
                }
                else
                {
                    num2 -= (double)_random.Next(4);
                }
                if (val.Y > _region._rockLayer && num > 0.0)
                {
                    num = 0.0;
                }
                num -= 1.0;
                int num3 = (int)(val.X - num2 * 0.5);
                int num4 = (int)(val.X + num2 * 0.5);
                int num5 = (int)(val.Y - num2 * 0.5);
                int num6 = (int)(val.Y + num2 * 0.5);
                if (num3 < 0)
                {
                    num3 = 0;
                }
                if (num4 > _settings.Width - 1)
                {
                    num4 = _settings.Width - 1;
                }
                if (num5 < 0)
                {
                    num5 = 0;
                }
                if (num6 > _settings.Height)
                {
                    num6 = _settings.Height;
                }
                for (int k = num3; k < num4; k++)
                {
                    for (int l = num5; l < num6; l++)
                    {
                        if (Math.Abs((double)k - val.X) + Math.Abs((double)l - val.Y) < num2 * 0.5 * (1.0 + (double)_random.Next(-10, 11) * 0.015) && Cell(k, l).TileType != 31 && Cell(k, l).TileType != 22)
                        {
                            Cell(k, l, true).HasTile = false;
                        }
                    }
                }
                val += val2;
                val2.Y += (double)_random.Next(-10, 10) * 0.1;
                if (val.Y < (double)(j - 20))
                {
                    val2.Y += (double)_random.Next(20) * 0.01;
                }
                if (val.Y > (double)(j + 20))
                {
                    val2.Y -= (double)_random.Next(20) * 0.01;
                }
                if (val2.Y < -0.5)
                {
                    val2.Y = -0.5;
                }
                if (val2.Y > 0.5)
                {
                    val2.Y = 0.5;
                }
                val2.X += (double)_random.Next(-10, 11) * 0.01;
                switch (direction)
                {
                case -1:
                    if (val2.X > -0.5)
                    {
                        val2.X = -0.5;
                    }
                    if (val2.X < -2.0)
                    {
                        val2.X = -2.0;
                    }
                    break;
                case 1:
                    if (val2.X < 0.5)
                    {
                        val2.X = 0.5;
                    }
                    if (val2.X > 2.0)
                    {
                        val2.X = 2.0;
                    }
                    break;
                }
                num3 = (int)(val.X - num2 * 1.1);
                num4 = (int)(val.X + num2 * 1.1);
                num5 = (int)(val.Y - num2 * 1.1);
                num6 = (int)(val.Y + num2 * 1.1);
                if (num3 < 1)
                {
                    num3 = 1;
                }
                if (num4 > _settings.Width - 1)
                {
                    num4 = _settings.Width - 1;
                }
                if (num5 < 0)
                {
                    num5 = 0;
                }
                if (num6 > _settings.Height)
                {
                    num6 = _settings.Height;
                }
                for (int m = num3; m < num4; m++)
                {
                    for (int n = num5; n < num6; n++)
                    {
                        if (Math.Abs((double)m - val.X) + Math.Abs((double)n - val.Y) < num2 * 1.1 * (1.0 + (double)_random.Next(-10, 11) * 0.015) && Cell(m, n).WallType != 3)
                        {
                            if (Cell(m, n).TileType != 25 && n > j + _random.Next(3, 20))
                            {
                                Cell(m, n, true).HasTile = true;
                            }
                            Cell(m, n, true).HasTile = true;
                            if (Cell(m, n).TileType != 31 && Cell(m, n).TileType != 22)
                            {
                                Cell(m, n, true).TileType = 25;
                            }
                            if (Cell(m, n).WallType == 2)
                            {
                                Cell(m, n, true).WallType = 0;
                            }
                        }
                    }
                }
                for (int num7 = num3; num7 < num4; num7++)
                {
                    for (int num8 = num5; num8 < num6; num8++)
                    {
                        if (Math.Abs((double)num7 - val.X) + Math.Abs((double)num8 - val.Y) < num2 * 1.1 * (1.0 + (double)_random.Next(-10, 11) * 0.015) && Cell(num7, num8).WallType != 3)
                        {
                            if (Cell(num7, num8).TileType != 31 && Cell(num7, num8).TileType != 22)
                            {
                                Cell(num7, num8, true).TileType = 25;
                            }
                            Cell(num7, num8, true).HasTile = true;
                            PlaceEvilWall(num7, num8, 3, mute: true);
                        }
                    }
                }
            }
            if (_random.Next(3) == 0)
            {
                int num9 = (int)val.X;
                int num10;
                for (num10 = (int)val.Y; !Cell(num9, num10).HasTile; num10++)
                {
                }
                RunUnderworldRunner(num9, num10, _random.Next(2, 6), _random.Next(3, 7), 22);
            }
        }

        private void CrimStart(int i, int j)
        {

            int crimDir = 1;
            int k = j;
            if ((double)k > _region._worldSurface)
            {
                k = (int)_region._worldSurface;
            }
            for (; !SolidCell(i, k); k++)
            {
            }
            int num = k;
            Vector2D val = default(Vector2D);
            val = new Vector2D((double)i, (double)k);
            Vector2D val2 = default(Vector2D);
            val2 = new Vector2D((double)_random.Next(-20, 21) * 0.1, (double)_random.Next(20, 201) * 0.01);
            if (val2.X < 0.0)
            {
                crimDir = -1;
            }
            double num2 = _random.Next(15, 26);
            bool flag = true;
            int num3 = 0;
            while (flag)
            {
                num2 += (double)_random.Next(-50, 51) * 0.01;
                if (num2 < 15.0)
                {
                    num2 = 15.0;
                }
                if (num2 > 25.0)
                {
                    num2 = 25.0;
                }
                for (int l = (int)(val.X - num2 / 2.0); (double)l < val.X + num2 / 2.0; l++)
                {
                    for (int m = (int)(val.Y - num2 / 2.0); (double)m < val.Y + num2 / 2.0; m++)
                    {
                        if (m > num)
                        {
                            if (Math.Abs((double)l - val.X) + Math.Abs((double)m - val.Y) < num2 * 0.3)
                            {
                                Cell(l, m, true).HasTile = false;
                                Cell(l, m, true).WallType = 83;
                            }
                            else if (Math.Abs((double)l - val.X) + Math.Abs((double)m - val.Y) < num2 * 0.8 && Cell(l, m).WallType != 83)
                            {
                                Cell(l, m, true).HasTile = true;
                                Cell(l, m, true).TileType = 203;
                                if (Math.Abs((double)l - val.X) + Math.Abs((double)m - val.Y) < num2 * 0.6)
                                {
                                    Cell(l, m, true).WallType = 83;
                                }
                            }
                        }
                        else if (Math.Abs((double)l - val.X) + Math.Abs((double)m - val.Y) < num2 * 0.3 && Cell(l, m).HasTile)
                        {
                            Cell(l, m, true).HasTile = false;
                            Cell(l, m, true).WallType = 83;
                        }
                    }
                }
                if (val.X > (double)(i + 50))
                {
                    num3 = -100;
                }
                if (val.X < (double)(i - 50))
                {
                    num3 = 100;
                }
                if (num3 < 0)
                {
                    val2.X -= (double)_random.Next(20, 51) * 0.01;
                }
                else if (num3 > 0)
                {
                    val2.X += (double)_random.Next(20, 51) * 0.01;
                }
                else
                {
                    val2.X += (double)_random.Next(-50, 51) * 0.01;
                }
                val2.Y += (double)_random.Next(-50, 51) * 0.01;
                if (val2.Y < 0.25)
                {
                    val2.Y = 0.25;
                }
                if (val2.Y > 2.0)
                {
                    val2.Y = 2.0;
                }
                if (val2.X < -2.0)
                {
                    val2.X = -2.0;
                }
                if (val2.X > 2.0)
                {
                    val2.X = 2.0;
                }
                val += val2;
                if (val.Y > _region._worldSurface + 100.0)
                {
                    flag = false;
                }
            }
            num2 = _random.Next(40, 55);
            for (int n = 0; n < 50; n++)
            {
                int num4 = (int)val.X + _random.Next(-20, 21);
                int num5 = (int)val.Y + _random.Next(-20, 21);
                for (int num6 = (int)((double)num4 - num2 / 2.0); (double)num6 < (double)num4 + num2 / 2.0; num6++)
                {
                    for (int num7 = (int)((double)num5 - num2 / 2.0); (double)num7 < (double)num5 + num2 / 2.0; num7++)
                    {
                        double num8 = Math.Abs(num6 - num4);
                        double num9 = Math.Abs(num7 - num5);
                        double num10 = 1.0 + (double)_random.Next(-20, 21) * 0.01;
                        double num11 = 1.0 + (double)_random.Next(-20, 21) * 0.01;
                        double num12 = num8 * num10;
                        num9 *= num11;
                        double num13 = Math.Sqrt(num12 * num12 + num9 * num9);
                        if (num13 < num2 * 0.25)
                        {
                            Cell(num6, num7, true).HasTile = false;
                            Cell(num6, num7, true).WallType = 83;
                        }
                        else if (num13 < num2 * 0.4 && Cell(num6, num7).WallType != 83)
                        {
                            Cell(num6, num7, true).HasTile = true;
                            Cell(num6, num7, true).TileType = 203;
                            if (num13 < num2 * 0.35)
                            {
                                Cell(num6, num7, true).WallType = 83;
                            }
                        }
                    }
                }
            }
            int num14 = _random.Next(5, 9);
            Vector2D[] array = new Vector2D[num14];
            Vector2D val3 = default(Vector2D);
            for (int num15 = 0; num15 < num14; num15++)
            {
                int num16 = (int)val.X;
                int num17 = (int)val.Y;
                int num18 = 0;
                bool flag2 = true;
                val3 = new Vector2D((double)_random.Next(-20, 21) * 0.15, (double)_random.Next(0, 21) * 0.15);
                while (flag2)
                {
                    val3 = new Vector2D((double)_random.Next(-20, 21) * 0.15, (double)_random.Next(0, 21) * 0.15);
                    while (Math.Abs(val3.X) + Math.Abs(val3.Y) < 1.5)
                    {
                        val3 = new Vector2D((double)_random.Next(-20, 21) * 0.15, (double)_random.Next(0, 21) * 0.15);
                    }
                    flag2 = false;
                    for (int num19 = 0; num19 < num15; num19++)
                    {
                        if (val2.X > array[num19].X - 0.75 && val2.X < array[num19].X + 0.75 && val2.Y > array[num19].Y - 0.75 && val2.Y < array[num19].Y + 0.75)
                        {
                            flag2 = true;
                            num18++;
                            break;
                        }
                    }
                    if (num18 > 10000)
                    {
                        break;
                    }
                }
                array[num15] = val3;
                CrimVein(new Vector2D((double)num16, (double)num17), val3);
            }
            int num20 = _settings.Width;
            int num21 = 0;
            val.X = i;
            val.Y = num;
            num2 = _random.Next(25, 35);
            double num22 = _random.Next(0, 6);
            for (int num23 = 0; num23 < 50; num23++)
            {
                if (num22 > 0.0)
                {
                    double num24 = (double)_random.Next(10, 30) * 0.01;
                    num22 -= num24;
                    val.Y -= num24;
                }
                int num25 = (int)val.X + _random.Next(-2, 3);
                int num26 = (int)val.Y + _random.Next(-2, 3);
                for (int num27 = (int)((double)num25 - num2 / 2.0); (double)num27 < (double)num25 + num2 / 2.0; num27++)
                {
                    for (int num28 = (int)((double)num26 - num2 / 2.0); (double)num28 < (double)num26 + num2 / 2.0; num28++)
                    {
                        double num29 = Math.Abs(num27 - num25);
                        double num30 = Math.Abs(num28 - num26);
                        double num31 = 1.0 + (double)_random.Next(-20, 21) * 0.005;
                        double num32 = 1.0 + (double)_random.Next(-20, 21) * 0.005;
                        double num33 = num29 * num31;
                        num30 *= num32;
                        double num34 = Math.Sqrt(num33 * num33 + num30 * num30);
                        if (num34 < num2 * 0.2 * ((double)_random.Next(90, 111) * 0.01))
                        {
                            Cell(num27, num28, true).HasTile = false;
                            Cell(num27, num28, true).WallType = 83;
                        }
                        else
                        {
                            if (!(num34 < num2 * 0.45))
                            {
                                continue;
                            }
                            if (num27 < num20)
                            {
                                num20 = num27;
                            }
                            if (num27 > num21)
                            {
                                num21 = num27;
                            }
                            if (Cell(num27, num28).WallType != 83)
                            {
                                Cell(num27, num28, true).HasTile = true;
                                Cell(num27, num28, true).TileType = 203;
                                if (num34 < num2 * 0.35)
                                {
                                    Cell(num27, num28, true).WallType = 83;
                                }
                            }
                        }
                    }
                }
            }
            for (int num35 = num20; num35 <= num21; num35++)
            {
                int num36;
                for (num36 = num; (Cell(num35, num36).TileType == 203 && Cell(num35, num36).HasTile) || Cell(num35, num36).WallType == 83; num36++)
                {
                }
                int num37 = _random.Next(15, 20);
                for (; !Cell(num35, num36).HasTile; num36++)
                {
                    if (num37 <= 0)
                    {
                        break;
                    }
                    if (Cell(num35, num36).WallType == 83)
                    {
                        break;
                    }
                    num37--;
                    Cell(num35, num36, true).TileType = 203;
                    Cell(num35, num36, true).HasTile = true;
                }
            }
            CrimEnt(val, crimDir);
        }

        private void CrimPlaceHearts()
        {
            int num = 16;
            for (int i = 0; i < _heartPositions.Count; i++)
            {
                num = _random.Next(16, 21);
                int x = _heartPositions[i].X;
                int y = _heartPositions[i].Y;
                for (int j = x - num / 2; j < x + num / 2; j++)
                {
                    for (int k = y - num / 2; k < y + num / 2; k++)
                    {
                        double num2 = Math.Abs(j - x);
                        double num3 = Math.Abs(k - y);
                        if (Math.Sqrt(num2 * num2 + num3 * num3) < (double)num * 0.4)
                        {
                            Cell(j, k, true).HasTile = true;
                            Cell(j, k, true).TileType = 203;
                            Cell(j, k, true).WallType = 83;
                        }
                    }
                }
            }
            for (int l = 0; l < _heartPositions.Count; l++)
            {
                num = _random.Next(10, 14);
                int x2 = _heartPositions[l].X;
                int y2 = _heartPositions[l].Y;
                for (int m = x2 - num / 2; m < x2 + num / 2; m++)
                {
                    for (int n = y2 - num / 2; n < y2 + num / 2; n++)
                    {
                        double num4 = Math.Abs(m - x2);
                        double num5 = Math.Abs(n - y2);
                        if (Math.Sqrt(num4 * num4 + num5 * num5) < (double)num * 0.3)
                        {
                            Cell(m, n, true).HasTile = false;
                            Cell(m, n, true).WallType = 83;
                        }
                    }
                }
            }
            for (int num6 = 0; num6 < _heartPositions.Count; num6++)
            {
                AddShadowOrb(_heartPositions[num6].X, _heartPositions[num6].Y, _settings.BothEvils || _settings.Crimson);
            }
        }

        private void CrimEnt(Vector2D position, int crimDir)
        {

            double num = 0.0;
            double num2 = _random.Next(6, 11);
            bool flag = true;
            Vector2D val = default(Vector2D);
            val = new Vector2D(2.0, (double)_random.Next(-20, 0) * 0.01);
            val.X *= -crimDir;
            while (flag)
            {
                num += 1.0;
                if (num >= 20.0)
                {
                    flag = false;
                }
                num2 += (double)_random.Next(-10, 11) * 0.02;
                if (num2 < 6.0)
                {
                    num2 = 6.0;
                }
                if (num2 > 10.0)
                {
                    num2 = 10.0;
                }
                for (int i = (int)(position.X - num2 / 2.0); (double)i < position.X + num2 / 2.0; i++)
                {
                    for (int j = (int)(position.Y - num2 / 2.0); (double)j < position.Y + num2 / 2.0; j++)
                    {
                        double num3 = Math.Abs((double)i - position.X);
                        double num4 = Math.Abs((double)j - position.Y);
                        if (Math.Sqrt(num3 * num3 + num4 * num4) < num2 * 0.5 && Cell(i, j).HasTile && Cell(i, j).TileType == 203)
                        {
                            Cell(i, j, true).HasTile = false;
                            flag = true;
                            num = 0.0;
                        }
                    }
                }
                position += val;
            }
        }

        private void CrimVein(Vector2D position, Vector2D velocity)
        {

            double num = _random.Next(15, 26);
            bool flag = true;
            Vector2D val = velocity;
            Vector2D val2 = position;
            int num2 = _random.Next(100, 150);
            if (velocity.Y < 0.0)
            {
                num2 -= 25;
            }
            while (flag)
            {
                num += (double)_random.Next(-50, 51) * 0.02;
                if (num < 15.0)
                {
                    num = 15.0;
                }
                if (num > 25.0)
                {
                    num = 25.0;
                }
                for (int i = (int)(position.X - num / 2.0); (double)i < position.X + num / 2.0; i++)
                {
                    for (int j = (int)(position.Y - num / 2.0); (double)j < position.Y + num / 2.0; j++)
                    {
                        double num3 = Math.Abs((double)i - position.X);
                        double num4 = Math.Abs((double)j - position.Y);
                        double num5 = Math.Sqrt(num3 * num3 + num4 * num4);
                        if (num5 < num * 0.2)
                        {
                            Cell(i, j, true).HasTile = false;
                            Cell(i, j, true).WallType = 83;
                        }
                        else if (num5 < num * 0.5 && Cell(i, j).WallType != 83)
                        {
                            Cell(i, j, true).HasTile = true;
                            Cell(i, j, true).TileType = 203;
                            if (num5 < num * 0.4)
                            {
                                Cell(i, j, true).WallType = 83;
                            }
                        }
                    }
                }
                velocity.X += (double)_random.Next(-50, 51) * 0.05;
                velocity.Y += (double)_random.Next(-50, 51) * 0.05;
                if (velocity.Y < val.Y - 0.75)
                {
                    velocity.Y = val.Y - 0.75;
                }
                if (velocity.Y > val.Y + 0.75)
                {
                    velocity.Y = val.Y + 0.75;
                }
                if (velocity.X < val.X - 0.75)
                {
                    velocity.X = val.X - 0.75;
                }
                if (velocity.X > val.X + 0.75)
                {
                    velocity.X = val.X + 0.75;
                }
                position += velocity;
                if (Math.Abs(position.X - val2.X) + Math.Abs(position.Y - val2.Y) > (double)num2)
                {
                    flag = false;
                }
            }
            _heartPositions.Add(((int)position.X, (int)position.Y));

        }

        private void ChasmRunner(int i, int j, int steps, bool makeOrb = false)
        {

            bool flag = false;
            bool flag2 = false;
            bool flag3 = false;
            if (!makeOrb)
            {
                flag2 = true;
            }
            double num = steps;
            Vector2D val = new Vector2D
            {
                X = i,
                Y = j
            };
            Vector2D val2 = new Vector2D
            {
                X = (double)_random.Next(-10, 11) * 0.1,
                Y = (double)_random.Next(11) * 0.2 + 0.5
            };
            int num2 = 5;
            double num3 = _random.Next(5) + 7;
            while (num3 > 0.0)
            {
                if (num > 0.0)
                {
                    num3 += (double)_random.Next(3);
                    num3 -= (double)_random.Next(3);
                    if (num3 < 7.0)
                    {
                        num3 = 7.0;
                    }
                    if (num3 > 20.0)
                    {
                        num3 = 20.0;
                    }
                    if (num == 1.0 && num3 < 10.0)
                    {
                        num3 = 10.0;
                    }
                }
                else if (val.Y > _region._worldSurface + 45.0)
                {
                    num3 -= (double)_random.Next(4);
                }
                if (val.Y > _region._rockLayer && num > 0.0)
                {
                    num = 0.0;
                }
                num -= 1.0;
                if (!flag && val.Y > _region._worldSurface + 20.0)
                {
                    flag = true;
                    ChasmRunnerSideways((int)val.X, (int)val.Y, -1, _random.Next(20, 40));
                    ChasmRunnerSideways((int)val.X, (int)val.Y, 1, _random.Next(20, 40));
                }
                int num4;
                int num5;
                int num6;
                int num7;
                if (num > (double)num2)
                {
                    num4 = (int)(val.X - num3 * 0.5);
                    num5 = (int)(val.X + num3 * 0.5);
                    num6 = (int)(val.Y - num3 * 0.5);
                    num7 = (int)(val.Y + num3 * 0.5);
                    if (num4 < 0)
                    {
                        num4 = 0;
                    }
                    if (num5 > _settings.Width - 1)
                    {
                        num5 = _settings.Width - 1;
                    }
                    if (num6 < 0)
                    {
                        num6 = 0;
                    }
                    if (num7 > _settings.Height)
                    {
                        num7 = _settings.Height;
                    }
                    for (int k = num4; k < num5; k++)
                    {
                        for (int l = num6; l < num7; l++)
                        {
                            if (Math.Abs((double)k - val.X) + Math.Abs((double)l - val.Y) < num3 * 0.5 * (1.0 + (double)_random.Next(-10, 11) * 0.015) && Cell(k, l).TileType != 31 && Cell(k, l).TileType != 22)
                            {
                                Cell(k, l, true).HasTile = false;
                            }
                        }
                    }
                }
                if (num <= 2.0 && val.Y < _region._worldSurface + 45.0)
                {
                    num = 2.0;
                }
                if (num <= 0.0)
                {
                    if (!flag2)
                    {
                        flag2 = true;
                        AddShadowOrb((int)val.X, (int)val.Y, !_settings.BothEvils && _settings.Crimson);
                    }
                    else if (!flag3)
                    {
                        flag3 = false;
                        bool flag4 = false;
                        int num8 = 0;
                        while (!flag4)
                        {
                            int num9 = _random.Next((int)val.X - 25, (int)val.X + 25);
                            int num10 = _random.Next((int)val.Y - 50, (int)val.Y);
                            if (num9 < 5)
                            {
                                num9 = 5;
                            }
                            if (num9 > _settings.Width - 5)
                            {
                                num9 = _settings.Width - 5;
                            }
                            if (num10 < 5)
                            {
                                num10 = 5;
                            }
                            if (num10 > _settings.Height - 5)
                            {
                                num10 = _settings.Height - 5;
                            }
                            if ((double)num10 > _region._worldSurface)
                            {
                                if (!IsTileNearby(num9, num10, 26, 3))
                                {
                                    PlaceAltar(num9, num10, 26);
                                }
                                if (Cell(num9, num10).TileType == 26)
                                {
                                    flag4 = true;
                                    continue;
                                }
                                num8++;
                                if (num8 >= 10000)
                                {
                                    flag4 = true;
                                }
                            }
                            else
                            {
                                flag4 = true;
                            }
                        }
                    }
                }
                val += val2;
                val2.X += (double)_random.Next(-10, 11) * 0.01;
                if (val2.X > 0.3)
                {
                    val2.X = 0.3;
                }
                if (val2.X < -0.3)
                {
                    val2.X = -0.3;
                }
                num4 = (int)(val.X - num3 * 1.1);
                num5 = (int)(val.X + num3 * 1.1);
                num6 = (int)(val.Y - num3 * 1.1);
                num7 = (int)(val.Y + num3 * 1.1);
                if (num4 < 1)
                {
                    num4 = 1;
                }
                if (num5 > _settings.Width - 1)
                {
                    num5 = _settings.Width - 1;
                }
                if (num6 < 0)
                {
                    num6 = 0;
                }
                if (num7 > _settings.Height)
                {
                    num7 = _settings.Height;
                }
                for (int m = num4; m < num5; m++)
                {
                    for (int n = num6; n < num7; n++)
                    {
                        if (Math.Abs((double)m - val.X) + Math.Abs((double)n - val.Y) < num3 * 1.1 * (1.0 + (double)_random.Next(-10, 11) * 0.015))
                        {
                            if (Cell(m, n).TileType != 25 && n > j + _random.Next(3, 20))
                            {
                                Cell(m, n, true).HasTile = true;
                            }
                            if (steps <= num2)
                            {
                                Cell(m, n, true).HasTile = true;
                            }
                            if (Cell(m, n).TileType != 31)
                            {
                                Cell(m, n, true).TileType = 25;
                            }
                        }
                    }
                }
                for (int num11 = num4; num11 < num5; num11++)
                {
                    for (int num12 = num6; num12 < num7; num12++)
                    {
                        if (Math.Abs((double)num11 - val.X) + Math.Abs((double)num12 - val.Y) < num3 * 1.1 * (1.0 + (double)_random.Next(-10, 11) * 0.015))
                        {
                            if (Cell(num11, num12).TileType != 31)
                            {
                                Cell(num11, num12, true).TileType = 25;
                            }
                            if (steps <= num2)
                            {
                                Cell(num11, num12, true).HasTile = true;
                            }
                            if (num12 > j + _random.Next(3, 20))
                            {
                                Cell(num11, num12, true).WallType = 3;
                            }
                        }
                    }
                }
            }
        }

        private void AddShadowOrb(int x, int y, bool crimson)
        {
            if (x < 10 || x > _settings.Width - 10 || y < 10 || y > _settings.Height - 10)
            {
                return;
            }
            for (int i = x - 1; i < x + 1; i++)
            {
                for (int j = y - 1; j < y + 1; j++)
                {
                    if (Cell(i, j).HasTile && Cell(i, j).TileType == 31)
                    {
                        return;
                    }
                }
            }
            short num = 0;
            if (crimson)
            {
                num += 36;
            }
            Cell(x - 1, y - 1, true).HasTile = true;
            Cell(x - 1, y - 1, true).TileType = 31;
            Cell(x - 1, y - 1, true).FrameX = num;
            Cell(x - 1, y - 1, true).FrameY = 0;
            Cell(x, y - 1, true).HasTile = true;
            Cell(x, y - 1, true).TileType = 31;
            Cell(x, y - 1, true).FrameX = (short)(18 + num);
            Cell(x, y - 1, true).FrameY = 0;
            Cell(x - 1, y, true).HasTile = true;
            Cell(x - 1, y, true).TileType = 31;
            Cell(x - 1, y, true).FrameX = num;
            Cell(x - 1, y, true).FrameY = 18;
            Cell(x, y, true).HasTile = true;
            Cell(x, y, true).TileType = 31;
            Cell(x, y, true).FrameX = (short)(18 + num);
            Cell(x, y, true).FrameY = 18;
        }


        private readonly List<(int X, int Y)> _heartPositions = new();

        // 表层转换必须立即对下一列、祭坛和下一片邪恶区域可见。
        private readonly Dictionary<ChunkCoord, HashSet<int>> _surfaceWrites = new();

        private void ConvertEvilSurface((int Left, int Right) extent, bool crimson)
        {
            int depth = _region._worldSurface + 40;
            for (int x = extent.Left; x < extent.Right; x++)
            {
                depth = Math.Clamp(depth + _random.Next(-2, 3), _region._worldSurface + 30, _region._worldSurface + 50);
                bool first = true;
                for (int y = _region._surfaceLow; y < depth; y++)
                {
                    ref TileSnapshot tile = ref Cell(x, y);
                    if (!tile.HasTile) continue;
                    ushort original = tile.TileType, wall = tile.WallType;
                    if (original == TileID.Sand && x >= extent.Left + _random.Next(5) && x <= extent.Right - _random.Next(5))
                        tile.TileType = (ushort)(crimson ? 234 : 112);
                    if (first && y < _region._worldSurface - 1 && original is TileID.Dirt or TileID.Mud)
                        SpreadGrass(x, y, original, original == TileID.Mud ? (crimson ? 662 : 661) : (crimson ? 199 : 23));
                    first = false;
                    tile.WallType = wall switch { 216 => (ushort)(crimson ? 218 : 217), 187 => (ushort)(crimson ? 221 : 220), _ => wall };
                    tile.TileType = tile.TileType switch
                    {
                        TileID.Stone when x >= extent.Left + _random.Next(5) && x <= extent.Right - _random.Next(5) => (ushort)(crimson ? 203 : 25),
                        TileID.Grass => (ushort)(crimson ? 199 : 23), TileID.JungleGrass => (ushort)(crimson ? 662 : 661),
                        TileID.IceBlock => (ushort)(crimson ? 200 : 163), TileID.Sandstone => (ushort)(crimson ? 401 : 400),
                        TileID.HardenedSand => (ushort)(crimson ? 399 : 398), _ => tile.TileType
                    };
                    if (original == tile.TileType && wall == tile.WallType) continue;
                    ChunkCoord owner = _geometry.GetChunkCoord(x, y);
                    if (!_surfaceWrites.TryGetValue(owner, out HashSet<int>? indices))
                        _surfaceWrites.Add(owner, indices = new HashSet<int>());
                    indices.Add(_geometry.GetLocalX(x) * _geometry.Height + _geometry.GetLocalY(y));
                }
            }
        }

        private int _grassSpread;

        private void PlaceEvilWall(int x, int y, int type, bool mute)
        {
            if (x > 1 && y > 1 && x < _settings.Width - 2 && y < _settings.Height - 2 && Cell(x, y).WallType == 0)
            {
                Cell(x, y, true).WallType = (ushort)type;
                SquareWallFrame(x, y);
            }
        }

        private bool IsTileNearby(int x, int y, int type, int distance)
        {
            bool found = false;
            for (int col = Math.Max(0,x-distance); !found && col <= Math.Min(_settings.Width-1,x+distance); col++)
                for (int row = Math.Max(0,y-distance); !found && row <= Math.Min(_settings.Height-1,y+distance); row++)
                    found = Cell(col,row).HasTile && Cell(col,row).TileType == type;
            return found;
        }

        private void PlaceAltar(int x, int y, ushort type, int style = 0)
        {
            if (x < 5 || y < 5 || x > _settings.Width - 5 || y > _settings.Height - 5) return;
            for (int col = x - 1; col <= x + 1; col++)
            {
                if (Cell(col,y).HasTile || Cell(col,y-1).HasTile || !SolidCell(col,y+1) || TileID.Sets.Boulders[Cell(col,y+1).TileType]) return;
            }
            for (int col = 0; col < 3; col++)
            {
                for (int row = 0; row < 2; row++)
                {
                    ref TileSnapshot tile = ref Cell(x - 1 + col,y - 1 + row,true);
                    tile.HasTile = true;
                    tile.TileType = type;
                    tile.FrameX = (short)((style * 3 + col) * 18);
                    tile.FrameY = (short)(row * 18);
                }
            }
        }

        private void SpreadGrass(int i, int j, int dirt, int grass, bool repeat = true)
        {
            if (i < 10 || j < 10 || i >= _settings.Width - 10 || j >= _settings.Height - 10) return;
            TileSnapshot seed = Cell(i,j);
            if (!seed.HasTile || seed.TileType != dirt) return;
            if (grass is 199 or 23)
            {
                if ((!_settings.Anniversary && i > _settings.Width * 0.45 && i <= _settings.Width * 0.55) || i < BeachDistance || i >= _settings.Width - BeachDistance) return;
            }
            else if (j >= _region._worldSurface && dirt == 0) return;
            bool sealedIn = true;
            for (int x=i-1; x<=i+1; x++)
            {
                for (int y=j-1; y<=j+1; y++)
                {
                    TileSnapshot neighbor = Cell(x,y);
                    if (!neighbor.HasTile || !SolidGenerationMaterial(neighbor.TileType)) sealedIn = false;
                    if (neighbor.LiquidAmount > 0 && neighbor.LiquidKind == LiquidKind.Lava) { sealedIn = true; break; }
                }
            }
            if (sealedIn || !TileID.Sets.CanBeClearedDuringGeneration[seed.TileType] || grass is (23 or 661 or 199 or 662) && Cell(i,j-1).TileType == 27) return;
            ref TileSnapshot target = ref Cell(i,j,true);
            target.TileType = (ushort)grass;
            if (_mossCandidates != null && (i, j).CompareTo(_mossCursor) > 0) _mossCandidates.Add((i, j));
            target.TileColor = 0;
            target.InvisibleBlock = false;
            target.FullbrightBlock = false;
            if (repeat && _grassSpread < 1000)
            {
                _grassSpread++;
                for (int x=i-1; x<=i+1; x++)
                    for (int y=j-1; y<=j+1; y++)
                        if (Cell(x,y).HasTile && Cell(x,y).TileType == dirt) SpreadGrass(x,y,dirt,grass);
                _grassSpread--;
            }
        }
    }
}
