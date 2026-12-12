using System;
using System.Collections.Generic;
using System.Numerics;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal readonly record struct CrackedBrickEffect(GlobalTilePosition Tile, ushort BrickType, bool Wet = false, ushort Liquid = default);
    internal readonly List<CrackedBrickEffect> CrackedBrickEffects = new();
    internal int PublishedCrackedBrickEffects { get; set; }

    private sealed partial class BatchField
    {
        private const int SmoothMargin = 20;

        // 位图保存轮廓候选。第二轮的抽样发生在所有图格条件之前，跳过的坐标仍推进随机流。
        private void GenerateSmoothWorld(ulong[][] candidates)
        {
            int height = _settings.Height;
            for (int sweep = 0; sweep < 2; sweep++)
            {
                for (int x = SmoothMargin; x < _settings.Width - SmoothMargin; x++)
                {
                    int next = SmoothMargin;
                    ulong[] column = candidates[x];
                    for (int word = SmoothMargin / 64; word <= (height - SmoothMargin - 1) / 64; word++)
                    {
                        ulong remaining = ulong.MaxValue;
                        while ((column[word] & remaining) != 0)
                        {
                            int bit = BitOperations.TrailingZeroCount(column[word] & remaining);
                            int y = word * 64 + bit;
                            remaining = (ulong.MaxValue - 1) << bit;
                            if (y < SmoothMargin || y >= height - SmoothMargin) continue;
                            if (sweep == 0) FirstSweep(x, y);
                            else
                            {
                                while (next < y) { _random.Next(2); next++; }
                                SecondSweep(x, y);
                                next = y + 1;
                            }
                        }
                    }
                    if (sweep == 1)
                        while (next < height - SmoothMargin) { _random.Next(2); next++; }
                }
            }

            void FirstSweep(int i, int j)
            {
                if (Cell(i, j).TileType != 48 && Cell(i, j).TileType != 137 && Cell(i, j).TileType != 232 && Cell(i, j).TileType != 191 && Cell(i, j).TileType != 151 && Cell(i, j).TileType != 274)
                {
                    if (!Cell(i, j - 1).HasTile && Cell(i - 1, j).TileType != 136 && Cell(i + 1, j).TileType != 136)
                    {
                        if (SmoothSolid(i, j) && TileID.Sets.CanBeClearedDuringGeneration[Cell(i, j).TileType])
                        {
                            if (!Cell(i - 1, j).HalfBlock && !Cell(i + 1, j).HalfBlock && Cell(i - 1, j).Slope == 0 && Cell(i + 1, j).Slope == 0)
                            {
                                if (SmoothSolid(i, j + 1))
                                {
                                    if (!SmoothSolid(i - 1, j) && !Cell(i - 1, j + 1).HalfBlock && SmoothSolid(i - 1, j + 1) && SmoothSolid(i + 1, j) && !Cell(i + 1, j - 1).HasTile)
                                    {
                                        if (_random.Next(2) == 0)
                                        {
                                            SetSlope(i, j, 2);
                                        }
                                        else
                                        {
                                            ToggleHalf(i, j);
                                        }
                                    }
                                    else if (!SmoothSolid(i + 1, j) && !Cell(i + 1, j + 1).HalfBlock && SmoothSolid(i + 1, j + 1) && SmoothSolid(i - 1, j) && !Cell(i - 1, j - 1).HasTile)
                                    {
                                        if (_random.Next(2) == 0)
                                        {
                                            SetSlope(i, j, 1);
                                        }
                                        else
                                        {
                                            ToggleHalf(i, j);
                                        }
                                    }
                                    else if (SmoothSolid(i + 1, j + 1) && SmoothSolid(i - 1, j + 1) && !Cell(i + 1, j).HasTile && !Cell(i - 1, j).HasTile)
                                    {
                                        ToggleHalf(i, j);
                                    }
                                    if (SmoothSolid(i, j))
                                    {
                                        if (SmoothSolid(i - 1, j) && SmoothSolid(i + 1, j + 2) && !Cell(i + 1, j).HasTile && !Cell(i + 1, j + 1).HasTile && !Cell(i - 1, j - 1).HasTile)
                                        {
                                            RemoveSmoothTile(i, j);
                                        }
                                        else if (SmoothSolid(i + 1, j) && SmoothSolid(i - 1, j + 2) && !Cell(i - 1, j).HasTile && !Cell(i - 1, j + 1).HasTile && !Cell(i + 1, j - 1).HasTile)
                                        {
                                            RemoveSmoothTile(i, j);
                                        }
                                        else if (!Cell(i - 1, j + 1).HasTile && !Cell(i - 1, j).HasTile && SmoothSolid(i + 1, j) && SmoothSolid(i, j + 2))
                                        {
                                            if (_random.Next(5) == 0)
                                            {
                                                RemoveSmoothTile(i, j);
                                            }
                                            else if (_random.Next(5) == 0)
                                            {
                                                ToggleHalf(i, j);
                                            }
                                            else
                                            {
                                                SetSlope(i, j, 2);
                                            }
                                        }
                                        else if (!Cell(i + 1, j + 1).HasTile && !Cell(i + 1, j).HasTile && SmoothSolid(i - 1, j) && SmoothSolid(i, j + 2))
                                        {
                                            if (_random.Next(5) == 0)
                                            {
                                                RemoveSmoothTile(i, j);
                                            }
                                            else if (_random.Next(5) == 0)
                                            {
                                                ToggleHalf(i, j);
                                            }
                                            else
                                            {
                                                SetSlope(i, j, 1);
                                            }
                                        }
                                    }
                                }
                                if (SmoothSolid(i, j) && !Cell(i - 1, j).HasTile && !Cell(i + 1, j).HasTile)
                                {
                                    RemoveSmoothTile(i, j);
                                }
                            }
                        }
                        else if (!Cell(i, j).HasTile && Cell(i, j + 1).TileType != 151 && Cell(i, j + 1).TileType != 274)
                        {
                            if (Cell(i + 1, j).TileType != 190 && Cell(i + 1, j).TileType != 48 && Cell(i + 1, j).TileType != 232 && SmoothSolid(i - 1, j + 1) && SmoothSolid(i + 1, j) && !Cell(i - 1, j).HasTile && !Cell(i + 1, j - 1).HasTile)
                            {
                                if (Cell(i + 1, j).TileType == 495)
                                {
                                    PlaceSmoothTile(i, j, Cell(i + 1, j).TileType);
                                }
                                else
                                {
                                    PlaceSmoothTile(i, j, Cell(i, j + 1).TileType);
                                }
                                if (_random.Next(2) == 0)
                                {
                                    SetSlope(i, j, 2);
                                }
                                else
                                {
                                    ToggleHalf(i, j);
                                }
                            }
                            if (Cell(i - 1, j).TileType != 190 && Cell(i - 1, j).TileType != 48 && Cell(i - 1, j).TileType != 232 && SmoothSolid(i + 1, j + 1) && SmoothSolid(i - 1, j) && !Cell(i + 1, j).HasTile && !Cell(i - 1, j - 1).HasTile)
                            {
                                if (Cell(i - 1, j).TileType == 495)
                                {
                                    PlaceSmoothTile(i, j, Cell(i - 1, j).TileType);
                                }
                                else
                                {
                                    PlaceSmoothTile(i, j, Cell(i, j + 1).TileType);
                                }
                                if (_random.Next(2) == 0)
                                {
                                    SetSlope(i, j, 1);
                                }
                                else
                                {
                                    ToggleHalf(i, j);
                                }
                            }
                        }
                    }
                    else if (!Cell(i, j + 1).HasTile && _random.Next(2) == 0 && SmoothSolid(i, j) && !Cell(i - 1, j).HalfBlock && !Cell(i + 1, j).HalfBlock && Cell(i - 1, j).Slope == 0 && Cell(i + 1, j).Slope == 0 && SmoothSolid(i, j - 1))
                    {
                        if (SmoothSolid(i - 1, j) && !SmoothSolid(i + 1, j) && SmoothSolid(i - 1, j - 1))
                        {
                            SetSlope(i, j, 3);
                        }
                        else if (SmoothSolid(i + 1, j) && !SmoothSolid(i - 1, j) && SmoothSolid(i + 1, j - 1))
                        {
                            SetSlope(i, j, 4);
                        }
                    }
                    if (TileID.Sets.Conversion.Sand[Cell(i, j).TileType])
                    {
                        SmoothSurfaceSand((i, j), CanShape(i, j));
                    }
                }
            }

            void SecondSweep(int k, int l)
            {
                if (_random.Next(2) == 0 && !Cell(k, l - 1).HasTile && Cell(k, l).TileType != 137 && Cell(k, l).TileType != 48 && Cell(k, l).TileType != 232 && Cell(k, l).TileType != 191 && Cell(k, l).TileType != 151 && Cell(k, l).TileType != 274 && Cell(k, l).TileType != 75 && Cell(k, l).TileType != 76 && SmoothSolid(k, l) && Cell(k - 1, l).TileType != 137 && Cell(k + 1, l).TileType != 137)
                {
                    if (SmoothSolid(k, l + 1) && SmoothSolid(k + 1, l) && !Cell(k - 1, l).HasTile)
                    {
                        SetSlope(k, l, 2);
                    }
                    if (SmoothSolid(k, l + 1) && SmoothSolid(k - 1, l) && !Cell(k + 1, l).HasTile)
                    {
                        SetSlope(k, l, 1);
                    }
                }
                if (Cell(k, l).Slope == 1 && !SmoothSolid(k - 1, l))
                {
                    SetSlope(k, l);
                    ToggleHalf(k, l);
                }
                if (Cell(k, l).Slope == 2 && !SmoothSolid(k + 1, l))
                {
                    SetSlope(k, l);
                    ToggleHalf(k, l);
                }
            }

            void RemoveSmoothTile(int x, int y)
            {
                ref TileSnapshot tile = ref Cell(x, y);
                if (!tile.HasTile || !SmoothCanKill(x, y)) return;
                ushort type = tile.TileType;
                // KillTile 在专服仍逐粒选择灰尘种类，这些分支与地形共用 genRand。
                int dustSamples = type switch
                {
                    2 or 23 or 25 or 37 or 58 or 76 or 109 or 204 or 370 or 385 or 477 or 478 or 492 or 633 or 641 or 661 or 684 => 10,
                    _ => 0
                };
                for (int i = 0; i < dustSamples; i++) _random.Next();
                Cell(x, y, true);
                if (type is >= 481 and <= 483)
                {
                    long globalX = checked(_geometry.GetChunkStartX(new ChunkCoord(_firstChunk, 0)) + x);
                    ReadOnlySpan<(int X, int Y)> offsets = [(-1,0),(1,0),(0,-1),(0,1),(-1,-1),(1,-1),(-1,1),(1,1)];
                    for (int direction = 0; direction < offsets.Length; direction++)
                    {
                        (int dx, int dy) = offsets[direction];
                        TileSnapshot neighbor = Cell(x + dx, y + dy);
                        if (neighbor.HasTile && _random.Next(direction == 2 ? 3 : 6) == 0 && neighbor.TileType is >= 481 and <= 483)
                        {
                            tile.HasTile = false;
                            RemoveSmoothTile(x + dx, y + dy);
                            _region.CrackedBrickEffects.Add(new(new GlobalTilePosition(checked(globalX + dx), y + dy), 0));
                        }
                    }
                    // 10×10 碎砖弹的湿碰撞底边为格内第 11 像素。发布时窗口液面可能已改变。
                    TileSnapshot liquid = tile;
                    bool wet = liquid.LiquidAmount > 80;
                    if (liquid.LiquidAmount == 0 && tile.HasTile && tile.Slope != 0)
                    {
                        liquid = Cell(x, y - 1);
                        wet = liquid.LiquidAmount > 0;
                    }
                    _region.CrackedBrickEffects.Add(new(new GlobalTilePosition(globalX, y), type, wet, liquid.LiquidType));
                }
                tile.HasTile = tile.HalfBlock = tile.Inactive = tile.InvisibleBlock = tile.FullbrightBlock = false;
                tile.FrameX = tile.FrameY = -1;
                tile.Slope = tile.TileColor = tile.TileFrameNumber = 0;
                if (type == 58 && y > _settings.Height - 200 || type == 230 && _settings.Good && _random.Next(2) == 0)
                {
                    tile.LiquidType = (ushort)LiquidID.Lava;
                    tile.LiquidAmount = 128;
                }
                if (_settings.StructureRules.BlocksWaterDrawing(type)) SquareWallFrame(x, y);
                tile.TileType = 0;
                for (int col = x - 1; col <= x + 1; col++)
                    for (int row = y - 1; row <= y + 1; row++) SmoothFrame(col, row, col == x && row == y);
                ExtendContour(x, y);
            }

            void PlaceSmoothTile(int x, int y, ushort material)
            {
                ref TileSnapshot tile = ref Cell(x, y, true);
                if (material is 2 or 23 or 60 or 70 or 109 or 199 or 633 or 661 or 662) return;
                if ((tile.LiquidAmount != 0 || tile.CheckingLiquid) && (material is 3 or 4 or 24 or 27 or 32 or 51 or 69 or 72 or 201 or 352 or 529 or 624 or 637 or 656 || TileID.Sets.TreeSapling[material])) return;
                if (TileID.Sets.ResetsHalfBrickPlacementAttempt[material])
                {
                    tile.HalfBlock = false;
                    tile.FrameX = tile.FrameY = 0;
                }
                tile.HasTile = true;
                tile.TileType = material;
                if (_settings.Anniversary && !_settings.Remix && material is 53 or 396 or 397) tile.TileColor = 7;
                if (_settings.StructureRules.BlocksWaterDrawing(material)) SquareWallFrame(x, y);
                for (int col = x - 1; col <= x + 1; col++)
                    for (int row = y - 1; row <= y + 1; row++) SmoothFrame(col, row, col == x && row == y);
                ExtendContour(x, y);
            }

            void ExtendContour(int x, int y)
            {
                for (int col = x - 2; col <= x + 2; col++)
                    for (int row = y - 2; row <= y + 2; row++) candidates[col][row / 64] |= 1UL << (row & 63);
            }

            bool SmoothSolid(int x, int y) => SolidCell(x, y) && Cell(x, y).TileType != 137;
            bool CanShape(int x, int y) => Cell(x, y).TileType is not (10 or 30 or 48 or 137 or 138 or 190 or 232 or 380 or 387 or 388 or 476 or 484 or 664 or 665)
                && (!Cell(x, y - 1).HasTile || !TileID.Sets.PreventsTileHammeringIfOnTopOfIt[Cell(x, y - 1).TileType]) && SmoothCanKill(x, y);
            void SetSlope(int x, int y, byte slope = 0)
            {
                if (CanShape(x, y))
                {
                    ref TileSnapshot tile = ref Cell(x, y, true);
                    tile.HalfBlock = false;
                    tile.Slope = slope;
                }
            }
            void ToggleHalf(int x, int y)
            {
                if (CanShape(x, y))
                {
                    ref TileSnapshot tile = ref Cell(x, y, true);
                    tile.HalfBlock = !tile.HalfBlock;
                }
            }
        }

        private bool SmoothCanKill(int x, int y)
        {
            TileSnapshot tile = Cell(x, y), above = Cell(x, y - 1);
            bool allowed = tile.HasTile;
            if (above.HasTile)
            {
                ushort type = above.TileType;
                if (type is 21 or 26 or 72 or 77 or 88 or 467 or 488) allowed = false;
                else if (tile.TileType != type && TileID.Sets.IsATreeTrunk[type])
                    allowed &= above.FrameY >= 198 || above.FrameX == 66 && above.FrameY is >= 0 and <= 44 || above.FrameX == 88 && above.FrameY is >= 66 and <= 110;
                else if (type == 323 && tile.TileType != type && above.FrameX is 66 or 220) allowed = false;
                else if (type == 80 && tile.TileType != type && above.FrameX / 18 is 0 or 1 or 4 or 5) allowed = false;
            }
            return allowed;
        }
    }
}
