using System;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal int FinalMainRandomSamples { get; private set; }

    private sealed partial class BatchField
    {
        private void FinishRemixWorld()
        {
            FinalPassIndex index = _region._finalPassIndex!;
            for (int x = 25; x < _settings.Width - 25; x++)
            for (int y = 25; y < _settings.Height - 25; y++)
            {
                bool candidate = index.Has(FinalMask.Special, x, y);
                if (_settings.NotTheBees && y < _region._worldSurface && (candidate || index.Has(FinalMask.AnyLiquid, x, y)))
                {
                    TileSnapshot tile = Cell(x, y);
                    if (tile.LiquidKind == LiquidKind.Honey)
                    {
                        tile.LiquidKind = LiquidKind.Lava;
                        if (_settings.StructureRules.DiesInLiquid(tile)) KillDecorationTile(x, y);
                        Cell(x, y, true).LiquidKind = LiquidKind.Lava;
                    }
                    if (Cell(x, y).TileType == 375) Cell(x, y, true).TileType = 374;
                    if (Cell(x, y).TileType is 230 or 229 or 659 or 56) KillDecorationTile(x, y);
                    if (Cell(x, y).TileType is 82 or 83 or 84) FrameDecorationTile(x, y);
                }
                if (y < _region._worldSurface + _random.Next(3))
                {
                    bool crimson = (_settings.Drunk || _settings.BothEvils) ? (x < _settings.Width / 2 + _random.Next(-2, 3)) == _settings.CrimsonLeft : _settings.Crimson;
                    for (int col = x - 1; col <= x + 1; col++)
                    for (int row = y - 1; row <= y + 1; row++) if (index.Has(FinalMask.Convertible, col, row)) ConvertRemixMaterial(col, row, crimson);
                }
                bool clearWall = y < _region._worldSurface - _random.Next(19, 22);
                if (candidate)
                {
                    if (clearWall && Cell(x, y).WallType is 178 or 180) Cell(x, y, true).WallType = 0;
                    if (Cell(x, y).HasTile && Cell(x, y).TileType == 56) KillDecorationTile(x, y);
                    if (Cell(x, y).TileType is 189 or 196 or 202)
                    {
                        bool crimson = (_settings.Drunk || _settings.BothEvils) ? (x < _settings.Width / 2 + _random.Next(-2, 3)) == _settings.CrimsonLeft : _settings.Crimson;
                        Cell(x, y, true).TileType = (ushort)(crimson ? 195 : 474);
                    }
                    if (Cell(x, y).WallType is 73 or 82)
                    {
                        bool crimson = (_settings.Drunk || _settings.BothEvils) ? (x < _settings.Width / 2 + _random.Next(-2, 3)) == _settings.CrimsonLeft : _settings.Crimson;
                        Cell(x, y, true).WallType = (ushort)(crimson ? 77 : 233);
                    }
                }
                if (y > _region._rockLayer && y < _settings.Height - 350 && index.Has(FinalMask.Dirt, x, y) && Cell(x, y).HasTile && Cell(x, y).TileType == 0 &&
                    (!Cell(x - 1, y - 1).HasTile || !CoastalSolid(x, y - 1) || !Cell(x + 1, y - 1).HasTile || !Cell(x - 1, y).HasTile ||
                    !Cell(x + 1, y).HasTile || !Cell(x - 1, y + 1).HasTile || !Cell(x, y + 1).HasTile || !Cell(x + 1, y + 1).HasTile)) Cell(x, y, true).TileType = 2;
            }
            QuickFinalWater();
            int num = (int)((double)_settings.Width * 0.38);
            int num2 = (int)((double)_settings.Width * 0.62);
            int num3 = _settings.Height - 135;
            for (int k = num; k < num2 + 15; k++)
            {
                for (int l = _settings.Height - 200; l < num3 + 10; l++)
                {
                    if (!_region._finalPassIndex!.Has(FinalMask.Special, k, l) && !_region._finalPassIndex.Has(FinalMask.AnyLiquid, k, l)) continue;
                    Cell(k, l, true).LiquidAmount = 0;
                    if (Cell(k, l).LiquidKind == LiquidKind.Water) Cell(k, l, true).LiquidKind = LiquidKind.None;
                    if (Cell(k, l).TileType == 58)
                    {
                        Cell(k, l, true).TileType = 57;
                    }
                }
            }
            RefreshFinalIndex();
            _random.NextDouble();
            _random.NextDouble();
            for (int x = 1; x < _settings.Width - 1; x++)
            foreach (int y in _region._finalPassIndex!.Rows(FinalMask.Special, x, _region._worldSurface, _settings.Height - 300))
            {
                ushort type = Cell(x, y).TileType;
                if (type == 2 && (_settings.Anniversary || _random.Next(7) == 0)) GrowTreeWithSettings(x, y, (ushort)(_random.Next(2) == 0 ? 616 : 596));
                else if (type == 20 || _settings.StructureRules.SupportsTree(type)) GrowTree(x, y);
            }
            for (int m = 0; m < _settings.Width; m++)
            {
                byte color = 22;
                byte color2 = 22;
                if (_settings.Drunk || _settings.BothEvils)
                {
                    if ((_settings.CrimsonLeft && m < _settings.Width / 2) || (!_settings.CrimsonLeft && m > _settings.Width / 2))
                    {
                        color2 = 13;
                        color = 13;
                    }
                }
                else if (_settings.Crimson)
                {
                    color2 = 13;
                    color = 13;
                }
                foreach (int n in _region._finalPassIndex!.Rows(FinalMask.Special, m, 0, _settings.Height))
                {
                    if (Cell(m, n).HasTile && ((Cell(m, n).TileType is 41 or 43 or 44) || (Cell(m, n).TileType is 481 or 482 or 483)))
                    {
                        Cell(m, n, true).TileColor = color;
                    }
                    if (_settings.StructureRules.IsDungeonWall(Cell(m, n).WallType))
                    {
                        Cell(m, n, true).WallColor = 25;
                        if (Cell(m, n).TileType == 19 && Cell(m, n).FrameY != 180)
                        {
                            Cell(m, n, true).TileColor = color;
                        }
                    }
                    if (Cell(m, n).HasTile)
                    {
                        bool flag = false;
                        if (_settings.Anniversary)
                        {
                            if (Cell(m, n).TileType == 191)
                            {
                                flag = true;
                            }
                            if (Cell(m, n).HasTile && Cell(m, n).TileType == 151)
                            {
                                Cell(m, n, true).TileColor = color;
                            }
                        }
                        if (Cell(m, n).TileType == 226)
                        {
                            flag = true;
                        }
                        if (Cell(m, n).TileType == 137)
                        {
                            int num4 = Cell(m, n).FrameY / 18;
                            if (num4 >= 1 && num4 <= 4)
                            {
                                flag = true;
                            }
                        }
                        if (flag)
                        {
                            Cell(m, n, true).TileColor = color2;
                        }
                    }
                    if (Cell(m, n).WallType == 244)
                    {
                        Cell(m, n, true).WallColor = 25;
                    }
                    if (Cell(m, n).WallType == 34)
                    {
                        Cell(m, n, true).WallColor = 25;
                    }
                    if (Cell(m, n).WallType == 87)
                    {
                        Cell(m, n, true).WallColor = 25;
                        Cell(m, n, true).TileColor = color2;
                    }
                }
            }
            // WorldGenerator 每项用同一颗种子分别重置 Main.rand 和 genRand。
            Random plantFrames = new(_region._regionSeed);
            double num5 = (double)_settings.Width / 4200.0;
            num5 *= (double)_random.Next(2, 5);
            for (int num6 = 0; (double)num6 < num5; num6++)
            {
                int num7 = _random.Next((int)((double)_settings.Width * 0.39), (int)((double)_settings.Width * 0.61));
                int num8 = _random.Next(10, 31);
                for (int num9 = num7 - num8; num9 <= num7 + num8; num9++)
                {
                    foreach (int num10 in _region._finalPassIndex!.Rows(FinalMask.Special, num9, _settings.Height - 250, _settings.Height - 25))
                    {
                        if (Cell(num9, num10).TileType == 637)
                        {
                            Cell(num9, num10, true).FrameX = (short)(18 * plantFrames.Next(6, 11));
                            _region.FinalMainRandomSamples++;
                        }
                    }
                }
            }
            if (_settings.NotTheBees)
            {
                for (int num11 = 3; num11 < _settings.Width - 3; num11++)
                {
                    bool flag2 = true;
                    for (int num12 = 0; (double)num12 < _region._worldSurface; num12++)
                    {
                        if (flag2 && !_region._finalPassIndex!.Has(FinalMask.Active, num11, num12) && !_region._finalPassIndex.Has(FinalMask.Special, num11, num12)) continue;
                        if (flag2)
                        {
                            if (Cell(num11, num12).WallType == 86)
                            {
                                Cell(num11, num12, true).WallType = 0;
                            }
                            if (Cell(num11, num12).HasTile)
                            {
                                flag2 = false;
                            }
                        }
                        else if (Cell(num11, num12).WallType == 0 && Cell(num11, num12 + 1).WallType == 0 && Cell(num11, num12 + 2).WallType == 0 && Cell(num11, num12 + 3).WallType == 0 && Cell(num11, num12 + 4).WallType == 0 && Cell(num11 - 1, num12).WallType == 0 && Cell(num11 + 1, num12).WallType == 0 && Cell(num11 - 2, num12).WallType == 0 && Cell(num11 + 2, num12).WallType == 0 && !Cell(num11, num12).HasTile && !Cell(num11, num12 + 1).HasTile && !Cell(num11, num12 + 2).HasTile && !Cell(num11, num12 + 3).HasTile)
                        {
                            flag2 = true;
                        }
                    }
                }
            }
            QuickFinalWater();
            for (int num13 = 0; num13 < _settings.Width; num13++)
            {
                foreach (int num14 in _region._finalPassIndex!.Rows(FinalMask.Special, num13, 0, _settings.Height))
                {
                    if (Cell(num13, num14).TileType == 518)
                    {
                        CheckLilyPad(num13, num14);
                    }
                }
            }
        }

        private void QuickFinalWater()
        {
            RefreshFinalIndex();
            _underworldWetRows = new ulong[_settings.Height][];
            for (int x = 0; x < _settings.Width; x++)
                foreach (int y in _region._finalPassIndex!.Rows(FinalMask.Water, x, 0, _settings.Height)) MarkUnderworldLiquid(x, y);
            if (_settings.GeneratingWorld) ClearSettleShimmerWater(_lateInput.Shimmer);
            SettleUnderworldLiquid();
            if (_settings.GeneratingWorld) ClearSettleShimmerWater(_lateInput.Shimmer);
            RefreshFinalIndex();
        }
    }
}
