using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Numerics;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private ulong[][]? _preUnderworldLiquidRows;

    private sealed partial class BatchField
    {
        private const int UnderworldLavaMargin = 10;
        private const int UnderworldAshRoofDepth = 20;
        private const int UnderworldSeamWidth = 32;
        private const int UnderworldSeamPeriod = 128;
        private const int UnderworldFloorSalt = 0x3e79;
        private const int UnderworldFloorDepth = 19;
        private const int UnderworldFloorRelief = 6;
        private const int UnderworldLavaDepth = 88;
        private const int UnderworldLavaRelief = 28;
        private const int UnderworldRoofSalt = 0x7058;
        private const int UnderworldLavaSalt = 0x4c81;
        private ulong[][] _underworldWetRows = [];

        private void GenerateUnderworld()
            {

                int seamWidth = _settings.ColumnMode == TerrainColumnMode.Continuous ? UnderworldSeamWidth : 0;
                Span<int> seamRoofs = stackalloc int[2 * seamWidth];
                IndexUnderworldLiquidSources();
                int num = _settings.Height - _random.Next(150, 190);
                for (int i = 0; i < _settings.Width; i++)
                {
                    num += _random.Next(-3, 4);
                    if (num < _settings.Height - 190)
                    {
                        num = _settings.Height - 190;
                    }
                    if (num > _settings.Height - 160)
                    {
                        num = _settings.Height - 160;
                    }
                    if (i < seamWidth) seamRoofs[i] = num;
                    else if (i >= _settings.Width - seamWidth) seamRoofs[i - _settings.Width + 2 * seamWidth] = num;
                    int roof = num - UnderworldAshRoofDepth - _random.Next(3);
                    for (int j = roof; j < num; j++) Cell(i, j, true).TileType = TileID.Ash;
                    for (int row = num; row < _settings.Height; row++)
                    {
                        ref TileSnapshot tile = ref Cell(i, row, true);
                        tile.HasTile = false;
                        tile.LiquidAmount = 0;
                        if (tile.LiquidType == LiquidID.Lava) tile.LiquidType = (ushort)LiquidID.Water;
                    }
                }
                int num2 = _settings.Height - _random.Next(40, 70);
                for (int k = UnderworldLavaMargin; k < _settings.Width - UnderworldLavaMargin; k++)
                {
                    num2 += _random.Next(-10, 11);
                    if (num2 > _settings.Height - 60)
                    {
                        num2 = _settings.Height - 60;
                    }
                    if (num2 < _settings.Height - 100)
                    {
                        num2 = _settings.Height - 120;
                    }
                    for (int l = num2; l < _settings.Height - 10; l++)
                    {
                        // 本列下方刚刚清空，所有格已记入本层修改集。
                        ref TileSnapshot lava = ref Cell(k, l);
                        lava.LiquidType = (ushort)LiquidID.Lava;
                        lava.LiquidAmount = byte.MaxValue;
                        MarkUnderworldLiquid(k, l);
                    }
                }
                for (int m = 0; m < _settings.Width; m++)
                {
                    if (_random.Next(50) == 0)
                    {
                        int num3 = _settings.Height - 65;
                        while (!Cell(m, num3).HasTile && num3 > _settings.Height - 135)
                        {
                            num3--;
                        }
                        RunUnderworldRunner(_random.Next(0, _settings.Width), num3 + _random.Next(20, 50), _random.Next(15, 20), 1000, 57, addTile: true, 0.0, _random.Next(1, 3), noYChange: true);
                    }
                }
                SettleUnderworldLiquid();
                for (int n = 0; n < _settings.Width; n++)
                {


                    if (_random.Next(13) == 0)
                    {
                        int num5 = _settings.Height - 65;
                        while ((Cell(n, num5).LiquidAmount > 0 || Cell(n, num5).HasTile) && num5 > _settings.Height - 140)
                        {
                            num5--;
                        }
                        if ((!_settings.Drunk && !_settings.Remix) || _random.Next(3) == 0 || !((double)n > (double)_settings.Width * 0.4) || !((double)n < (double)_settings.Width * 0.6))
                        {
                            RunUnderworldRunner(n, num5 - _random.Next(2, 5), _random.Next(5, 30), 1000, 57, addTile: true, 0.0, _random.Next(1, 3), noYChange: true);
                        }
                        double num6 = _random.Next(1, 3);
                        if (_random.Next(3) == 0)
                        {
                            num6 *= 0.5;
                        }
                        if ((!_settings.Drunk && !_settings.Remix) || _random.Next(3) == 0 || !((double)n > (double)_settings.Width * 0.4) || !((double)n < (double)_settings.Width * 0.6))
                        {
                            if (_random.Next(2) == 0)
                            {
                                RunUnderworldRunner(n, num5 - _random.Next(2, 5), (int)((double)_random.Next(5, 15) * num6), (int)((double)_random.Next(10, 15) * num6), 57, addTile: true, 1.0, 0.3);
                            }
                            if (_random.Next(2) == 0)
                            {
                                num6 = _random.Next(1, 3);
                                RunUnderworldRunner(n, num5 - _random.Next(2, 5), (int)((double)_random.Next(5, 15) * num6), (int)((double)_random.Next(10, 15) * num6), 57, addTile: true, -1.0, 0.3);
                            }
                        }
                        RunUnderworldRunner(n + _random.Next(-10, 10), num5 + _random.Next(-10, 10), _random.Next(5, 15), _random.Next(5, 10), -2, addTile: false, _random.Next(-1, 3), _random.Next(-1, 3));
                        if (_random.Next(3) == 0)
                        {
                            RunUnderworldRunner(n + _random.Next(-10, 10), num5 + _random.Next(-10, 10), _random.Next(10, 30), _random.Next(10, 20), -2, addTile: false, _random.Next(-1, 3), _random.Next(-1, 3));
                        }
                        if (_random.Next(5) == 0)
                        {
                            RunUnderworldRunner(n + _random.Next(-15, 15), num5 + _random.Next(-15, 10), _random.Next(15, 30), _random.Next(5, 20), -2, addTile: false, _random.Next(-1, 3), _random.Next(-1, 3));
                        }
                    }
                }
                for (int num7 = 0; num7 < _settings.Width; num7++)
                {
                    RunUnderworldRunner(_random.Next(20, _settings.Width - 20), _random.Next(_settings.Height - 180, _settings.Height - 10), _random.Next(2, 7), _random.Next(2, 7), -2);
                }
                if (_settings.Drunk || _settings.Remix)
                {
                    for (int num8 = 0; num8 < _settings.Width * 2; num8++)
                    {
                        RunUnderworldRunner(_random.Next((int)((double)_settings.Width * 0.35), (int)((double)_settings.Width * 0.65)), _random.Next(_settings.Height - 180, _settings.Height - 10), _random.Next(5, 20), _random.Next(5, 10), -2);
                    }
                }
                for (int num9 = 0; num9 < _settings.Width; num9++)
                {
                    if (!Cell(num9, _settings.Height - 145).HasTile)
                    {
                        Cell(num9, _settings.Height - 145, true).LiquidAmount = byte.MaxValue;
                        SetRegionalLava((num9, _settings.Height - 145), true);
                        MarkUnderworldLiquid(num9, _settings.Height - 145);
                    }
                    if (!Cell(num9, _settings.Height - 144).HasTile)
                    {
                        Cell(num9, _settings.Height - 144, true).LiquidAmount = byte.MaxValue;
                        SetRegionalLava((num9, _settings.Height - 144), true);
                        MarkUnderworldLiquid(num9, _settings.Height - 144);
                    }
                }
                for (int num10 = 0; num10 < (int)((double)(_settings.Width * _settings.Height) * 0.0008); num10++)
                {
                    RunUnderworldRunner(_random.Next(0, _settings.Width), _random.Next(_settings.Height - 140, _settings.Height), _random.Next(2, 7), _random.Next(3, 7), 58);
                }
                if (_settings.Remix)
                {
                    int num11 = (int)((double)_settings.Width * 0.38);
                    int num12 = (int)((double)_settings.Width * 0.62);
                    int num13 = num11;
                    int num14 = _settings.Height - 1;
                    int num15 = _settings.Height - 135;
                    int num16 = _settings.Height - 160;
                    bool flag = false;
                    SettleUnderworldLiquid();
                    for (; num14 < _settings.Height - 1 || num13 < num12; num13++)
                    {
                        if (!flag)
                        {
                            num14 -= _random.Next(1, 4);
                            if (num14 < num15)
                            {
                                flag = true;
                            }
                        }
                        else if (num13 >= num12)
                        {
                            num14 += _random.Next(1, 4);
                            if (num14 > _settings.Height - 1)
                            {
                                num14 = _settings.Height - 1;
                            }
                        }
                        else
                        {
                            if ((num13 <= _settings.Width / 2 - 5 || num13 >= _settings.Width / 2 + 5) && _random.Next(4) == 0)
                            {
                                if (_random.Next(3) == 0)
                                {
                                    num14 += _random.Next(-1, 2);
                                }
                                else if (_random.Next(6) == 0)
                                {
                                    num14 += _random.Next(-2, 3);
                                }
                                else if (_random.Next(8) == 0)
                                {
                                    num14 += _random.Next(-4, 5);
                                }
                            }
                            if (num14 < num16)
                            {
                                num14 = num16;
                            }
                            if (num14 > num15)
                            {
                                num14 = num15;
                            }
                        }
                        for (int num17 = num14; num17 > num14 - 20; num17--)
                        {
                            ref TileSnapshot drained = ref Cell(num13, num17, true);
                            drained.LiquidAmount = 0;
                        }
                        for (int num18 = num14; num18 < _settings.Height; num18++)
                        {
                            ref TileSnapshot fill = ref Cell(num13, num18, true);
                            // Clear(TileDataType.All) 保留帧变体和 skipLiquid 位。
                            fill = new TileSnapshot { HasTile = true, TileType = TileID.Ash,
                                TileFrameNumber = fill.TileFrameNumber, WallFrameBits = (ushort)(fill.WallFrameBits & 3),
                                SkipLiquid = fill.SkipLiquid };
                        }
                    }
                    SettleUnderworldLiquid();
                    for (int num19 = num11; num19 < num12 + 15; num19++)
                    {
                        for (int num20 = _settings.Height - 300; num20 < num15 + 20; num20++)
                        {
                            ref TileSnapshot drained = ref Cell(num19, num20, true);
                            drained.LiquidAmount = 0;
                            if (Cell(num19, num20).TileType == 57 && Cell(num19, num20).HasTile && (!Cell(num19 - 1, num20 - 1).HasTile || !Cell(num19, num20 - 1).HasTile || !Cell(num19 + 1, num20 - 1).HasTile || !Cell(num19 - 1, num20).HasTile || !Cell(num19 + 1, num20).HasTile || !Cell(num19 - 1, num20 + 1).HasTile || !Cell(num19, num20 + 1).HasTile || !Cell(num19 + 1, num20 + 1).HasTile))
                            {
                                Cell(num19, num20, true).TileType = 633;
                            }
                        }
                    }
                    for (int num21 = num11; num21 < num12 + 15; num21++)
                    {
                        for (int num22 = _settings.Height - 200; num22 < num15 + 20; num22++)
                        {
                            if (Cell(num21, num22).TileType == 633 && Cell(num21, num22).HasTile && !Cell(num21, num22 - 1).HasTile && _random.Next(3) == 0)
                            {
                                GrowAshTree(num21, num22);
                            }
                        }
                    }
                }
                else if (!_settings.Drunk)
                {
                    for (int num23 = 25; num23 < _settings.Width - 25; num23++)
                    {
                        if ((double)num23 < (double)_settings.Width * 0.17 || (double)num23 > (double)_settings.Width * 0.83)
                        {
                            for (int num24 = _settings.Height - 300; num24 < _settings.Height - 100 + _random.Next(-1, 2); num24++)
                            {
                                if (Cell(num23, num24).TileType == 57 && Cell(num23, num24).HasTile && (!Cell(num23 - 1, num24 - 1).HasTile || !Cell(num23, num24 - 1).HasTile || !Cell(num23 + 1, num24 - 1).HasTile || !Cell(num23 - 1, num24).HasTile || !Cell(num23 + 1, num24).HasTile || !Cell(num23 - 1, num24 + 1).HasTile || !Cell(num23, num24 + 1).HasTile || !Cell(num23 + 1, num24 + 1).HasTile))
                                {
                                    Cell(num23, num24, true).TileType = 633;
                                }
                            }
                        }
                    }
                    for (int num25 = 25; num25 < _settings.Width - 25; num25++)
                    {
                        if ((double)num25 < (double)_settings.Width * 0.17 || (double)num25 > (double)_settings.Width * 0.83)
                        {
                            for (int num26 = _settings.Height - 200; num26 < _settings.Height - 50; num26++)
                            {
                                if (Cell(num25, num26).TileType == 633 && Cell(num25, num26).HasTile && !Cell(num25, num26 - 1).HasTile && _random.Next(3) == 0)
                                {
                                    GrowAshTree(num25, num26);
                                }
                            }
                        }
                    }
                }
                AddHellHouses();
                if (_settings.Drunk)
                {
                    for (int num27 = 25; num27 < _settings.Width - 25; num27++)
                    {
                        for (int num28 = _settings.Height - 300; num28 < _settings.Height - 100 + _random.Next(-1, 2); num28++)
                        {
                            if (Cell(num27, num28).TileType == 57 && Cell(num27, num28).HasTile && (!Cell(num27 - 1, num28 - 1).HasTile || !Cell(num27, num28 - 1).HasTile || !Cell(num27 + 1, num28 - 1).HasTile || !Cell(num27 - 1, num28).HasTile || !Cell(num27 + 1, num28).HasTile || !Cell(num27 - 1, num28 + 1).HasTile || !Cell(num27, num28 + 1).HasTile || !Cell(num27 + 1, num28 + 1).HasTile))
                            {
                                Cell(num27, num28, true).TileType = 633;
                            }
                        }
                    }
                    for (int num29 = 25; num29 < _settings.Width - 25; num29++)
                    {
                        for (int num30 = _settings.Height - 200; num30 < _settings.Height - 50; num30++)
                        {
                            if (Cell(num29, num30).TileType == 633 && Cell(num29, num30).HasTile && !Cell(num29, num30 - 1).HasTile && _random.Next(3) == 0)
                            {
                                GrowAshTree(num29, num30);
                            }
                        }
                    }
                }
                _underworldWetRows = [];
                if (seamWidth > 0) BlendUnderworldSeams(seamRoofs);
            }

        private void BlendUnderworldSeams(ReadOnlySpan<int> seamRoofs)
        {
            // 液体反应与灰烬树依赖原图格来消耗随机数，接缝只在原始步骤完成后写入。
            CoordinateNoise roofNoise = new(_settings.Seed ^ UnderworldRoofSalt);
            CoordinateNoise floorNoise = new(_settings.Seed ^ UnderworldFloorSalt);
            long start = unchecked(_region.RegionIndex * _settings.Width);
            int height = _settings.Height;
            for (int index = 0; index < seamRoofs.Length; index++)
            {
                bool left = index < UnderworldSeamWidth;
                int distance = index % UnderworldSeamWidth;
                int x = left ? distance : _settings.Width - 1 - distance;
                if (distance == UnderworldSeamWidth - 1) continue;

                double t = distance / (double)(UnderworldSeamWidth - 1);
                double nativeWeight = t * t * (3 - 2 * t);
                double weight = 1 - nativeWeight;
                long globalX = unchecked(start + x);
                int originalRoof = seamRoofs[left ? index : seamRoofs.Length - 1 - distance];
                double sharedRoof = height - 175 + (roofNoise.Sample(globalX, UnderworldSeamPeriod) - 0.5) * 24;
                int roof = (int)Math.Round(originalRoof + (sharedRoof - originalRoof) * weight);
                int ashStart = Math.Min(originalRoof, roof - (int)Math.Round(UnderworldAshRoofDepth * weight));
                for (int y = ashStart; y < Math.Max(roof, originalRoof); y++)
                {
                    TileSnapshot tile = Cell(x, y);
                    if (y < roof && !tile.HasTile)
                    {
                        ref TileSnapshot ash = ref Cell(x, y, true);
                        ash.HasTile = true;
                        ash.TileType = TileID.Ash;
                        ash.HalfBlock = false;
                        ash.Slope = 0;
                        ash.LiquidAmount = 0;
                        SetRegionalLava((x, y), false);
                    }
                    else if (y >= roof && tile.HasTile && tile.TileType is TileID.Ash or TileID.AshGrass)
                    {
                        Cell(x, y, true).HasTile = false;
                    }
                }

                double floor = height - UnderworldFloorDepth + (floorNoise.Sample(globalX, UnderworldSeamPeriod) - 0.5) * UnderworldFloorRelief;
                BlendUnderworldFloor((x, roof), (floor, nativeWeight));
            }

            ApplyUnderworldSeamPools();
        }

        public void ApplyUnderworldSeamPools()
        {
            CoordinateNoise lavaNoise = new(_settings.Seed ^ UnderworldLavaSalt);
            long start = unchecked(_region.RegionIndex * _settings.Width);
            for (int edge = 0; edge < 2; edge++)
            {
                bool left = edge == 0;
                long seamX = left ? start : unchecked(start + _settings.Width);
                double lava = _settings.Height - UnderworldLavaDepth + (lavaNoise.Sample(seamX, UnderworldSeamPeriod) - 0.5) * UnderworldLavaRelief;
                FillUnderworldSeamPool(left, (int)Math.Round(lava));
            }
        }

        private void BlendUnderworldFloor((int X, int Roof) column, (double Floor, double NativeWeight) profile)
        {
            int height = _settings.Height;
            Span<TileSnapshot> input = stackalloc TileSnapshot[height - column.Roof];
            Span<int> depth = stackalloc int[input.Length];
            int run = 0;
            for (int i = 0; i < input.Length; i++)
            {
                input[i] = Cell(column.X, column.Roof + i);
                run = i > 0 && input[i].HasTile == input[i - 1].HasTile ? run + 1 : 1;
                depth[i] = run;
            }

            for (int i = input.Length - 1; i >= 0; i--)
            {
                run = i + 1 < input.Length && input[i].HasTile == input[i + 1].HasTile ? run + 1 : 1;
                depth[i] = Math.Min(depth[i], run);
            }

            // 淡出灰烬轮廓的厚度。沿 Y 压缩整列会把岩台和洞隙叠到接缝床面。
            double floor = profile.Floor + (height - profile.Floor) * profile.NativeWeight;
            for (int i = 0; i < input.Length; i++)
            {
                int y = column.Roof + i;
                TileSnapshot original = input[i];
                if ((original.HasTile && original.TileType is not (TileID.Ash or TileID.Hellstone)) ||
                    original.WallType is WallID.HellstoneBrickUnsafe or WallID.ObsidianBrickUnsafe ||
                    (original.LiquidAmount > 0 && original.LiquidType != LiquidID.Lava)) continue;

                double center = y + 0.5;
                double signedDepth = (depth[i] - 0.5) * (original.HasTile ? 1 : -1);
                bool solid = center >= floor || signedDepth * profile.NativeWeight +
                    (center - profile.Floor) * (1 - profile.NativeWeight) >= 0;
                if (solid == original.HasTile) continue;

                ref TileSnapshot tile = ref Cell(column.X, y, true);
                tile.HasTile = solid;
                if (solid) tile.TileType = TileID.Ash;
                tile.HalfBlock = false;
                tile.Slope = 0;
                tile.LiquidAmount = 0;
                tile.LiquidType = (ushort)LiquidID.Water;
            }
        }

        private void FillUnderworldSeamPool(bool left, int surface)
        {
            bool settling = _version == ChunkGenerator.RegionalSettleLiquidsAgainVersion;
            int width = UnderworldSeamWidth - 1;
            int top = settling ? _settings.Height - UnderworldLavaDepth - 2 * UnderworldLavaRelief : surface;
            int rows = _settings.Height - top;
            Span<uint> visited = stackalloc uint[rows];
            visited.Clear();
            Span<int> pending = stackalloc int[width * rows];
            int count = 1;
            int surfaceRow = surface - top;
            pending[0] = surfaceRow * width;
            visited[surfaceRow] = 1;
            int origin = left ? 0 : _settings.Width - 1;
            int direction = left ? 1 : -1;
            for (int index = 0; index < count; index++)
            {
                int offset = pending[index] % width;
                int row = pending[index] / width;
                int x = origin + direction * offset;
                int y = top + row;
                TileSnapshot current = Cell(x, y);
                if (current.HasTile || current.LiquidAmount > 0 && current.LiquidType != LiquidID.Lava ||
                    current.WallType is WallID.HellstoneBrickUnsafe or WallID.ObsidianBrickUnsafe ||
                    y < surface && current.LiquidAmount == 0) continue;

                // 只移除抬进露空层且仍连到边界池的岩浆。水位以下允许穿过结算留下的空格。
                byte amount = y < surface ? (byte)0 : byte.MaxValue;
                if (current.LiquidAmount != amount)
                {
                    ref TileSnapshot lava = ref Cell(x, y, true);
                    lava.LiquidType = (ushort)LiquidID.Lava;
                    lava.LiquidAmount = amount;
                    if (settling) IndexSettleColumn(x, y);
                }

                foreach ((int dx, int dy) in LiquidNeighbors)
                {
                    int nextOffset = offset + dx;
                    int nextRow = row + dy;
                    if (nextOffset < 0 || nextOffset >= width || nextRow < 0 || nextRow >= rows) continue;
                    uint bit = 1u << nextOffset;
                    if ((visited[nextRow] & bit) != 0) continue;
                    visited[nextRow] |= bit;
                    pending[count++] = nextRow * width + nextOffset;
                }
            }

            if (!settling)
            {
                for (int offset = 0; offset < UnderworldLavaMargin; offset++)
                {
                    int x = origin + direction * offset;
                    for (int y = surface - 1; y >= _settings.Height - UnderworldLavaDepth - UnderworldLavaRelief; y--)
                    {
                        TileSnapshot tile = Cell(x, y);
                        if (tile.HasTile || tile.WallType is WallID.HellstoneBrickUnsafe or WallID.ObsidianBrickUnsafe) break;
                        if (tile.LiquidAmount > 0 && tile.LiquidType == LiquidID.Lava) Cell(x, y, true).LiquidAmount = 0;
                    }
                }
            }
        }

        private void AddHellHouses()
        {
            int num = (int)((double)_settings.Width * 0.25);
            TileSnapshot tile;
            for (int i = 100; i < _settings.Width - 100; i++)
            {
                if (((_settings.Drunk || _settings.Remix) && i > num && i < _settings.Width - num) || (!_settings.Drunk && !_settings.Remix && (i < num || i > _settings.Width - num)))
                {
                    continue;
                }
                int num2 = _settings.Height - 40;
                while (true)
                {
                    tile = Cell(i, num2);
                    if (!tile.HasTile)
                    {
                        tile = Cell(i, num2);
                        if (tile.LiquidAmount <= 0)
                        {
                            break;
                        }
                    }
                    num2--;
                }
                tile = Cell(i, num2 + 1);
                if (tile.HasTile)
                {
                    ushort num3 = (ushort)_random.Next(75, 77);
                    byte wallType = 13;
                    if (_random.Next(5) > 0)
                    {
                        num3 = 75;
                    }
                    if (num3 == 75)
                    {
                        wallType = 14;
                    }
                    if (_settings.Good)
                    {
                        num3 = 76;
                    }
                    HellFort(i, num2, num3, wallType);
                    i += _random.Next(30, 130);
                    if (_random.Next(10) == 0)
                    {
                        i += _random.Next(0, 200);
                    }
                }
            }

            DecorateHellForts();

        }
        private void HellFort(int i, int j, ushort tileType = 75, byte wallType = 14)
        {
            int[] array = new int[5];
            int[] array2 = new int[5];
            int[] array3 = new int[10];
            int[] array4 = new int[10];
            int num = 8;
            int num2 = 20;
            if (_settings.Drunk)
            {
                num /= 2;
                num2 *= 2;
            }
            array[2] = i - _random.Next(num / 2, num2 / 2);
            array2[2] = i + _random.Next(num / 2, num2 / 2);
            array[3] = array2[2];
            array2[3] = array[3] + _random.Next(num, num2);
            array[4] = array2[3];
            array2[4] = array[4] + _random.Next(num, num2);
            array2[1] = array[2];
            array[1] = array2[1] - _random.Next(num, num2);
            array2[0] = array[1];
            array[0] = array2[0] - _random.Next(num, num2);
            num = 6;
            num2 = 12;
            array3[3] = j - _random.Next(num, num2);
            array4[3] = j;
            for (int k = 4; k < 10; k++)
            {
                array3[k] = array4[k - 1];
                array4[k] = array3[k] + _random.Next(num, num2);
            }
            for (int num3 = 2; num3 >= 0; num3--)
            {
                array4[num3] = array3[num3 + 1];
                array3[num3] = array4[num3] - _random.Next(num, num2);
            }
            bool flag = false;
            bool flag2 = false;
            bool[,] array5 = new bool[5, 10];
            int num4 = 3;
            int num5 = 3;
            for (int l = 0; l < 2; l++)
            {
                if (_random.Next(3) == 0 || _settings.Drunk)
                {
                    flag = true;
                    int num6 = _random.Next(10);
                    if (num6 < num4)
                    {
                        num4 = num6;
                    }
                    if (num6 > num5)
                    {
                        num5 = num6;
                    }
                    int num7 = 1;
                    if (_random.Next(2) == 0 || _settings.Drunk)
                    {
                        array5[0, num6] = true;
                        array5[1, num6] = true;
                        num7 = 0;
                    }
                    else
                    {
                        array5[1, num6] = true;
                    }
                    int num8 = _random.Next(2);
                    if (num8 == 0)
                    {
                        num8 = -1;
                    }
                    int num9 = _random.Next(10);
                    while (num9 > 0 && num6 >= 0 && num6 < 10)
                    {
                        array5[num7, num6] = true;
                        num6 += num8;
                    }
                }
                if (_random.Next(3) == 0 || _settings.Drunk)
                {
                    flag2 = true;
                    int num10 = _random.Next(10);
                    if (num10 < num4)
                    {
                        num4 = num10;
                    }
                    if (num10 > num5)
                    {
                        num5 = num10;
                    }
                    int num11 = 3;
                    if (_random.Next(2) == 0 || _settings.Drunk)
                    {
                        array5[3, num10] = true;
                        array5[4, num10] = true;
                        num11 = 4;
                    }
                    else
                    {
                        array5[3, num10] = true;
                    }
                    int num12 = _random.Next(2);
                    if (num12 == 0)
                    {
                        num12 = -1;
                    }
                    int num13 = _random.Next(10);
                    while (num13 > 0 && num10 >= 0 && num10 < 10)
                    {
                        array5[num11, num10] = true;
                        num10 += num12;
                    }
                }
            }
            for (int m = 0; m < 5; m++)
            {
                int num14 = array[m];
                bool flag3 = false;
                if (num14 < 10 || num14 > _settings.Width - 10)
                {
                    flag3 = true;
                }
                else
                {
                    for (int n = (_settings.Height - 200); n < _settings.Height; n++)
                    {
                        if (Cell(num14, n).WallType > 0)
                        {
                            flag3 = true;
                        }
                    }
                }
                if (flag3)
                {
                    for (int num15 = 0; num15 < 10; num15++)
                    {
                        array5[m, num15] = false;
                    }
                }
            }
            int num16 = _random.Next(10);
            if (num16 < num4)
            {
                num4 = num16;
            }
            num16 = _random.Next(10);
            if (num16 > num5)
            {
                num5 = num16;
            }
            if (!flag && !flag2)
            {
                while (num5 - num4 < 5)
                {
                    num16 = _random.Next(10);
                    if (num16 < num4)
                    {
                        num4 = num16;
                    }
                    num16 = _random.Next(10);
                    if (num16 > num5)
                    {
                        num5 = num16;
                    }
                }
            }
            for (int num17 = num4; num17 <= num5; num17++)
            {
                array5[2, num17] = true;
            }
            for (int num18 = 0; num18 < 5; num18++)
            {
                for (int num19 = 0; num19 < 10; num19++)
                {
                    if (array5[num18, num19] && (array3[num19] < (_settings.Height - 200) || array4[num19] > _settings.Height - 20))
                    {
                        array5[num18, num19] = false;
                    }
                }
            }
            for (int num20 = 0; num20 < 5; num20++)
            {
                for (int num21 = 0; num21 < 10; num21++)
                {
                    if (!array5[num20, num21])
                    {
                        continue;
                    }
                    RegisterHellFortRoom(Rectangle.FromLTRB(array[num20], array3[num21], array2[num20] + 1, array4[num21] + 1));
                    for (int num22 = array[num20]; num22 <= array2[num20]; num22++)
                    {
                        for (int num23 = array3[num21]; num23 <= array4[num21]; num23++)
                        {
                            if (num22 < 10)
                            {
                                break;
                            }
                            if (num22 > _settings.Width - 10)
                            {
                                break;
                            }
                            ref TileSnapshot drained = ref Cell(num22, num23, true);
                            drained.LiquidAmount = 0;
                            if (num22 == array[num20] || num22 == array2[num20] || num23 == array3[num21] || num23 == array4[num21])
                            {
                                Cell(num22, num23, true).HasTile = true;
                                Cell(num22, num23, true).TileType = tileType;
                                Cell(num22, num23, true).HalfBlock = false;
                                Cell(num22, num23, true).Slope = 0;
                            }
                            else
                            {
                                Cell(num22, num23, true).WallType = wallType;
                                Cell(num22, num23, true).HasTile = false;
                            }
                        }
                    }
                }
            }
            int style = 19;
            int style2 = 13;
            for (int num24 = 0; num24 < 4; num24++)
            {
                bool[] array6 = new bool[10];
                bool flag4 = false;
                for (int num25 = 0; num25 < 10; num25++)
                {
                    if (array5[num24, num25] && array5[num24 + 1, num25])
                    {
                        array6[num25] = true;
                        flag4 = true;
                    }
                }
                while (flag4)
                {
                    int num26 = _random.Next(10);
                    if (array6[num26])
                    {
                        flag4 = false;
                        Cell(array2[num24], array4[num26] - 1, true).HasTile = false;
                        Cell(array2[num24], array4[num26] - 2, true).HasTile = false;
                        Cell(array2[num24], array4[num26] - 3, true).HasTile = false;
                        Cell(array2[num24], array4[num26] - 1, true).WallType = wallType;
                        Cell(array2[num24], array4[num26] - 2, true).WallType = wallType;
                        Cell(array2[num24], array4[num26] - 3, true).WallType = wallType;
                        PlaceFortObject(array2[num24], array4[num26] - 1, 10, style);
                    }
                }
            }
            for (int num27 = 0; num27 < 5; num27++)
            {
                for (int num28 = 0; num28 < 10; num28++)
                {
                    if (!array5[num27, num28])
                    {
                        continue;
                    }
                    if (num28 > 0 && array5[num27, num28 - 1])
                    {
                        int num29 = _random.Next(array[num27] + 2, array2[num27] - 1);
                        int num30 = _random.Next(array[num27] + 2, array2[num27] - 1);
                        int num31 = 0;
                        while (num30 - num29 < 2 || num30 - num29 > 5)
                        {
                            num29 = _random.Next(array[num27] + 2, array2[num27] - 1);
                            num30 = _random.Next(array[num27] + 2, array2[num27] - 1);
                            num31++;
                            if (num31 > 10000)
                            {
                                break;
                            }
                        }
                        if (num31 > 10000)
                        {
                            break;
                        }
                        for (int num32 = num29; num32 <= num30 && num32 >= 20 && num32 <= _settings.Width - 20; num32++)
                        {
                            Cell(num32, array3[num28], true).HasTile = false;
                            PlaceFortObject(num32, array3[num28], 19, style2);
                            Cell(num32, array3[num28], true).WallType = wallType;
                        }
                    }
                    if (num27 < 4 && array5[num27 + 1, num28] && _random.Next(3) == 0)
                    {
                        Cell(array2[num27], array4[num28] - 1, true).HasTile = false;
                        Cell(array2[num27], array4[num28] - 2, true).HasTile = false;
                        Cell(array2[num27], array4[num28] - 3, true).HasTile = false;
                        Cell(array2[num27], array4[num28] - 1, true).WallType = wallType;
                        Cell(array2[num27], array4[num28] - 2, true).WallType = wallType;
                        Cell(array2[num27], array4[num28] - 3, true).WallType = wallType;
                        PlaceFortObject(array2[num27], array4[num28] - 1, 10, style);
                    }
                }
            }
            bool flag5 = false;
            for (int num33 = 0; num33 < 5; num33++)
            {
                bool[] array7 = new bool[10];
                for (int num34 = 0; num34 < 10; num34++)
                {
                    if (array5[num33, num34])
                    {
                        flag5 = true;
                        array7[num34] = true;
                    }
                }
                if (!flag5)
                {
                    continue;
                }
                bool flag6 = false;
                for (int num35 = 0; num35 < 10; num35++)
                {
                    if (array7[num35])
                    {
                        if (!Cell(array[num33] - 1, array4[num35] - 1).HasTile && !Cell(array[num33] - 1, array4[num35] - 2).HasTile && !Cell(array[num33] - 1, array4[num35] - 3).HasTile && Cell(array[num33] - 1, array4[num35] - 1).LiquidAmount == 0 && Cell(array[num33] - 1, array4[num35] - 2).LiquidAmount == 0 && Cell(array[num33] - 1, array4[num35] - 3).LiquidAmount == 0)
                        {
                            flag6 = true;
                        }
                        else
                        {
                            array7[num35] = false;
                        }
                    }
                }
                while (flag6)
                {
                    int num36 = _random.Next(10);
                    if (array7[num36])
                    {
                        flag6 = false;
                        Cell(array[num33], array4[num36] - 1, true).HasTile = false;
                        Cell(array[num33], array4[num36] - 2, true).HasTile = false;
                        Cell(array[num33], array4[num36] - 3, true).HasTile = false;
                        PlaceFortObject(array[num33], array4[num36] - 1, 10, style);
                    }
                }
                break;
            }
            bool flag7 = false;
            for (int num37 = 4; num37 >= 0; num37--)
            {
                bool[] array8 = new bool[10];
                for (int num38 = 0; num38 < 10; num38++)
                {
                    if (array5[num37, num38])
                    {
                        flag7 = true;
                        array8[num38] = true;
                    }
                }
                if (flag7)
                {
                    bool flag8 = false;
                    for (int num39 = 0; num39 < 10; num39++)
                    {
                        if (array8[num39])
                        {
                            if (num37 < 20 || num37 > _settings.Width - 20)
                            {
                                break;
                            }
                            if (!Cell(array2[num37] + 1, array4[num39] - 1).HasTile && !Cell(array2[num37] + 1, array4[num39] - 2).HasTile && !Cell(array2[num37] + 1, array4[num39] - 3).HasTile && Cell(array2[num37] + 1, array4[num39] - 1).LiquidAmount == 0 && Cell(array2[num37] + 1, array4[num39] - 2).LiquidAmount == 0 && Cell(array2[num37] + 1, array4[num39] - 3).LiquidAmount == 0)
                            {
                                flag8 = true;
                            }
                            else
                            {
                                array8[num39] = false;
                            }
                        }
                    }
                    while (flag8)
                    {
                        int num40 = _random.Next(10);
                        if (array8[num40])
                        {
                            flag8 = false;
                            Cell(array2[num37], array4[num40] - 1, true).HasTile = false;
                            Cell(array2[num37], array4[num40] - 2, true).HasTile = false;
                            Cell(array2[num37], array4[num40] - 3, true).HasTile = false;
                            PlaceFortObject(array2[num37], array4[num40] - 1, 10, style);
                        }
                    }
                    break;
                }
            }
            bool flag9 = false;
            for (int num41 = 0; num41 < 10; num41++)
            {
                bool[] array9 = new bool[10];
                for (int num42 = 0; num42 < 5; num42++)
                {
                    if (array5[num42, num41])
                    {
                        flag9 = true;
                        array9[num42] = true;
                    }
                }
                if (!flag9)
                {
                    continue;
                }
                bool flag10 = true;
                while (flag10)
                {
                    int num43 = _random.Next(5);
                    if (!array9[num43])
                    {
                        continue;
                    }
                    int num44 = _random.Next(array[num43] + 2, array2[num43] - 1);
                    int num45 = _random.Next(array[num43] + 2, array2[num43] - 1);
                    int num46 = 0;
                    while (num45 - num44 < 2 || num45 - num44 > 5)
                    {
                        num44 = _random.Next(array[num43] + 2, array2[num43] - 1);
                        num45 = _random.Next(array[num43] + 2, array2[num43] - 1);
                        num46++;
                        if (num46 > 10000)
                        {
                            break;
                        }
                    }
                    if (num46 > 10000)
                    {
                        break;
                    }
                    for (int num47 = num44; num47 <= num45 && num47 >= 10 && num47 <= _settings.Width - 10; num47++)
                    {
                        if (Cell(num47, array3[num41] - 1).HasTile || Cell(num47, array3[num41] - 1).LiquidAmount > 0)
                        {
                            flag10 = false;
                        }
                    }
                    if (flag10)
                    {
                        for (int num48 = num44; num48 <= num45 && num48 >= 10 && num48 <= _settings.Width - 10; num48++)
                        {
                            Cell(num48, array3[num41], true).HasTile = false;
                            PlaceFortObject(num48, array3[num41], 19, style2);
                        }
                    }
                    flag10 = false;
                }
                break;
            }
        }



        private void SetRegionalLava((int X, int Y) position, bool lava)
        {
            ref TileSnapshot tile = ref Cell(position.X, position.Y, true);
            if (lava) tile.LiquidType = (ushort)LiquidID.Lava;
            else if (tile.LiquidType == LiquidID.Lava)
                tile.LiquidType = (ushort)LiquidID.Water;
        }

        private void RunUnderworldRunner(int x, int y, double strength, int steps, int type, bool addTile = false,
            double speedX = 0, double speedY = 0, bool noYChange = false)
        {
            RegionalTileRunner runner = new(_settings, _random, (col, row, lava) =>
            {
                ref TileSnapshot tile = ref Cell(col, row);
                if (type < 0 && tile.TileType != TileID.Sand && tile.HasTile)
                {
                    ref TileSnapshot carved = ref Cell(col, row, true);
                    if (type == -2 && (row < _region._holeWaterLine || row > _region._holeLavaLine))
                    {
                        bool hot = row > _region._holeLavaLine && (!_settings.Remix ||
                            ((row < _region._rockLayer - 80 || row > _settings.Height - 350) && !OceanDepths(col, row)));
                        carved.LiquidAmount = byte.MaxValue;
                        if (lava || hot) carved.LiquidType = (ushort)LiquidID.Lava;
                        else if (carved.LiquidType == LiquidID.Lava) carved.LiquidType = (ushort)LiquidID.Water;
                        MarkUnderworldLiquid(col, row);
                    }
                    carved.HasTile = false;
                }
                else if (type >= 0 && (!_settings.Drunk || type != 57 || row >= _settings.Height - 300))
                {
                    bool surface = row < _region._worldSurface;
                    bool replace = ShiniesPass.CanReplace(tile.TileType, ((ushort)type, surface));
                    if (replace || addTile || noYChange && surface)
                    {
                        ref TileSnapshot placed = ref Cell(col, row, true);
                        if (replace) placed.TileType = (ushort)type;
                        if (addTile)
                        {
                            placed.HasTile = true;
                            placed.LiquidAmount = 0;
                            if (placed.LiquidType == LiquidID.Lava) placed.LiquidType = (ushort)LiquidID.Water;
                        }
                        if (noYChange && surface) placed.WallType = 2;
                    }
                }
            });
            runner.Run((x, y), (strength, steps, speedX, speedY), noYChange, ash: type == TileID.Ash);
        }

        private bool OceanDepths(int x, int y) => y <= (_region._worldSurface + _region._rockLayer) / 2.0 + 40.0 &&
            (x < BeachDistance || x > _settings.Width - BeachDistance);

        private void PlaceFortObject(int x, int y, int type, int style)
        {
            if (type == 19)
            {
                ref TileSnapshot platform = ref Cell(x, y, true);
                // 两处 HellFort 调用在 forced PlaceTile 前都已清空该格。
                if (TileID.Sets.ResetsHalfBrickPlacementAttempt[TileID.Platforms])
                {
                    platform.HalfBlock = false;
                    platform.FrameX = 0;
                }
                platform.FrameY = (short)(18 * style);
                platform.HasTile = true;
                platform.TileType = TileID.Platforms;
                if (_settings.StructureRules.BlocksWaterDrawing(platform.TileType)) SquareWallFrame(x, y);
                FrameHellSquare(x, y);
            }
            else PlaceHellFortDoor((x, y), style);
        }

        // 同一轮按行从左向右推进。只复用连续、下方已满且右端封闭的液带。
        private (int NextX, int Y, int EndX) _supportedLiquidRun;

        private void SettleWaterAt(int originX, int originY)
        {
            (int originSlot, int originCell) = _columnIndex[originX];
            (int originRowSlot, int originRowCell) = _rowIndex[originY];
            TileSnapshot tile = _blocks[originSlot + originRowSlot] is JungleBlock source
                ? source.Tiles[originCell + originRowCell] : Cell(originX, originY);

            if (tile.LiquidAmount == 0)
            {
                return;
            }
            int num = originX;
            int num2 = originY;

            bool flag = tile.LiquidType == LiquidID.Honey;
            bool flag2 = tile.LiquidType == LiquidID.Shimmer;
            int num3 = tile.LiquidAmount;
            ushort b = tile.LiquidType;
            // 原版水的类型位为零。快照用 None 表示无水，非水类型位即使清空液量也要保留。
            ref TileSnapshot origin = ref Cell(originX, originY, true);
            if (_supportedLiquidRun.NextX == originX && _supportedLiquidRun.Y == originY && originX <= _supportedLiquidRun.EndX)
            {
                _supportedLiquidRun.NextX++;
                MarkUnderworldLiquid(originX, originY);
                MergeUnderworldLiquids(originX, originY, tile.LiquidType);
                return;
            }
            _supportedLiquidRun = default;
            origin.LiquidAmount = 0;
            bool flag3 = true;
            while (true)
            {
                int belowX = num, belowY = num2 + 1;
                (int fallColumnSlot, int fallColumnCell) = _columnIndex[num];
                (int Slot, int Cell) belowRow = _rowIndex[belowY];
                TileSnapshot tile2 = _blocks[fallColumnSlot + belowRow.Slot] is JungleBlock below
                    ? below.Tiles[fallColumnCell + belowRow.Cell] : Cell(belowX, belowY);
                bool flag4 = false;
                while (num2 < _settings.Height - 5 && tile2.LiquidAmount == 0 && !BlocksMovingLiquid(tile2))
                {
                    num2++;
                    flag4 = true;
                    flag3 = false;
                    belowX = num; belowY = num2 + 1;
                    belowRow = _rowIndex[belowY];
                    tile2 = _blocks[fallColumnSlot + belowRow.Slot] is JungleBlock falling
                        ? falling.Tiles[fallColumnCell + belowRow.Cell] : Cell(belowX, belowY);
                }
                if (flag4 && !flag && !flag2)
                {
                    if (_settings.Remix)
                    {
                        b = (ushort)((num2 > _region._holeLavaLine && ((double)num2 < _region._rockLayer - 80.0 || num2 > _settings.Height - 350) && !OceanDepths(num, num2)) ? LiquidID.Lava : LiquidID.Water);
                    }
                    else if (num2 > _region._holeWaterLine)
                    {
                        b = (ushort)LiquidID.Lava;
                    }
                }
                int num4 = -1;
                int num5 = 0;
                int num6 = -1;
                int num7 = 0;
                bool flag5 = false;
                bool flag6 = false;
                bool flag7 = false;
                bool supportedRun = flag3 && num2 == originY;
                (int Slot, int Cell) scanRow = _rowIndex[num2], supportRow = _rowIndex[num2 + 1];
                while (true)
                {
                    // 本轮只沿这两行探查。已加载 owner 直接读列主序数组，首次读取仍走 Cell。
                    int probeX = num + num5 * num4;
                    (int columnSlot, int columnCell) = _columnIndex[probeX];
                    byte amount = _blocks[columnSlot + scanRow.Slot] is JungleBlock current
                        ? current.Tiles[columnCell + scanRow.Cell].LiquidAmount : Cell(probeX, num2).LiquidAmount;
                    if (amount == 0)
                    {
                        num6 = num4;
                        num7 = num5;
                    }
                    if (num4 == -1 && probeX < 5)
                    {
                        flag6 = true;
                    }
                    else if (num4 == 1 && probeX > _settings.Width - 5)
                    {
                        flag5 = true;
                    }
                    belowX = probeX; belowY = num2 + 1;
                    tile2 = _blocks[columnSlot + supportRow.Slot] is JungleBlock support
                        ? support.Tiles[columnCell + supportRow.Cell] : Cell(belowX, belowY);
                    if (tile2.LiquidAmount != byte.MaxValue || probeX < originX || (probeX > originX && amount == 0))
                        supportedRun = false;
                    if (tile2.LiquidAmount != 0 && tile2.LiquidAmount != byte.MaxValue && tile2.LiquidType == b)
                    {
                        int num8 = 255 - tile2.LiquidAmount;
                        if (num8 > num3)
                        {
                            num8 = num3;
                        }
                        Cell(belowX, belowY, true).LiquidAmount += (byte)num8;
                        num3 -= num8;
                        if (num3 == 0)
                        {
                            break;
                        }
                    }
                    if (num2 < _settings.Height - 5 && tile2.LiquidAmount == 0 && !BlocksMovingLiquid(tile2))
                    {
                        flag7 = true;
                        break;
                    }
                    int nextX = probeX + num4;
                    (int nextSlot, int nextCell) = _columnIndex[nextX];
                    ref readonly TileSnapshot tile3 = ref (_blocks[nextSlot + scanRow.Slot] is JungleBlock next
                        ? ref next.Tiles[nextCell + scanRow.Cell] : ref Cell(nextX, num2));
                    if ((tile3.LiquidAmount != 0 && (!flag3 || num4 != 1)) || BlocksMovingLiquid(tile3))
                    {
                        if (num4 == 1)
                        {
                            flag5 = true;
                        }
                        else
                        {
                            flag6 = true;
                        }
                    }
                    if (flag6 && flag5)
                    {
                        // 起点暂时清空，其余格均非空。下一格左侧会被恢复的起点挡住。
                        if (supportedRun && probeX > originX)
                            _supportedLiquidRun = (originX + 1, originY, probeX);
                        break;
                    }
                    if (flag5)
                    {
                        num4 = -1;
                        num5++;
                    }
                    else if (flag6)
                    {
                        if (num4 == 1)
                        {
                            num5++;
                        }
                        num4 = 1;
                    }
                    else
                    {
                        if (num4 == 1)
                        {
                            num5++;
                        }
                        num4 = -num4;
                    }
                }
                num += num7 * num6;
                if (num3 == 0 || !flag7)
                {
                    break;
                }
                num2++;
            }
            ref TileSnapshot settled = ref Cell(num, num2, true);
            settled.LiquidAmount = (byte)num3;
            settled.LiquidType = b;
            if (settled.LiquidAmount > 0)
            {
                MarkUnderworldLiquid(num, num2);
                MergeUnderworldLiquids(num, num2, tile.LiquidType);
            }

        }

        internal static bool BlocksQuickWater(in TileSnapshot tile) => tile.HasTile && !tile.Inactive &&
            tile.TileType is not (138 or 484 or 546) && SolidGenerationMaterial(tile.TileType);

        private void MarkUnderworldLiquid(int x, int y)
        {
            ulong[] row = _underworldWetRows[y] ??= new ulong[(_settings.Width + 63) / 64];
            row[x / 64] |= 1UL << (x & 63);
        }

        private void IndexUnderworldLiquidSources()
        {
            int firstVersion = ChunkGenerator.RegionalMarbleVersion;
            if (_version == ChunkGenerator.RegionalSettleLiquidsVersion && _region._preUnderworldLiquidRows is { } prefix)
            {
                _underworldWetRows = prefix;
                _region._preUnderworldLiquidRows = null;
                firstVersion = ChunkGenerator.RegionalUnderworldVersion;
            }
            else
            {
                _underworldWetRows = new ulong[_settings.Height][];
                // 洞穴的两位命中记录中，只有高位为一的 Water/Lava 会注入液体。
                foreach (byte[][] mask in new[] { _region._smallHoles.Value, _region._dirtLayerCaves.Value, _region._rockLayerCaves.Value })
                {
                    for (int x = 0; x < mask.Length; x++)
                    {
                        if (mask[x] is not byte[] column) continue;
                        for (int i = 0; i < column.Length; i++)
                        {
                            for (uint wet = (uint)(column[i] & 0xaa); wet != 0; wet &= wet - 1)
                                MarkUnderworldLiquid(x, i * 4 + BitOperations.TrailingZeroCount(wet) / 2);
                        }
                    }
                }
                foreach (IGrouping<ChunkCoord, KeyValuePair<(int X, int Y), SurfaceCut>> owner in _region._surfaceCaves.Value)
                    foreach (((int x, int y), SurfaceCut cut) in owner)
                        if (cut == SurfaceCut.WetTunnel) MarkUnderworldLiquid(x, y);

                foreach ((ChunkCoord key, JungleBlock block) in _region._jungle.Value.Edits)
                    foreach (int index in block.Modified)
                        if (block.Tiles[index].LiquidAmount != 0) MarkInput(key, index);
                foreach (RegionalTileField field in new RegionalTileField[] { _region._desert!, _region._islands!, _region._mushrooms! })
                    foreach ((ChunkCoord key, (int Index, TileSnapshot Tile)[] edits) in field.Changes)
                        foreach ((int index, TileSnapshot tile) in edits)
                            if (tile.LiquidAmount != 0) MarkInput(key, index);
            }
            foreach (PassLayer? prior in _region._batch)
            {
                if (prior == null || prior._version >= _version) break;
                // Shinies 只改矿石类型，保留的液体坐标已由更早的输入标记。
                // 此处无需物化矿石 owner；真实读块仍由历史前态入口重放矿石。
                if (prior._version < firstVersion || prior._version == ChunkGenerator.RegionalShiniesVersion) continue;
                foreach ((ChunkCoord key, (int Index, TileSnapshot Tile)[] layer) in prior.Changes)
                    foreach ((int index, TileSnapshot tile) in layer)
                        if (tile.LiquidAmount != 0) MarkInput(key, index);
            }
            // QuickWater 会在原位追加临时流经的格子。给第一次结算保留入口快照，只重放地狱及后续层的最终液体。
            if (_version == ChunkGenerator.RegionalUnderworldVersion && !_isFinalLayer)
            {
                ulong[][] snapshot = new ulong[_underworldWetRows.Length][];
                for (int y = 0; y < snapshot.Length; y++)
                    if (_underworldWetRows[y] is { } row) snapshot[y] = (ulong[])row.Clone();
                _region._preUnderworldLiquidRows = snapshot;
            }

            void MarkInput(ChunkCoord key, int index) => MarkUnderworldLiquid(
                checked((int)_geometry.GetChunkStartX(key)) + index / _geometry.Height,
                _geometry.GetChunkStartY(key) + index % _geometry.Height);
        }

        private void SettleUnderworldLiquid()
        {
            _supportedLiquidRun = default;
            // 初始前缀执行 Underworld 时 gen 为真、generatingWorld 为假；只执行 QuickWater 的沉降与接触反应。
            for (int y = _settings.Height - 3; y >= 3; y--)
            {
                if (_underworldWetRows[y] is not ulong[] row) continue;
                for (int word = 0; word < row.Length; word++)
                {
                    ulong remaining = ulong.MaxValue;
                    ulong pending = row[word];
                    while (pending != 0)
                    {
                        int bit = BitOperations.TrailingZeroCount(pending);
                        int x = word * 64 + bit;
                        remaining = (ulong.MaxValue - 1) << bit;
                        if (x >= 4 && x < _settings.Width - 4) SettleWaterAt(x, y);
                        // 沉降可在本字右侧新增液格，下一轮必须重读。
                        pending = row[word] & remaining;
                    }
                }
            }
        }

        private static readonly (int X, int Y)[] LiquidNeighbors = [(-1,0),(1,0),(0,-1),(0,1)];
        private static readonly ushort[] ReactiveLiquids = [(ushort)LiquidID.Lava,(ushort)LiquidID.Honey,(ushort)LiquidID.Shimmer];

        private void MergeUnderworldLiquids(int x, int y, ushort original)
        {
            // 单一液体只需读取四邻一次。发生反应后，后续种类必须重新读取已变化的邻格。
            bool mixed = false;
            foreach ((int dx, int dy) in LiquidNeighbors)
            {
                ref readonly TileSnapshot neighbor = ref Cell(x + dx, y + dy);
                if (neighbor.LiquidAmount == 0 || neighbor.LiquidType == original) continue;
                mixed = true;
                break;
            }
            if (mixed)
            {
                _supportedLiquidRun = default;
                foreach (ushort kind in ReactiveLiquids)
                {
                    foreach ((int dx, int dy) in LiquidNeighbors)
                    {
                        ref readonly TileSnapshot neighbor = ref Cell(x + dx, y + dy);
                        if (neighbor.LiquidAmount == 0 || (neighbor.LiquidType == kind) == (original == kind)) continue;
                        MergeUnderworldAt(original == kind ? (x, y) : (x + dx, y + dy), kind);
                        break;
                    }
                }
            }
        }

        private void MergeUnderworldAt((int X, int Y) center, ushort kind)
        {
            (int x, int y) = center;
            if (_settleCapacity != 0 && kind == LiquidID.Lava && _settings.GeneratingWorld && !_settings.Remix)
                ApplySettleDesertLava(x, y);
            TileSnapshot source = Cell(x, y);
            if (!source.HalfBlock && source.Slope == 0 && (_version is ChunkGenerator.RegionalSpreadingGrassVersion or ChunkGenerator.RegionalSettleLiquidsAgainVersion ? BlocksMovingLiquid(source) : BlocksQuickWater(source))) return;
            int volume = 0;
            ushort other = (ushort)LiquidID.Water;
            for (int i = 0; i < 3; i++)
            {
                (int dx, int dy) = LiquidNeighbors[i];
                TileSnapshot next = Cell(x + dx, y + dy);
                if (next.LiquidType == kind) continue;
                if ((int)next.LiquidType > (int)other) other = next.LiquidType;
                volume += next.LiquidAmount;
                if (next.LiquidAmount > 0)
                {
                    ref TileSnapshot drained = ref Cell(x + dx, y + dy, true);
                    drained.LiquidAmount = 0;
                }
            }
            bool below = volume == 0;
            if (below)
            {
                TileSnapshot lower = Cell(x, y + 1);
                if (lower.LiquidAmount == 0 || lower.LiquidType == kind) return;
                bool underContainer = source.HasTile && TileID.Sets.IsAContainer[source.TileType] && !TileID.Sets.IsAContainer[lower.TileType];
                // LiquidCheck 只在向下反应且上格不是水时额外切除可割图格。
                if (lower.HasTile && (kind != LiquidID.Water && _settings.DecorationRules.CuttableTiles[lower.TileType] ||
                    _settings.DecorationRules.ObsidianKill[lower.TileType])) BreakLiquidContactTile(x, y + 1);
                if (Cell(x, y + 1).HasTile && !underContainer) return;
                other = lower.LiquidType;
                volume = source.LiquidAmount;
                ref TileSnapshot upper = ref Cell(x, y, true);
                upper.LiquidAmount = 0;
                if (volume < 24 || upper.LiquidType == kind) upper.LiquidType = (ushort)LiquidID.Water;
                y++;
            }
            if (volume < 24) return;
            if (!below && source.HasTile && _settings.DecorationRules.ObsidianKill[source.TileType]) BreakLiquidContactTile(x, y);
            ref TileSnapshot tile = ref Cell(x, y);
            if (!below && tile.HasTile) return;
            Cell(x, y, true);
            tile.LiquidAmount = 0;
            if (!below && tile.LiquidType == kind) tile.LiquidType = (ushort)LiquidID.Water;
            // 下方反应只清量，PlaceTile 保留下格液体类型，包括零容量的熔岩位。
            if (tile.HasTile && tile.TileType == 488)
            {
                FrameUnderworldReaction(x, y);
                return;
            }
            if (!tile.HasTile || !_settings.StructureRules.IsFrameImportant(tile.TileType))
            {
                tile.HalfBlock = false;
                tile.FrameX = tile.FrameY = 0;
            }
            tile.HasTile = true;
            tile.TileType = (ushort)(kind == LiquidID.Shimmer || other == LiquidID.Shimmer ? 659 :
                kind == LiquidID.Honey || other == LiquidID.Honey ? (kind == LiquidID.Lava || other == LiquidID.Lava ? 230 : 229) : 56);
            // PlaceTile 成功时先 SquareTileFrame，LiquidCheck 随后独立再调用一次。
            FrameUnderworldReaction(x, y);
            FrameUnderworldReaction(x, y);
        }

        private void FrameUnderworldReaction(int x, int y)
        {
            if (_version == ChunkGenerator.RegionalSmoothWorldVersion)
            {
                for (int col = x - 1; col <= x + 1; col++)
                    for (int row = y - 1; row <= y + 1; row++) SmoothFrame(col, row, col == x && row == y);
                return;
            }
            if (_version == ChunkGenerator.RegionalSettleLiquidsAgainVersion)
            {
                FrameDecorationSquare(x, y);
                return;
            }
            for (int col = x - 1; col <= x + 1; col++)
                for (int row = y - 1; row <= y + 1; row++)
                {
                    if (col <= 5 || col >= _settings.Width - 5 || row <= 5 || row >= _settings.Height - 5) continue;
                    TileSnapshot tile = Cell(col, row);
                    if (tile.HasTile && col == x && row == y && !_settings.StructureRules.IsFrameImportant(tile.TileType))
                        Cell(col, row, true).TileFrameNumber = (byte)_random.Next(0, 3);
                    FrameLiquidNeighbor(col, row);
                }
        }

        private void FrameLiquidNeighbor(int x, int y)
        {
            TileSnapshot tile = Cell(x, y);
            ushort type = tile.TileType;
            if (!tile.HasTile || !_settings.StructureRules.IsFrameImportant(type) ||
                type is TileID.Stalactite or TileID.LargePiles2 or TileID.RollingCactus or TileID.AntlionLarva)
            {
                Frame(x, y, frameLiquidReaction: true);
            }
            else
            {
                // TileFrame 先唤醒液体，再按物件类型校验支撑。物件的图集帧不能按地形连接重算。
                if (tile.LiquidAmount != 0 && !tile.CheckingLiquid && !BlocksMovingLiquid(tile) && LiquidCount < ActiveLiquidLimit + BufferedLiquidLimit)
                    QueueFrameLiquid(x, y);
                if (type == TileID.Torches || _settings.StructureRules.IsPlatform(type)) FrameHellNeighbor(x, y, 0);
                else if (type == TileID.ClosedDoor) FrameSettleDoor(x, y);
                else if (type == TileID.Pots) CheckPlantPlacementPot(x, y);
                else if (type is TileID.Plants or TileID.CorruptPlants or TileID.JunglePlants or TileID.MushroomPlants or
                    TileID.Plants2 or TileID.JunglePlants2 or TileID.HallowedPlants or TileID.HallowedPlants2 or
                    TileID.CrimsonPlants or TileID.PlantDetritus or TileID.AshPlants) FrameSettlePlant(x, y, tile);
                else if (_lateSolid.Length != 0 && type is TileID.Tables or TileID.Chairs or TileID.Heart or TileID.ManaCrystal or
                    TileID.Statues or TileID.PressurePlates or TileID.LargePiles or TileID.Painting3X3 or TileID.GemLocks) FramePileObject(x, y);
                else FrameDecorationTile(x, y);
            }
        }

        private bool _breakingUnderworldDecoration;

        internal void CheckUnderworldDesertObject(int x, int y)
        {
            if (_version == ChunkGenerator.RegionalFinalCleanupVersion && (_checkingDecoration || _destroyingPile)) return;
            bool smoothWorld = _version == ChunkGenerator.RegionalSmoothWorldVersion;
            if (smoothWorld && _destroyObject) return;
            TileSnapshot tile = Cell(x, y);
            ushort type = tile.TileType;
            int left = x - tile.FrameX % 36 / 18, top = y - tile.FrameY % 36 / 18;
            int style = tile.FrameX / 36;
            bool invalid = false, supported = false;
            for (int col = left; !_breakingUnderworldDecoration && col < left + 2; col++)
            {
                TileSnapshot floor = Cell(col, top + 2);
                bool solid = floor.HasTile && !floor.Inactive && !floor.HalfBlock && BlocksQuickWater(floor);
                if (type == TileID.RollingCactus)
                {
                    bool supportsCactus = solid && floor.Slope is not (1 or 2);
                    if (_placingCaveHouses && _settings.ColumnMode == TerrainColumnMode.VanillaReference)
                    {
                        // 母本 Check2x2 允许洞屋平台支撑仙人球，斜平台须有可站立的顶帧。
                        int frame = floor.FrameX / 18;
                        bool standableTop = floor.Slope is not (1 or 2) ||
                            _settings.StructureRules.IsPlatform(floor.TileType) && frame is (>= 0 and <= 7) or (>= 12 and <= 16) or 25 or 26;
                        supportsCactus = floor.HasTile && !floor.Inactive && !floor.HalfBlock && standableTop &&
                            (IsCaveFrameSupport(floor.TileType) || _settings.StructureRules.IsSolidTop(floor.TileType));
                    }
                    supported |= supportsCactus;
                }
                else invalid |= !solid || floor.Slope != 0;
                for (int row = top; row < top + 2; row++)
                {
                    TileSnapshot part = Cell(col, row);
                    invalid |= !part.HasTile || part.TileType != type || part.FrameX != style * 36 + (col - left) * 18 || part.FrameY != (row - top) * 18;
                }
            }
            if (!_breakingUnderworldDecoration && (invalid || type == TileID.RollingCactus && !supported))
            {
                bool wasDestroyingObject = _destroyObject;
                _destroyObject = true;
                _breakingUnderworldDecoration = true;
                for (int col = left; col < left + 2; col++)
                    for (int row = top; row < top + 2; row++)
                        if (Cell(col, row).HasTile && Cell(col, row).TileType == type) BreakLiquidContactTile(col, row);
                _breakingUnderworldDecoration = false;
                _destroyObject = wasDestroyingObject;
                for (int col = left - 1; col <= left + 2; col++)
                    for (int row = top - 1; row <= top + 2; row++)
                    {
                        if (smoothWorld) SmoothFrame(col, row);
                        else if (_version is >= ChunkGenerator.RegionalVinesVersion and <= ChunkGenerator.RegionalSettleLiquidsAgainVersion) FrameDecorationTile(col, row);
                        else if (col > 5 && col < _settings.Width - 5 && row > 5 && row < _settings.Height - 5) FrameLiquidNeighbor(col, row);
                    }
            }
        }

        private void BreakLiquidContactTile(int x, int y)
        {
            ref TileSnapshot tile = ref Cell(x, y);
            ushort type = tile.TileType;
            TileSnapshot below = Cell(x, y + 1);
            bool blocked = !tile.HasTile || below is { HasTile: true, TileType: TileID.ClosedDoor, FrameY: >= 594 and <= 646, FrameX: < 54 };
            // CheckTileBreakability 对非实心、非顶面物件只检查下方锁门。混合反应的类型筛选在 LiquidCheck 调用点完成。
            if (!blocked && (BlocksMovingLiquid(tile) || _settings.StructureRules.IsSolidTop(type)))
            {
                TileSnapshot above = Cell(x, y - 1);
                ushort support = above.TileType;
                bool protectedTop = type != support && (TileID.Sets.PreventsTileRemovalIfOnTopOfIt[support] || support == TileID.Hellforge);
                if (TileID.Sets.IsATreeTrunk[support])
                    protectedTop &= !(above.FrameX == 66 && above.FrameY is >= 0 and <= 44 || above.FrameX == 88 && above.FrameY is >= 66 and <= 110 || above.FrameY >= 198);
                else if (support == TileID.PalmTree) protectedTop &= above.FrameX is 66 or 220;
                else if (support == TileID.Cactus && type != support) protectedTop = above.FrameX / 18 is 0 or 1 or 4 or 5;
                blocked = above.HasTile && (protectedTop || TileID.Sets.IsAContainer[support] && !TileID.Sets.IsAContainer[type] ||
                    above is { TileType: TileID.ClosedDoor, FrameY: >= 594 and <= 646, FrameX: < 54 } ||
                    tile is { TileType: TileID.ClosedDoor, FrameY: >= 594 and <= 646, FrameX: < 54 });
            }
            if (!blocked && _version is >= ChunkGenerator.RegionalVinesVersion and <= ChunkGenerator.RegionalSettleLiquidsAgainVersion)
                KillDecorationTile(x, y);
            else if (!blocked)
            {
                if (type == TileID.Cobweb && tile.WallType == WallID.SpiderUnsafe) _random.Next(4);
                Cell(x, y, true);
                tile.HasTile = tile.HalfBlock = tile.Inactive = tile.InvisibleBlock = tile.FullbrightBlock = false;
                tile.FrameX = tile.FrameY = -1;
                if (_settings.StructureRules.BlocksWaterDrawing(type)) SquareWallFrame(x, y);
                tile.TileType = tile.TileColor = tile.TileFrameNumber = 0;
                FrameUnderworldReaction(x, y);
            }
        }
    }
}
