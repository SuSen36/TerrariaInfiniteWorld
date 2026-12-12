using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void GenerateDyePlants()
        {
            for (int i = 0; i < _settings.Width; i++)
            {
                PlantDye(_random.Next(100, _settings.Width - 100), _random.Next(100, (_settings.Height - 200)));
            }
            MatureTheHerbPlants();
            GrowGlowTulips();
        }

        private void PlantDye(int i, int j, bool exoticPlant = false)
        {
            Random unifiedRandom = _random;
            if (!Cell(i, j).HasTile || i < 95 || i > _settings.Width - 95 || j < 95 || j > _settings.Height - 95)
            {
                return;
            }
            int num = 90;
            if (exoticPlant)
            {
                num = 240;
            }
            if (((double)j < _region._worldSurface || _settings.Remix) && (!Cell(i, j - 1).HasTile || Cell(i, j - 1).TileType == 3 || Cell(i, j - 1).TileType == 51 || Cell(i, j - 1).TileType == 61 || Cell(i, j - 1).TileType == 73 || Cell(i, j - 1).TileType == 74 || Cell(i, j - 1).TileType == 184))
            {
                int num2 = Math.Clamp(i - num, 1, _settings.Width - 1 - 1);
                int num3 = Math.Clamp(i + num, 1, _settings.Width - 1 - 1);
                int num4 = Math.Clamp(j - num, 1, _settings.Height - 1 - 1);
                int num5 = Math.Clamp(j + num, 1, _settings.Height - 1 - 1);
                for (int k = num2; k < num3; k++)
                {
                    for (int l = num4; l < num5; l++)
                    {
                        if (Cell(k, l).HasTile && Cell(k, l).TileType == 227 && (!exoticPlant || Cell(k, l).FrameX >= 272) && (exoticPlant || Cell(k, l).FrameX < 272))
                        {
                            return;
                        }
                    }
                }
                if (exoticPlant)
                {
                    int type = Cell(i, j).TileType;
                    bool flag = _settings.DecorationRules.ConvertibleGrass[type] || _settings.DecorationRules.ConvertibleMoss[type] || type == 0;
                    if (Cell(i, j - 1).LiquidAmount > 0 && (Cell(i, j - 1).LiquidType is (ushort)LiquidID.Lava or (ushort)LiquidID.Honey))
                    {
                        flag = false;
                    }
                    if (flag)
                    {
                        PlaceDyeTile((i, j - 1), _random.Next(8, 12));
                    }
                }
                else if (Cell(i, j).TileType == 2 || Cell(i, j).TileType == 109)
                {
                    if (unifiedRandom.Next(4) == 0)
                    {
                        PlaceDyeTile((i, j - 1), 4);
                    }
                    else
                    {
                        PlaceDyeTile((i, j - 1), 3);
                    }
                }
                else if (Cell(i, j).TileType == 60)
                {
                    if (unifiedRandom.Next(2) == 0)
                    {
                        PlaceDyeTile((i, j - 1), 2);
                    }
                    else
                    {
                        PlaceDyeTile((i, j - 1), 4);
                    }
                }
                else if (Cell(i, j).TileType == 53 && Cell(i, j - 1).LiquidAmount == byte.MaxValue && Cell(i, j - 2).LiquidAmount == byte.MaxValue)
                {
                    PlaceDyeTile((i, j - 1), 2);
                }
                else if (Cell(i, j).TileType == 80 && !Cell(i - 1, j - 1).HasTile && !Cell(i + 1, j - 1).HasTile)
                {
                    bool flag2 = true;
                    for (int m = i - 5; m <= i + 5; m++)
                    {
                        for (int n = j - 5; n <= j + 15; n++)
                        {
                            if (Cell(m, n).HasTile && (Cell(m, n).TileType == 112 || Cell(m, n).TileType == 234))
                            {
                                flag2 = false;
                            }
                        }
                    }
                    if (flag2)
                    {
                        PlaceDyeTile((i, j - 1), 6);
                    }
                }
            }
            if ((!((double)j >= _region._worldSurface) && !_settings.Remix) || j >= (_settings.Height - 200))
            {
                return;
            }
            if (!Cell(i, j - 1).HasTile || Cell(i, j - 1).TileType == 3 || Cell(i, j - 1).TileType == 51 || Cell(i, j - 1).TileType == 61 || Cell(i, j - 1).TileType == 73 || Cell(i, j - 1).TileType == 74 || Cell(i, j - 1).TileType == 184)
            {
                int num6 = Math.Clamp(i - num, 1, _settings.Width - 1 - 1);
                int num7 = Math.Clamp(i + num, 1, _settings.Width - 1 - 1);
                int num8 = Math.Clamp(j - num, 1, _settings.Height - 1 - 1);
                int num9 = Math.Clamp(j + num, 1, _settings.Height - 1 - 1);
                for (int num10 = num6; num10 < num7; num10++)
                {
                    for (int num11 = num8; num11 < num9; num11++)
                    {
                        if (Cell(num10, num11).HasTile && Cell(num10, num11).TileType == 227 && (!exoticPlant || Cell(num10, num11).FrameX >= 272) && (exoticPlant || Cell(num10, num11).FrameX < 272))
                        {
                            return;
                        }
                    }
                }
                if (exoticPlant)
                {
                    int type2 = Cell(i, j).TileType;
                    if (_settings.DecorationRules.ConvertibleGrass[type2] || _settings.DecorationRules.ConvertibleMoss[type2] || type2 == 0)
                    {
                        PlaceDyeTile((i, j - 1), _random.Next(8, 12));
                    }
                }
                else if (Cell(i, j).TileType == 60)
                {
                    if (unifiedRandom.Next(2) == 0)
                    {
                        PlaceDyeTile((i, j - 1), 2);
                    }
                    else if (unifiedRandom.Next(2) == 0)
                    {
                        PlaceDyeTile((i, j - 1), 0);
                    }
                    else
                    {
                        PlaceDyeTile((i, j - 1), 1);
                    }
                }
                else if (Cell(i, j).TileType == 0 || Cell(i, j).TileType == 1 || Cell(i, j).TileType == 59)
                {
                    if (unifiedRandom.Next(2) == 0)
                    {
                        PlaceDyeTile((i, j - 1), 0);
                    }
                    else
                    {
                        PlaceDyeTile((i, j - 1), 1);
                    }
                }
                else if (Cell(i, j - 1).LiquidAmount == byte.MaxValue && Cell(i, j - 2).LiquidAmount == byte.MaxValue)
                {
                    PlaceDyeTile((i, j - 1), 5);
                }
            }
            if (Cell(i, j + 1).HasTile || exoticPlant)
            {
                return;
            }
            for (int num12 = i - num; num12 < i + num; num12++)
            {
                for (int num13 = j - num; num13 < j + num; num13++)
                {
                    if (Cell(num12, num13).HasTile && Cell(num12, num13).TileType == 227)
                    {
                        return;
                    }
                }
            }
            if (Cell(i, j).TileType == 0)
            {
                PlaceDyeTile((i, j + 1), 7);
            }
        }

        private void PlaceDye(int x, int y, int style)
        {
            bool flag = false;
            if (style == 7)
            {
                if (Cell(x, y + 1).HasTile && Cell(x, y + 1).TileType != 3 && Cell(x, y + 1).TileType != 51 && Cell(x, y + 1).TileType != 61 && Cell(x, y + 1).TileType != 73 && Cell(x, y + 1).TileType != 74 && Cell(x, y + 1).TileType != 184)
                {
                    return;
                }
                if (DecorationSolid(x, y - 1) && !Cell(x, y + 1).HasTile)
                {
                    flag = true;
                }
            }
            else
            {
                if (Cell(x, y - 1).HasTile && Cell(x, y - 1).TileType != 3 && Cell(x, y - 1).TileType != 51 && Cell(x, y - 1).TileType != 61 && Cell(x, y - 1).TileType != 73 && Cell(x, y - 1).TileType != 74 && Cell(x, y - 1).TileType != 184)
                {
                    return;
                }
                if (style == 6)
                {
                    if ((Cell(x, y + 1).HasTile && !Cell(x, y + 1).Inactive) && Cell(x, y + 1).TileType == 80 && !Cell(x - 1, y + 1).HasTile && !Cell(x + 1, y + 1).HasTile)
                    {
                        flag = true;
                    }
                }
                else if (DecorationSolid(x, y + 1) && !Cell(x, y - 1).HasTile)
                {
                    switch (style)
                    {
                    case 5:
                        if (Cell(x, y).LiquidAmount == byte.MaxValue && Cell(x, y).LiquidType == LiquidID.Water)
                        {
                            flag = true;
                        }
                        break;
                    case 8:
                    case 9:
                    case 10:
                    case 11:
                        flag = true;
                        break;
                    default:
                        if (Cell(x, y).LiquidAmount != 0)
                        {
                            break;
                        }
                        if (style == 3 || style == 4)
                        {
                            if (Cell(x, y).WallType == 0)
                            {
                                flag = true;
                            }
                        }
                        else
                        {
                            flag = true;
                        }
                        break;
                    }
                }
            }
            if (flag)
            {
                Cell(x, y, true).TileType = 227;
                Cell(x, y, true).HasTile = true;
                Cell(x, y, true).HalfBlock = false;
                Cell(x, y, true).Slope = 0;
                Cell(x, y, true).FrameY = 0;
                Cell(x, y, true).FrameX = (short)(34 * style);
            }
        }

        private void PlaceDyeTile((int X, int Y) anchor, int style)
        {
            if (PreparePlantPlacement(anchor, 227))
            {
                PlaceDye(anchor.X, anchor.Y, style);
                FrameDecorationSquare(anchor.X, anchor.Y);
                if (Cell(anchor.X, anchor.Y).HasTile) FrameDecorationSquare(anchor.X, anchor.Y);
            }
        }

        private void MatureTheHerbPlants()
        {
            for (int i = 10; i < _settings.Width - 10; i++)
            {
                for (int j = 10; j < _settings.Height - 10; j++)
                {
                    if ((double)j > _region._rockLayer && (Cell(i, j + 1).TileType == 59 || Cell(i, j + 1).TileType == 0) && DecorationSolid(i, j + 1) && !Cell(i, j).HasTile && Cell(i, j).LiquidAmount == 0 && _random.Next(25) == 0)
                    {
                        Cell(i, j, true).HasTile = true;
                        Cell(i, j, true).TileType = 82;
                        Cell(i, j, true).FrameX = 36;
                        Cell(i, j, true).FrameY = 0;
                    }
                    if (Cell(i, j).TileType == 82 && _random.Next(3) == 0)
                    {
                        Cell(i, j, true).TileType = 83;
                        if (Cell(i, j).FrameX == 36 && _random.Next(2) == 0)
                        {
                            Cell(i, j, true).TileType = 84;
                        }
                        if (Cell(i, j).FrameX == 108 && _random.Next(3) == 0)
                        {
                            Cell(i, j, true).TileType = 84;
                        }
                    }
                }
            }
        }

        private void GrowGlowTulips()
        {
            int num = ((_settings.Width > 4200) ? ((_settings.Width <= 6400) ? 1 : 2) : 0);
            int num2 = 100;
            int num3 = 300;
            int num4 = 2;
            num4 = num switch
            {
                1 => 4,
                2 => 6,
                _ => 2,
            };
            int num5 = 0;
            int num6 = 10000;
            int num7 = (int)((double)num6 * 0.75);
            while (num5 < num4)
            {
                num6--;
                if (num6 <= 0)
                {
                    break;
                }
                int i = ((num5 >= num4 / 2 && (num6 <= num7 || _random.Next(2) != 0)) ? _random.Next(_settings.Width - num3, _settings.Width - num2) : _random.Next(num2, num3));
                int j = ((!_settings.Remix) ? _random.Next((int)_region._worldSurface, _settings.Height - 200) : _random.Next((int)_region._worldSurface, _settings.Height - 350));
                if (TryGrowingGlowTulip(i, j))
                {
                    num5++;
                }
            }
        }

        private bool NoNearbyGlowTulips(int i, int j)
        {
            int num = Math.Clamp(i - 120, 10, _settings.Width - 1 - 10);
            int num2 = Math.Clamp(i + 120, 10, _settings.Width - 1 - 10);
            int num3 = Math.Clamp(j - 120, 10, _settings.Height - 1 - 10);
            int num4 = Math.Clamp(j + 120, 10, _settings.Height - 1 - 10);
            for (int k = num; k <= num2; k++)
            {
                for (int l = num3; l <= num4; l++)
                {
                    TileSnapshot tile = Cell(k, l);
                    if (tile.HasTile && tile.TileType == 656)
                    {
                        return false;
                    }
                }
            }
            return true;
        }

        private bool HasValidGroundForGlowTulipBelowSpot(int x, int y)
        {
            if (!InsideDecorationRegion(x, y, 2))
            {
                return false;
            }
            TileSnapshot tile = Cell(x, y + 1);
            if (!tile.HasTile)
            {
                return false;
            }
            ushort type = tile.TileType;
            if (type < 0)
            {
                return false;
            }
            if (type != 0 && type != 70 && type != 633 && type != 59 && type != 225 && !_settings.DecorationRules.ConvertibleGrass[type] && !_settings.DecorationRules.ConvertibleStone[type] && !_settings.DecorationRules.ConvertibleMoss[type])
            {
                return false;
            }
            return !tile.Inactive && !tile.HalfBlock && tile.Slope is not (1 or 2) && SolidGenerationMaterial(tile.TileType);
        }

        private void FramePlantPlacementWithPots(int x, int y)
        {
            for (int col = x - 1; col <= x + 1; col++)
                for (int row = y - 1; row <= y + 1; row++)
                {
                    if (!InsideDecorationRegion(col, row, 6)) continue;
                    FrameDecorationTile(col, row, col == x && row == y);
                    if (Cell(col, row) is { HasTile: true, TileType: TileID.Pots }) CheckPlantPlacementPot(col, row);
                }
        }

        private void CheckPlantPlacementPot(int x, int y)
        {
            TileSnapshot part = Cell(x, y);
            int left = x - part.FrameX / 18 % 2, top = y - part.FrameY / 18 % 2;
            int style = part.FrameY / 36;
            bool intact = true;
            for (int col = left; col < left + 2 && intact; col++)
            {
                TileSnapshot ground = Cell(col, top + 2);
                bool platform = _settings.DecorationRules.Platforms[ground.TileType];
                intact = ground.HasTile && !ground.Inactive && !ground.HalfBlock &&
                    (ground.Slope == 0 || platform && ground.Slope is 1 or 2) && (platform || DecorationMaterialSolid(ground.TileType));
                for (int row = top; row < top + 2 && intact; row++)
                {
                    TileSnapshot piece = Cell(col, row);
                    intact = piece.HasTile && piece.TileType == TileID.Pots && piece.FrameX / 18 % 2 == col - left &&
                        piece.FrameY == style * 36 + (row - top) * 18;
                }
            }
            if (!intact)
            {
                for (int col = left; col < left + 2; col++)
                    for (int row = top; row < top + 2; row++)
                        if (Cell(col, row) is { HasTile: true, TileType: TileID.Pots }) KillDecorationTile(col, row);
                // 原版专服在跳过碎片生成前仍会抽取这些样式的随机数。
                if (style is >= 25 and <= 30)
                {
                    int first = style < 28 ? 217 : 315, end = style < 28 ? 220 : 317;
                    _random.Next(first, end);
                    _random.Next(first, end);
                }
                else if (style is >= 31 and <= 33)
                    for (int pieces = _random.Next(2, 5); pieces > 0; pieces--) _random.Next(6);
            }
        }

        private bool TryGrowingGlowTulip(int i, int j)
        {
            int num = 5;
            for (int k = 0; k < num; k++)
            {
                int num2 = _random.Next(Math.Max(10, i - 10), Math.Min(_settings.Width - 10, i + 10));
                int num3 = _random.Next(Math.Max(10, j - 10), Math.Min(_settings.Height - 10, j + 10));
                if (!HasValidGroundForGlowTulipBelowSpot(num2, num3) || !NoNearbyGlowTulips(num2, num3))
                {
                    continue;
                }
                if (PreparePlantPlacement((num2, num3), 656))
                {
                    ref TileSnapshot target = ref Cell(num2, num3, true);
                    if (!target.HasTile || _settings.DecorationRules.CuttableTiles[target.TileType] || _settings.DecorationRules.BreakableWhenPlacing[target.TileType])
                    {
                        target.HasTile = true;
                        target.TileType = 656;
                        target.Slope = 0;
                        target.HalfBlock = false;
                        target.FrameX = target.FrameY = 0;
                    }
                    if (target.HasTile) FramePlantPlacementWithPots(num2, num3);
                }
                TileSnapshot tile = Cell(num2, num3);
                if (tile.HasTile && tile.TileType == 656)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
