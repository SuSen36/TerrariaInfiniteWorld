using System;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private bool EmptyTileCheck(int startX, int endX, int startY, int endY, int ignoreID = -1)
        {
            if (startX < 0)
            {
                return false;
            }
            if (endX >= _settings.Width)
            {
                return false;
            }
            if (startY < 0)
            {
                return false;
            }
            if (endY >= _settings.Height)
            {
                return false;
            }
            bool flag = false;
            if (ignoreID != -1 && _settings.DecorationRules.CommonSaplings[ignoreID])
            {
                flag = true;
            }
            for (int i = startX; i < endX + 1; i++)
            {
                for (int j = startY; j < endY + 1; j++)
                {
                    if (!Cell(i, j).HasTile)
                    {
                        continue;
                    }
                    switch (ignoreID)
                    {
                    case -1:
                        return false;
                    case 11:
                        if (Cell(i, j).TileType == 11)
                        {
                            continue;
                        }
                        return false;
                    case 71:
                        if (Cell(i, j).TileType == 71)
                        {
                            continue;
                        }
                        return false;
                    }
                    if (flag)
                    {
                        if (_settings.DecorationRules.CommonSaplings[Cell(i, j).TileType])
                        {
                            break;
                        }
                        if (!_settings.DecorationRules.IgnoredBySaplings[Cell(i, j).TileType])
                        {
                            return false;
                        }
                    }
                }
            }
            return true;
        }

        private bool GrowTree(int i, int y)
        {
            int j;
            for (j = y; _settings.DecorationRules.TreeSaplings[Cell(i, j).TileType]; j++)
            {
            }
            if ((Cell(i - 1, j - 1).LiquidAmount != 0 || Cell(i, j - 1).LiquidAmount != 0 || Cell(i + 1, j - 1).LiquidAmount != 0) && !_settings.NotTheBees)
            {
                return false;
            }
            if ((Cell(i, j).HasTile && !Cell(i, j).Inactive) && !Cell(i, j).HalfBlock && Cell(i, j).Slope == 0 && _settings.StructureRules.SupportsTree(Cell(i, j).TileType) && ((_settings.Remix && (double)j > _region._worldSurface) || Cell(i, j - 1).WallType == 0 || _settings.DecorationRules.PlantWalls[Cell(i, j - 1).WallType]) && ((Cell(i - 1, j).HasTile && _settings.StructureRules.SupportsTree(Cell(i - 1, j).TileType)) || (Cell(i + 1, j).HasTile && _settings.StructureRules.SupportsTree(Cell(i + 1, j).TileType))))
            {
                TileSnapshot cache = Cell(i, j);
                int num = 2;
                int num2 = _random.Next(5, 17);
                int num3 = num2 + 4;
                if (Cell(i, j).TileType == 60)
                {
                    num3 += 5;
                }
                bool flag = false;
                if (Cell(i, j).TileType == 70 && EmptyTileCheck(i - num, i + num, j - num3, j - 3, 20) && EmptyTileCheck(i - 1, i + 1, j - 2, j - 1, 20))
                {
                    flag = true;
                }
                if (EmptyTileCheck(i - num, i + num, j - num3, j - 1, 20))
                {
                    flag = true;
                }
                if (flag)
                {
                    bool flag2 = _settings.Remix && (double)j < _region._worldSurface;
                    bool flag3 = false;
                    bool flag4 = false;
                    int num4;
                    for (int k = j - num2; k < j; k++)
                    {
                        Cell(i, k, true).TileFrameNumber = (byte)_random.Next(3);
                        Cell(i, k, true).HasTile = true;
                        Cell(i, k, true).TileType = 5;
                        CopyAshTreeColor(ref Cell(i, k, true), cache);
                        num4 = _random.Next(3);
                        int num5 = _random.Next(10);
                        if (k == j - 1 || k == j - num2)
                        {
                            num5 = 0;
                        }
                        while (((num5 == 5 || num5 == 7) && flag3) || ((num5 == 6 || num5 == 7) && flag4))
                        {
                            num5 = _random.Next(10);
                        }
                        flag3 = false;
                        flag4 = false;
                        if (num5 == 5 || num5 == 7)
                        {
                            flag3 = true;
                        }
                        if (num5 == 6 || num5 == 7)
                        {
                            flag4 = true;
                        }
                        switch (num5)
                        {
                        case 1:
                            if (num4 == 0)
                            {
                                Cell(i, k, true).FrameX = 0;
                                Cell(i, k, true).FrameY = 66;
                            }
                            if (num4 == 1)
                            {
                                Cell(i, k, true).FrameX = 0;
                                Cell(i, k, true).FrameY = 88;
                            }
                            if (num4 == 2)
                            {
                                Cell(i, k, true).FrameX = 0;
                                Cell(i, k, true).FrameY = 110;
                            }
                            break;
                        case 2:
                            if (num4 == 0)
                            {
                                Cell(i, k, true).FrameX = 22;
                                Cell(i, k, true).FrameY = 0;
                            }
                            if (num4 == 1)
                            {
                                Cell(i, k, true).FrameX = 22;
                                Cell(i, k, true).FrameY = 22;
                            }
                            if (num4 == 2)
                            {
                                Cell(i, k, true).FrameX = 22;
                                Cell(i, k, true).FrameY = 44;
                            }
                            break;
                        case 3:
                            if (num4 == 0)
                            {
                                Cell(i, k, true).FrameX = 44;
                                Cell(i, k, true).FrameY = 66;
                            }
                            if (num4 == 1)
                            {
                                Cell(i, k, true).FrameX = 44;
                                Cell(i, k, true).FrameY = 88;
                            }
                            if (num4 == 2)
                            {
                                Cell(i, k, true).FrameX = 44;
                                Cell(i, k, true).FrameY = 110;
                            }
                            break;
                        case 4:
                            if (num4 == 0)
                            {
                                Cell(i, k, true).FrameX = 22;
                                Cell(i, k, true).FrameY = 66;
                            }
                            if (num4 == 1)
                            {
                                Cell(i, k, true).FrameX = 22;
                                Cell(i, k, true).FrameY = 88;
                            }
                            if (num4 == 2)
                            {
                                Cell(i, k, true).FrameX = 22;
                                Cell(i, k, true).FrameY = 110;
                            }
                            break;
                        case 5:
                            if (num4 == 0)
                            {
                                Cell(i, k, true).FrameX = 88;
                                Cell(i, k, true).FrameY = 0;
                            }
                            if (num4 == 1)
                            {
                                Cell(i, k, true).FrameX = 88;
                                Cell(i, k, true).FrameY = 22;
                            }
                            if (num4 == 2)
                            {
                                Cell(i, k, true).FrameX = 88;
                                Cell(i, k, true).FrameY = 44;
                            }
                            break;
                        case 6:
                            if (num4 == 0)
                            {
                                Cell(i, k, true).FrameX = 66;
                                Cell(i, k, true).FrameY = 66;
                            }
                            if (num4 == 1)
                            {
                                Cell(i, k, true).FrameX = 66;
                                Cell(i, k, true).FrameY = 88;
                            }
                            if (num4 == 2)
                            {
                                Cell(i, k, true).FrameX = 66;
                                Cell(i, k, true).FrameY = 110;
                            }
                            break;
                        case 7:
                            if (num4 == 0)
                            {
                                Cell(i, k, true).FrameX = 110;
                                Cell(i, k, true).FrameY = 66;
                            }
                            if (num4 == 1)
                            {
                                Cell(i, k, true).FrameX = 110;
                                Cell(i, k, true).FrameY = 88;
                            }
                            if (num4 == 2)
                            {
                                Cell(i, k, true).FrameX = 110;
                                Cell(i, k, true).FrameY = 110;
                            }
                            break;
                        default:
                            if (num4 == 0)
                            {
                                Cell(i, k, true).FrameX = 0;
                                Cell(i, k, true).FrameY = 0;
                            }
                            if (num4 == 1)
                            {
                                Cell(i, k, true).FrameX = 0;
                                Cell(i, k, true).FrameY = 22;
                            }
                            if (num4 == 2)
                            {
                                Cell(i, k, true).FrameX = 0;
                                Cell(i, k, true).FrameY = 44;
                            }
                            break;
                        }
                        if (num5 == 5 || num5 == 7)
                        {
                            Cell(i - 1, k, true).HasTile = true;
                            Cell(i - 1, k, true).TileType = 5;
                            CopyAshTreeColor(ref Cell(i - 1, k, true), cache);
                            num4 = _random.Next(3);
                            if (_random.Next(3) < 2 && !flag2)
                            {
                                if (num4 == 0)
                                {
                                    Cell(i - 1, k, true).FrameX = 44;
                                    Cell(i - 1, k, true).FrameY = 198;
                                }
                                if (num4 == 1)
                                {
                                    Cell(i - 1, k, true).FrameX = 44;
                                    Cell(i - 1, k, true).FrameY = 220;
                                }
                                if (num4 == 2)
                                {
                                    Cell(i - 1, k, true).FrameX = 44;
                                    Cell(i - 1, k, true).FrameY = 242;
                                }
                            }
                            else
                            {
                                if (num4 == 0)
                                {
                                    Cell(i - 1, k, true).FrameX = 66;
                                    Cell(i - 1, k, true).FrameY = 0;
                                }
                                if (num4 == 1)
                                {
                                    Cell(i - 1, k, true).FrameX = 66;
                                    Cell(i - 1, k, true).FrameY = 22;
                                }
                                if (num4 == 2)
                                {
                                    Cell(i - 1, k, true).FrameX = 66;
                                    Cell(i - 1, k, true).FrameY = 44;
                                }
                            }
                        }
                        if (num5 != 6 && num5 != 7)
                        {
                            continue;
                        }
                        Cell(i + 1, k, true).HasTile = true;
                        Cell(i + 1, k, true).TileType = 5;
                        CopyAshTreeColor(ref Cell(i + 1, k, true), cache);
                        num4 = _random.Next(3);
                        if (_random.Next(3) < 2 && !flag2)
                        {
                            if (num4 == 0)
                            {
                                Cell(i + 1, k, true).FrameX = 66;
                                Cell(i + 1, k, true).FrameY = 198;
                            }
                            if (num4 == 1)
                            {
                                Cell(i + 1, k, true).FrameX = 66;
                                Cell(i + 1, k, true).FrameY = 220;
                            }
                            if (num4 == 2)
                            {
                                Cell(i + 1, k, true).FrameX = 66;
                                Cell(i + 1, k, true).FrameY = 242;
                            }
                        }
                        else
                        {
                            if (num4 == 0)
                            {
                                Cell(i + 1, k, true).FrameX = 88;
                                Cell(i + 1, k, true).FrameY = 66;
                            }
                            if (num4 == 1)
                            {
                                Cell(i + 1, k, true).FrameX = 88;
                                Cell(i + 1, k, true).FrameY = 88;
                            }
                            if (num4 == 2)
                            {
                                Cell(i + 1, k, true).FrameX = 88;
                                Cell(i + 1, k, true).FrameY = 110;
                            }
                        }
                    }
                    int num6 = _random.Next(3);
                    bool flag5 = false;
                    bool flag6 = false;
                    if ((Cell(i - 1, j).HasTile && !Cell(i - 1, j).Inactive) && !Cell(i - 1, j).HalfBlock && Cell(i - 1, j).Slope == 0 && _settings.StructureRules.SupportsTree(Cell(i - 1, j).TileType))
                    {
                        flag5 = true;
                    }
                    if ((Cell(i + 1, j).HasTile && !Cell(i + 1, j).Inactive) && !Cell(i + 1, j).HalfBlock && Cell(i + 1, j).Slope == 0 && _settings.StructureRules.SupportsTree(Cell(i + 1, j).TileType))
                    {
                        flag6 = true;
                    }
                    if (!flag5)
                    {
                        if (num6 == 0)
                        {
                            num6 = 2;
                        }
                        if (num6 == 1)
                        {
                            num6 = 3;
                        }
                    }
                    if (!flag6)
                    {
                        if (num6 == 0)
                        {
                            num6 = 1;
                        }
                        if (num6 == 2)
                        {
                            num6 = 3;
                        }
                    }
                    if (flag5 && !flag6)
                    {
                        num6 = 2;
                    }
                    if (flag6 && !flag5)
                    {
                        num6 = 1;
                    }
                    if (num6 == 0 || num6 == 1)
                    {
                        Cell(i + 1, j - 1, true).HasTile = true;
                        Cell(i + 1, j - 1, true).TileType = 5;
                        CopyAshTreeColor(ref Cell(i + 1, j - 1, true), cache);
                        num4 = _random.Next(3);
                        if (num4 == 0)
                        {
                            Cell(i + 1, j - 1, true).FrameX = 22;
                            Cell(i + 1, j - 1, true).FrameY = 132;
                        }
                        if (num4 == 1)
                        {
                            Cell(i + 1, j - 1, true).FrameX = 22;
                            Cell(i + 1, j - 1, true).FrameY = 154;
                        }
                        if (num4 == 2)
                        {
                            Cell(i + 1, j - 1, true).FrameX = 22;
                            Cell(i + 1, j - 1, true).FrameY = 176;
                        }
                    }
                    if (num6 == 0 || num6 == 2)
                    {
                        Cell(i - 1, j - 1, true).HasTile = true;
                        Cell(i - 1, j - 1, true).TileType = 5;
                        CopyAshTreeColor(ref Cell(i - 1, j - 1, true), cache);
                        num4 = _random.Next(3);
                        if (num4 == 0)
                        {
                            Cell(i - 1, j - 1, true).FrameX = 44;
                            Cell(i - 1, j - 1, true).FrameY = 132;
                        }
                        if (num4 == 1)
                        {
                            Cell(i - 1, j - 1, true).FrameX = 44;
                            Cell(i - 1, j - 1, true).FrameY = 154;
                        }
                        if (num4 == 2)
                        {
                            Cell(i - 1, j - 1, true).FrameX = 44;
                            Cell(i - 1, j - 1, true).FrameY = 176;
                        }
                    }
                    num4 = _random.Next(3);
                    switch (num6)
                    {
                    case 0:
                        if (num4 == 0)
                        {
                            Cell(i, j - 1, true).FrameX = 88;
                            Cell(i, j - 1, true).FrameY = 132;
                        }
                        if (num4 == 1)
                        {
                            Cell(i, j - 1, true).FrameX = 88;
                            Cell(i, j - 1, true).FrameY = 154;
                        }
                        if (num4 == 2)
                        {
                            Cell(i, j - 1, true).FrameX = 88;
                            Cell(i, j - 1, true).FrameY = 176;
                        }
                        break;
                    case 1:
                        if (num4 == 0)
                        {
                            Cell(i, j - 1, true).FrameX = 0;
                            Cell(i, j - 1, true).FrameY = 132;
                        }
                        if (num4 == 1)
                        {
                            Cell(i, j - 1, true).FrameX = 0;
                            Cell(i, j - 1, true).FrameY = 154;
                        }
                        if (num4 == 2)
                        {
                            Cell(i, j - 1, true).FrameX = 0;
                            Cell(i, j - 1, true).FrameY = 176;
                        }
                        break;
                    case 2:
                        if (num4 == 0)
                        {
                            Cell(i, j - 1, true).FrameX = 66;
                            Cell(i, j - 1, true).FrameY = 132;
                        }
                        if (num4 == 1)
                        {
                            Cell(i, j - 1, true).FrameX = 66;
                            Cell(i, j - 1, true).FrameY = 154;
                        }
                        if (num4 == 2)
                        {
                            Cell(i, j - 1, true).FrameX = 66;
                            Cell(i, j - 1, true).FrameY = 176;
                        }
                        break;
                    }
                    if (_random.Next(13) != 0 && !flag2)
                    {
                        num4 = _random.Next(3);
                        if (num4 == 0)
                        {
                            Cell(i, j - num2, true).FrameX = 22;
                            Cell(i, j - num2, true).FrameY = 198;
                        }
                        if (num4 == 1)
                        {
                            Cell(i, j - num2, true).FrameX = 22;
                            Cell(i, j - num2, true).FrameY = 220;
                        }
                        if (num4 == 2)
                        {
                            Cell(i, j - num2, true).FrameX = 22;
                            Cell(i, j - num2, true).FrameY = 242;
                        }
                    }
                    else
                    {
                        num4 = _random.Next(3);
                        if (num4 == 0)
                        {
                            Cell(i, j - num2, true).FrameX = 0;
                            Cell(i, j - num2, true).FrameY = 198;
                        }
                        if (num4 == 1)
                        {
                            Cell(i, j - num2, true).FrameX = 0;
                            Cell(i, j - num2, true).FrameY = 220;
                        }
                        if (num4 == 2)
                        {
                            Cell(i, j - num2, true).FrameX = 0;
                            Cell(i, j - num2, true).FrameY = 242;
                        }
                    }
                    RangeFrame(i - 2, j - num2 - 1, i + 2, j + 1);
                    return true;
                }
            }
            return false;
        }

        private bool GrowTreeWithSettings(int checkedX, int checkedY, ushort treeType)
        {
            int i;
            for (i = checkedY; Cell(checkedX, i).TileType == (treeType - 1); i++)
            {
            }
            if (Cell(checkedX - 1, i - 1).LiquidAmount != 0 || Cell(checkedX, i - 1).LiquidAmount != 0 || Cell(checkedX + 1, i - 1).LiquidAmount != 0)
            {
                return false;
            }
            TileSnapshot tile = Cell(checkedX, i);
            if (!(tile.HasTile && !tile.Inactive) || tile.HalfBlock || tile.Slope != 0)
            {
                return false;
            }
            bool flag = _settings.DecorationRules.PlantWalls[Cell(checkedX, i - 1).WallType];
            if (!_settings.DecorationRules.ConvertibleGrass[tile.TileType] || !flag)
            {
                return false;
            }
            if ((!Cell(checkedX - 1, i).HasTile || !_settings.DecorationRules.ConvertibleGrass[Cell(checkedX - 1, i).TileType]) && (!Cell(checkedX + 1, i).HasTile || !_settings.DecorationRules.ConvertibleGrass[Cell(checkedX + 1, i).TileType]))
            {
                return false;
            }
            TileSnapshot cache = Cell(checkedX, i);
            int num = 2;
            int num2 = _random.Next(7, 12 + 1);
            int num3 = num2 + 4;
            if (!EmptyTileCheck(checkedX - num, checkedX + num, i - num3, i - 1, 20))
            {
                return false;
            }
            bool flag2 = false;
            bool flag3 = false;
            int num4;
            for (int j = i - num2; j < i; j++)
            {
                ref TileSnapshot tile2 = ref Cell(checkedX, j, true);
                tile2.TileFrameNumber = (byte)_random.Next(3);
                tile2.HasTile = true;
                tile2.TileType = treeType;
                CopyAshTreeColor(ref tile2, cache);
                num4 = _random.Next(3);
                int num5 = _random.Next(10);
                if (j == i - 1 || j == i - num2)
                {
                    num5 = 0;
                }
                while (((num5 == 5 || num5 == 7) && flag2) || ((num5 == 6 || num5 == 7) && flag3))
                {
                    num5 = _random.Next(10);
                }
                flag2 = false;
                flag3 = false;
                if (num5 == 5 || num5 == 7)
                {
                    flag2 = true;
                }
                if (num5 == 6 || num5 == 7)
                {
                    flag3 = true;
                }
                switch (num5)
                {
                case 1:
                    if (num4 == 0)
                    {
                        tile2.FrameX = 0;
                        tile2.FrameY = 66;
                    }
                    if (num4 == 1)
                    {
                        tile2.FrameX = 0;
                        tile2.FrameY = 88;
                    }
                    if (num4 == 2)
                    {
                        tile2.FrameX = 0;
                        tile2.FrameY = 110;
                    }
                    break;
                case 2:
                    if (num4 == 0)
                    {
                        tile2.FrameX = 22;
                        tile2.FrameY = 0;
                    }
                    if (num4 == 1)
                    {
                        tile2.FrameX = 22;
                        tile2.FrameY = 22;
                    }
                    if (num4 == 2)
                    {
                        tile2.FrameX = 22;
                        tile2.FrameY = 44;
                    }
                    break;
                case 3:
                    if (num4 == 0)
                    {
                        tile2.FrameX = 44;
                        tile2.FrameY = 66;
                    }
                    if (num4 == 1)
                    {
                        tile2.FrameX = 44;
                        tile2.FrameY = 88;
                    }
                    if (num4 == 2)
                    {
                        tile2.FrameX = 44;
                        tile2.FrameY = 110;
                    }
                    break;
                case 4:
                    if (num4 == 0)
                    {
                        tile2.FrameX = 22;
                        tile2.FrameY = 66;
                    }
                    if (num4 == 1)
                    {
                        tile2.FrameX = 22;
                        tile2.FrameY = 88;
                    }
                    if (num4 == 2)
                    {
                        tile2.FrameX = 22;
                        tile2.FrameY = 110;
                    }
                    break;
                case 5:
                    if (num4 == 0)
                    {
                        tile2.FrameX = 88;
                        tile2.FrameY = 0;
                    }
                    if (num4 == 1)
                    {
                        tile2.FrameX = 88;
                        tile2.FrameY = 22;
                    }
                    if (num4 == 2)
                    {
                        tile2.FrameX = 88;
                        tile2.FrameY = 44;
                    }
                    break;
                case 6:
                    if (num4 == 0)
                    {
                        tile2.FrameX = 66;
                        tile2.FrameY = 66;
                    }
                    if (num4 == 1)
                    {
                        tile2.FrameX = 66;
                        tile2.FrameY = 88;
                    }
                    if (num4 == 2)
                    {
                        tile2.FrameX = 66;
                        tile2.FrameY = 110;
                    }
                    break;
                case 7:
                    if (num4 == 0)
                    {
                        tile2.FrameX = 110;
                        tile2.FrameY = 66;
                    }
                    if (num4 == 1)
                    {
                        tile2.FrameX = 110;
                        tile2.FrameY = 88;
                    }
                    if (num4 == 2)
                    {
                        tile2.FrameX = 110;
                        tile2.FrameY = 110;
                    }
                    break;
                default:
                    if (num4 == 0)
                    {
                        tile2.FrameX = 0;
                        tile2.FrameY = 0;
                    }
                    if (num4 == 1)
                    {
                        tile2.FrameX = 0;
                        tile2.FrameY = 22;
                    }
                    if (num4 == 2)
                    {
                        tile2.FrameX = 0;
                        tile2.FrameY = 44;
                    }
                    break;
                }
                if (num5 == 5 || num5 == 7)
                {
                    ref TileSnapshot tile3 = ref Cell(checkedX - 1, j, true);
                    tile3.HasTile = true;
                    tile3.TileType = treeType;
                    CopyAshTreeColor(ref tile3, cache);
                    num4 = _random.Next(3);
                    if (_random.Next(3) < 2)
                    {
                        if (num4 == 0)
                        {
                            tile3.FrameX = 44;
                            tile3.FrameY = 198;
                        }
                        if (num4 == 1)
                        {
                            tile3.FrameX = 44;
                            tile3.FrameY = 220;
                        }
                        if (num4 == 2)
                        {
                            tile3.FrameX = 44;
                            tile3.FrameY = 242;
                        }
                    }
                    else
                    {
                        if (num4 == 0)
                        {
                            tile3.FrameX = 66;
                            tile3.FrameY = 0;
                        }
                        if (num4 == 1)
                        {
                            tile3.FrameX = 66;
                            tile3.FrameY = 22;
                        }
                        if (num4 == 2)
                        {
                            tile3.FrameX = 66;
                            tile3.FrameY = 44;
                        }
                    }
                }
                if (num5 != 6 && num5 != 7)
                {
                    continue;
                }
                ref TileSnapshot tile4 = ref Cell(checkedX + 1, j, true);
                tile4.HasTile = true;
                tile4.TileType = treeType;
                CopyAshTreeColor(ref tile4, cache);
                num4 = _random.Next(3);
                if (_random.Next(3) < 2)
                {
                    if (num4 == 0)
                    {
                        tile4.FrameX = 66;
                        tile4.FrameY = 198;
                    }
                    if (num4 == 1)
                    {
                        tile4.FrameX = 66;
                        tile4.FrameY = 220;
                    }
                    if (num4 == 2)
                    {
                        tile4.FrameX = 66;
                        tile4.FrameY = 242;
                    }
                }
                else
                {
                    if (num4 == 0)
                    {
                        tile4.FrameX = 88;
                        tile4.FrameY = 66;
                    }
                    if (num4 == 1)
                    {
                        tile4.FrameX = 88;
                        tile4.FrameY = 88;
                    }
                    if (num4 == 2)
                    {
                        tile4.FrameX = 88;
                        tile4.FrameY = 110;
                    }
                }
            }
            bool flag4 = false;
            bool flag5 = false;
            if ((Cell(checkedX - 1, i).HasTile && !Cell(checkedX - 1, i).Inactive) && !Cell(checkedX - 1, i).HalfBlock && Cell(checkedX - 1, i).Slope == 0 && _settings.StructureRules.SupportsTree(Cell(checkedX - 1, i).TileType))
            {
                flag4 = true;
            }
            if ((Cell(checkedX + 1, i).HasTile && !Cell(checkedX + 1, i).Inactive) && !Cell(checkedX + 1, i).HalfBlock && Cell(checkedX + 1, i).Slope == 0 && _settings.StructureRules.SupportsTree(Cell(checkedX + 1, i).TileType))
            {
                flag5 = true;
            }
            if (_random.Next(3) == 0)
            {
                flag4 = false;
            }
            if (_random.Next(3) == 0)
            {
                flag5 = false;
            }
            if (flag5)
            {
                Cell(checkedX + 1, i - 1, true).HasTile = true;
                Cell(checkedX + 1, i - 1, true).TileType = treeType;
                CopyAshTreeColor(ref Cell(checkedX + 1, i - 1, true), cache);
                num4 = _random.Next(3);
                if (num4 == 0)
                {
                    Cell(checkedX + 1, i - 1, true).FrameX = 22;
                    Cell(checkedX + 1, i - 1, true).FrameY = 132;
                }
                if (num4 == 1)
                {
                    Cell(checkedX + 1, i - 1, true).FrameX = 22;
                    Cell(checkedX + 1, i - 1, true).FrameY = 154;
                }
                if (num4 == 2)
                {
                    Cell(checkedX + 1, i - 1, true).FrameX = 22;
                    Cell(checkedX + 1, i - 1, true).FrameY = 176;
                }
            }
            if (flag4)
            {
                Cell(checkedX - 1, i - 1, true).HasTile = true;
                Cell(checkedX - 1, i - 1, true).TileType = treeType;
                CopyAshTreeColor(ref Cell(checkedX - 1, i - 1, true), cache);
                num4 = _random.Next(3);
                if (num4 == 0)
                {
                    Cell(checkedX - 1, i - 1, true).FrameX = 44;
                    Cell(checkedX - 1, i - 1, true).FrameY = 132;
                }
                if (num4 == 1)
                {
                    Cell(checkedX - 1, i - 1, true).FrameX = 44;
                    Cell(checkedX - 1, i - 1, true).FrameY = 154;
                }
                if (num4 == 2)
                {
                    Cell(checkedX - 1, i - 1, true).FrameX = 44;
                    Cell(checkedX - 1, i - 1, true).FrameY = 176;
                }
            }
            num4 = _random.Next(3);
            if (flag4 && flag5)
            {
                if (num4 == 0)
                {
                    Cell(checkedX, i - 1, true).FrameX = 88;
                    Cell(checkedX, i - 1, true).FrameY = 132;
                }
                if (num4 == 1)
                {
                    Cell(checkedX, i - 1, true).FrameX = 88;
                    Cell(checkedX, i - 1, true).FrameY = 154;
                }
                if (num4 == 2)
                {
                    Cell(checkedX, i - 1, true).FrameX = 88;
                    Cell(checkedX, i - 1, true).FrameY = 176;
                }
            }
            else if (flag4)
            {
                if (num4 == 0)
                {
                    Cell(checkedX, i - 1, true).FrameX = 0;
                    Cell(checkedX, i - 1, true).FrameY = 132;
                }
                if (num4 == 1)
                {
                    Cell(checkedX, i - 1, true).FrameX = 0;
                    Cell(checkedX, i - 1, true).FrameY = 154;
                }
                if (num4 == 2)
                {
                    Cell(checkedX, i - 1, true).FrameX = 0;
                    Cell(checkedX, i - 1, true).FrameY = 176;
                }
            }
            else if (flag5)
            {
                if (num4 == 0)
                {
                    Cell(checkedX, i - 1, true).FrameX = 66;
                    Cell(checkedX, i - 1, true).FrameY = 132;
                }
                if (num4 == 1)
                {
                    Cell(checkedX, i - 1, true).FrameX = 66;
                    Cell(checkedX, i - 1, true).FrameY = 154;
                }
                if (num4 == 2)
                {
                    Cell(checkedX, i - 1, true).FrameX = 66;
                    Cell(checkedX, i - 1, true).FrameY = 176;
                }
            }
            if (_random.Next(13) != 0)
            {
                num4 = _random.Next(3);
                if (num4 == 0)
                {
                    Cell(checkedX, i - num2, true).FrameX = 22;
                    Cell(checkedX, i - num2, true).FrameY = 198;
                }
                if (num4 == 1)
                {
                    Cell(checkedX, i - num2, true).FrameX = 22;
                    Cell(checkedX, i - num2, true).FrameY = 220;
                }
                if (num4 == 2)
                {
                    Cell(checkedX, i - num2, true).FrameX = 22;
                    Cell(checkedX, i - num2, true).FrameY = 242;
                }
            }
            else
            {
                num4 = _random.Next(3);
                if (num4 == 0)
                {
                    Cell(checkedX, i - num2, true).FrameX = 0;
                    Cell(checkedX, i - num2, true).FrameY = 198;
                }
                if (num4 == 1)
                {
                    Cell(checkedX, i - num2, true).FrameX = 0;
                    Cell(checkedX, i - num2, true).FrameY = 220;
                }
                if (num4 == 2)
                {
                    Cell(checkedX, i - num2, true).FrameX = 0;
                    Cell(checkedX, i - num2, true).FrameY = 242;
                }
            }
            RangeFrame(checkedX - 2, i - num2 - 1, checkedX + 2, i + 1);
            return true;
        }

        private bool GrowEpicTree(int i, int y)
        {
            int j;
            for (j = y; _settings.DecorationRules.TreeSaplings[Cell(i, j).TileType]; j++)
            {
            }
            if (Cell(i, j).HasTile && !Cell(i, j).HalfBlock && Cell(i, j).Slope == 0 && Cell(i, j).TileType == 2 && Cell(i, j - 1).WallType == 0 && Cell(i, j - 1).LiquidAmount == 0 && ((Cell(i - 1, j).HasTile && (Cell(i - 1, j).TileType == 2 || Cell(i - 1, j).TileType == 23 || Cell(i - 1, j).TileType == 60 || Cell(i - 1, j).TileType == 109 || _settings.DecorationRules.CanGrowModTree(Cell(i - 1, j).TileType))) || (Cell(i + 1, j).HasTile && (Cell(i + 1, j).TileType == 2 || Cell(i + 1, j).TileType == 23 || Cell(i + 1, j).TileType == 60 || Cell(i + 1, j).TileType == 109 || _settings.DecorationRules.CanGrowModTree(Cell(i + 1, j).TileType)))))
            {
                int num = 2;
                if (EmptyTileCheck(i - num, i + num, j - 55, j - 1, 20))
                {
                    bool flag = false;
                    bool flag2 = false;
                    int num2 = _random.Next(20, 30);
                    if (_settings.Drunk)
                    {
                        num2 = _random.Next(3, 7);
                    }
                    int num3;
                    for (int k = j - num2; k < j; k++)
                    {
                        Cell(i, k, true).TileFrameNumber = (byte)_random.Next(3);
                        Cell(i, k, true).HasTile = true;
                        Cell(i, k, true).TileType = 5;
                        num3 = _random.Next(3);
                        int num4 = _random.Next(10);
                        if (k == j - 1 || k == j - num2)
                        {
                            num4 = 0;
                        }
                        while (((num4 == 5 || num4 == 7) && flag) || ((num4 == 6 || num4 == 7) && flag2))
                        {
                            num4 = _random.Next(10);
                        }
                        flag = false;
                        flag2 = false;
                        if (num4 == 5 || num4 == 7)
                        {
                            flag = true;
                        }
                        if (num4 == 6 || num4 == 7)
                        {
                            flag2 = true;
                        }
                        switch (num4)
                        {
                        case 1:
                            if (num3 == 0)
                            {
                                Cell(i, k, true).FrameX = 0;
                                Cell(i, k, true).FrameY = 66;
                            }
                            if (num3 == 1)
                            {
                                Cell(i, k, true).FrameX = 0;
                                Cell(i, k, true).FrameY = 88;
                            }
                            if (num3 == 2)
                            {
                                Cell(i, k, true).FrameX = 0;
                                Cell(i, k, true).FrameY = 110;
                            }
                            break;
                        case 2:
                            if (num3 == 0)
                            {
                                Cell(i, k, true).FrameX = 22;
                                Cell(i, k, true).FrameY = 0;
                            }
                            if (num3 == 1)
                            {
                                Cell(i, k, true).FrameX = 22;
                                Cell(i, k, true).FrameY = 22;
                            }
                            if (num3 == 2)
                            {
                                Cell(i, k, true).FrameX = 22;
                                Cell(i, k, true).FrameY = 44;
                            }
                            break;
                        case 3:
                            if (num3 == 0)
                            {
                                Cell(i, k, true).FrameX = 44;
                                Cell(i, k, true).FrameY = 66;
                            }
                            if (num3 == 1)
                            {
                                Cell(i, k, true).FrameX = 44;
                                Cell(i, k, true).FrameY = 88;
                            }
                            if (num3 == 2)
                            {
                                Cell(i, k, true).FrameX = 44;
                                Cell(i, k, true).FrameY = 110;
                            }
                            break;
                        case 4:
                            if (num3 == 0)
                            {
                                Cell(i, k, true).FrameX = 22;
                                Cell(i, k, true).FrameY = 66;
                            }
                            if (num3 == 1)
                            {
                                Cell(i, k, true).FrameX = 22;
                                Cell(i, k, true).FrameY = 88;
                            }
                            if (num3 == 2)
                            {
                                Cell(i, k, true).FrameX = 22;
                                Cell(i, k, true).FrameY = 110;
                            }
                            break;
                        case 5:
                            if (num3 == 0)
                            {
                                Cell(i, k, true).FrameX = 88;
                                Cell(i, k, true).FrameY = 0;
                            }
                            if (num3 == 1)
                            {
                                Cell(i, k, true).FrameX = 88;
                                Cell(i, k, true).FrameY = 22;
                            }
                            if (num3 == 2)
                            {
                                Cell(i, k, true).FrameX = 88;
                                Cell(i, k, true).FrameY = 44;
                            }
                            break;
                        case 6:
                            if (num3 == 0)
                            {
                                Cell(i, k, true).FrameX = 66;
                                Cell(i, k, true).FrameY = 66;
                            }
                            if (num3 == 1)
                            {
                                Cell(i, k, true).FrameX = 66;
                                Cell(i, k, true).FrameY = 88;
                            }
                            if (num3 == 2)
                            {
                                Cell(i, k, true).FrameX = 66;
                                Cell(i, k, true).FrameY = 110;
                            }
                            break;
                        case 7:
                            if (num3 == 0)
                            {
                                Cell(i, k, true).FrameX = 110;
                                Cell(i, k, true).FrameY = 66;
                            }
                            if (num3 == 1)
                            {
                                Cell(i, k, true).FrameX = 110;
                                Cell(i, k, true).FrameY = 88;
                            }
                            if (num3 == 2)
                            {
                                Cell(i, k, true).FrameX = 110;
                                Cell(i, k, true).FrameY = 110;
                            }
                            break;
                        default:
                            if (num3 == 0)
                            {
                                Cell(i, k, true).FrameX = 0;
                                Cell(i, k, true).FrameY = 0;
                            }
                            if (num3 == 1)
                            {
                                Cell(i, k, true).FrameX = 0;
                                Cell(i, k, true).FrameY = 22;
                            }
                            if (num3 == 2)
                            {
                                Cell(i, k, true).FrameX = 0;
                                Cell(i, k, true).FrameY = 44;
                            }
                            break;
                        }
                        if (num4 == 5 || num4 == 7)
                        {
                            Cell(i - 1, k, true).HasTile = true;
                            Cell(i - 1, k, true).TileType = 5;
                            num3 = _random.Next(3);
                            if (_random.Next(3) < 2)
                            {
                                if (num3 == 0)
                                {
                                    Cell(i - 1, k, true).FrameX = 44;
                                    Cell(i - 1, k, true).FrameY = 198;
                                }
                                if (num3 == 1)
                                {
                                    Cell(i - 1, k, true).FrameX = 44;
                                    Cell(i - 1, k, true).FrameY = 220;
                                }
                                if (num3 == 2)
                                {
                                    Cell(i - 1, k, true).FrameX = 44;
                                    Cell(i - 1, k, true).FrameY = 242;
                                }
                            }
                            else
                            {
                                if (num3 == 0)
                                {
                                    Cell(i - 1, k, true).FrameX = 66;
                                    Cell(i - 1, k, true).FrameY = 0;
                                }
                                if (num3 == 1)
                                {
                                    Cell(i - 1, k, true).FrameX = 66;
                                    Cell(i - 1, k, true).FrameY = 22;
                                }
                                if (num3 == 2)
                                {
                                    Cell(i - 1, k, true).FrameX = 66;
                                    Cell(i - 1, k, true).FrameY = 44;
                                }
                            }
                        }
                        if (num4 != 6 && num4 != 7)
                        {
                            continue;
                        }
                        Cell(i + 1, k, true).HasTile = true;
                        Cell(i + 1, k, true).TileType = 5;
                        num3 = _random.Next(3);
                        if (_random.Next(3) < 2)
                        {
                            if (num3 == 0)
                            {
                                Cell(i + 1, k, true).FrameX = 66;
                                Cell(i + 1, k, true).FrameY = 198;
                            }
                            if (num3 == 1)
                            {
                                Cell(i + 1, k, true).FrameX = 66;
                                Cell(i + 1, k, true).FrameY = 220;
                            }
                            if (num3 == 2)
                            {
                                Cell(i + 1, k, true).FrameX = 66;
                                Cell(i + 1, k, true).FrameY = 242;
                            }
                        }
                        else
                        {
                            if (num3 == 0)
                            {
                                Cell(i + 1, k, true).FrameX = 88;
                                Cell(i + 1, k, true).FrameY = 66;
                            }
                            if (num3 == 1)
                            {
                                Cell(i + 1, k, true).FrameX = 88;
                                Cell(i + 1, k, true).FrameY = 88;
                            }
                            if (num3 == 2)
                            {
                                Cell(i + 1, k, true).FrameX = 88;
                                Cell(i + 1, k, true).FrameY = 110;
                            }
                        }
                    }
                    int num5 = _random.Next(3);
                    bool flag3 = false;
                    bool flag4 = false;
                    if (Cell(i - 1, j).HasTile && !Cell(i - 1, j).HalfBlock && Cell(i - 1, j).Slope == 0 && (Cell(i - 1, j).TileType == 2 || Cell(i - 1, j).TileType == 23 || Cell(i - 1, j).TileType == 60 || Cell(i - 1, j).TileType == 109 || _settings.DecorationRules.CanGrowModTree(Cell(i - 1, j).TileType)))
                    {
                        flag3 = true;
                    }
                    if (Cell(i + 1, j).HasTile && !Cell(i + 1, j).HalfBlock && Cell(i + 1, j).Slope == 0 && (Cell(i + 1, j).TileType == 2 || Cell(i + 1, j).TileType == 23 || Cell(i + 1, j).TileType == 60 || Cell(i + 1, j).TileType == 109 || _settings.DecorationRules.CanGrowModTree(Cell(i + 1, j).TileType)))
                    {
                        flag4 = true;
                    }
                    if (!flag3)
                    {
                        if (num5 == 0)
                        {
                            num5 = 2;
                        }
                        if (num5 == 1)
                        {
                            num5 = 3;
                        }
                    }
                    if (!flag4)
                    {
                        if (num5 == 0)
                        {
                            num5 = 1;
                        }
                        if (num5 == 2)
                        {
                            num5 = 3;
                        }
                    }
                    if (flag3 && !flag4)
                    {
                        num5 = 2;
                    }
                    if (flag4 && !flag3)
                    {
                        num5 = 1;
                    }
                    if (num5 == 0 || num5 == 1)
                    {
                        Cell(i + 1, j - 1, true).HasTile = true;
                        Cell(i + 1, j - 1, true).TileType = 5;
                        num3 = _random.Next(3);
                        if (num3 == 0)
                        {
                            Cell(i + 1, j - 1, true).FrameX = 22;
                            Cell(i + 1, j - 1, true).FrameY = 132;
                        }
                        if (num3 == 1)
                        {
                            Cell(i + 1, j - 1, true).FrameX = 22;
                            Cell(i + 1, j - 1, true).FrameY = 154;
                        }
                        if (num3 == 2)
                        {
                            Cell(i + 1, j - 1, true).FrameX = 22;
                            Cell(i + 1, j - 1, true).FrameY = 176;
                        }
                    }
                    if (num5 == 0 || num5 == 2)
                    {
                        Cell(i - 1, j - 1, true).HasTile = true;
                        Cell(i - 1, j - 1, true).TileType = 5;
                        num3 = _random.Next(3);
                        if (num3 == 0)
                        {
                            Cell(i - 1, j - 1, true).FrameX = 44;
                            Cell(i - 1, j - 1, true).FrameY = 132;
                        }
                        if (num3 == 1)
                        {
                            Cell(i - 1, j - 1, true).FrameX = 44;
                            Cell(i - 1, j - 1, true).FrameY = 154;
                        }
                        if (num3 == 2)
                        {
                            Cell(i - 1, j - 1, true).FrameX = 44;
                            Cell(i - 1, j - 1, true).FrameY = 176;
                        }
                    }
                    num3 = _random.Next(3);
                    switch (num5)
                    {
                    case 0:
                        if (num3 == 0)
                        {
                            Cell(i, j - 1, true).FrameX = 88;
                            Cell(i, j - 1, true).FrameY = 132;
                        }
                        if (num3 == 1)
                        {
                            Cell(i, j - 1, true).FrameX = 88;
                            Cell(i, j - 1, true).FrameY = 154;
                        }
                        if (num3 == 2)
                        {
                            Cell(i, j - 1, true).FrameX = 88;
                            Cell(i, j - 1, true).FrameY = 176;
                        }
                        break;
                    case 1:
                        if (num3 == 0)
                        {
                            Cell(i, j - 1, true).FrameX = 0;
                            Cell(i, j - 1, true).FrameY = 132;
                        }
                        if (num3 == 1)
                        {
                            Cell(i, j - 1, true).FrameX = 0;
                            Cell(i, j - 1, true).FrameY = 154;
                        }
                        if (num3 == 2)
                        {
                            Cell(i, j - 1, true).FrameX = 0;
                            Cell(i, j - 1, true).FrameY = 176;
                        }
                        break;
                    case 2:
                        if (num3 == 0)
                        {
                            Cell(i, j - 1, true).FrameX = 66;
                            Cell(i, j - 1, true).FrameY = 132;
                        }
                        if (num3 == 1)
                        {
                            Cell(i, j - 1, true).FrameX = 66;
                            Cell(i, j - 1, true).FrameY = 154;
                        }
                        if (num3 == 2)
                        {
                            Cell(i, j - 1, true).FrameX = 66;
                            Cell(i, j - 1, true).FrameY = 176;
                        }
                        break;
                    }
                    if (_random.Next(13) != 0)
                    {
                        num3 = _random.Next(3);
                        if (num3 == 0)
                        {
                            Cell(i, j - num2, true).FrameX = 22;
                            Cell(i, j - num2, true).FrameY = 198;
                        }
                        if (num3 == 1)
                        {
                            Cell(i, j - num2, true).FrameX = 22;
                            Cell(i, j - num2, true).FrameY = 220;
                        }
                        if (num3 == 2)
                        {
                            Cell(i, j - num2, true).FrameX = 22;
                            Cell(i, j - num2, true).FrameY = 242;
                        }
                    }
                    else
                    {
                        num3 = _random.Next(3);
                        if (num3 == 0)
                        {
                            Cell(i, j - num2, true).FrameX = 0;
                            Cell(i, j - num2, true).FrameY = 198;
                        }
                        if (num3 == 1)
                        {
                            Cell(i, j - num2, true).FrameX = 0;
                            Cell(i, j - num2, true).FrameY = 220;
                        }
                        if (num3 == 2)
                        {
                            Cell(i, j - num2, true).FrameX = 0;
                            Cell(i, j - num2, true).FrameY = 242;
                        }
                    }
                    RangeFrame(i - 2, j - num2 - 1, i + 2, j + 1);
                    return true;
                }
            }
            return false;
        }

        private bool GrowPalmTree(int i, int y)
        {
            int num = y;
            if (!InsideDecorationRegion(i, y))
            {
                return false;
            }
            while (_settings.DecorationRules.TreeSaplings[Cell(i, num).TileType])
            {
                num++;
            }
            ref TileSnapshot tile = ref Cell(i, num);
            ref TileSnapshot tile2 = ref Cell(i, num - 1, true);
            byte color = 0;


            if (!tile.HasTile || tile.HalfBlock || tile.Slope != 0)
            {
                return false;
            }
            if (tile2.WallType != 0 || tile2.LiquidAmount != 0)
            {
                return false;
            }
            bool flag = true;
            if (tile.TileType != 53 && tile.TileType != 234 && tile.TileType != 116 && tile.TileType != 112)
            {
                flag = false;
            }
            if (!flag && !_settings.DecorationRules.CanGrowModPalmTree(tile.TileType))
            {
                return false;
            }
            if (!EmptyTileCheck(i, i, num - 2, num - 1, 20))
            {
                return false;
            }
            if (!EmptyTileCheck(i - 1, i + 1, num - 30, num - 3, 20))
            {
                return false;
            }
            int num2 = _random.Next(10, 21);
            int num3 = _random.Next(-8, 9);
            num3 *= 2;
            short num4 = 0;
            for (int j = 0; j < num2; j++)
            {
                tile = ref Cell(i, num - 1 - j, true);
                if (j == 0)
                {
                    tile.HasTile = true;
                    tile.TileType = 323;
                    tile.FrameX = 66;
                    tile.FrameY = 0;
                    tile.TileColor = color;
                    continue;
                }
                if (j == num2 - 1)
                {
                    tile.HasTile = true;
                    tile.TileType = 323;
                    tile.FrameX = (short)(22 * _random.Next(4, 7));
                    tile.FrameY = num4;
                    tile.TileColor = color;
                    continue;
                }
                if (num4 != num3)
                {
                    double num5 = (double)j / (double)num2;
                    if (!(num5 < 0.25))
                    {
                        if ((!(num5 < 0.5) || _random.Next(13) != 0) && (!(num5 < 0.7) || _random.Next(9) != 0) && num5 < 0.95)
                        {
                            _random.Next(5);
                        }
                        short num6 = (short)Math.Sign(num3);
                        num4 += (short)(num6 * 2);
                    }
                }
                tile.HasTile = true;
                tile.TileType = 323;
                tile.FrameX = (short)(22 * _random.Next(0, 3));
                tile.FrameY = num4;
                tile.TileColor = color;
            }
            RangeFrame(i - 2, num - num2 - 1, i + 2, num + 1);

            return true;
        }

        private void AddTrees(bool undergroundOnly = false)
        {
            double num = 0.1 + _random.NextDouble() * 0.35;
            double num2 = 0.1 + _random.NextDouble() * 0.35;
            int num3 = 20;
            int num4 = (int)_region._worldSurface;
            if (!undergroundOnly)
            {
                for (int i = 1; i < _settings.Width - 1; i++)
                {
                    for (int j = num3; j < num4; j++)
                    {
                        if (i < 380)
                        {
                            if (_random.NextDouble() < num && Cell(i, j).LiquidAmount == 0)
                            {
                                GrowPalmTree(i, j);
                            }
                        }
                        else if (i > _settings.Width - 380 && _random.NextDouble() < num2 && Cell(i, j).LiquidAmount == 0)
                        {
                            GrowPalmTree(i, j);
                        }
                        int num5 = 20;
                        if (_settings.Drunk)
                        {
                            num5 /= 3;
                        }
                        if (_settings.Remix)
                        {
                            num5 /= 2;
                        }
                        if (Cell(i, j).TileType == 2 && (_settings.Anniversary || _random.Next(num5) == 0))
                        {
                            if (_random.Next(2) == 0)
                            {
                                GrowTreeWithSettings(i, j, 616);
                            }
                            else
                            {
                                GrowTreeWithSettings(i, j, 596);
                            }
                        }
                        else
                        {
                            GrowTree(i, j);
                        }
                    }
                    if (_random.Next(3) == 0)
                    {
                        i++;
                    }
                    if (_random.Next(4) == 0)
                    {
                        i++;
                    }
                }
            }
            if (!_settings.Remix)
            {
                return;
            }
            num3 = (int)_region._worldSurface;
            num4 = _settings.Height - 300;
            for (int k = 1; k < _settings.Width - 1; k++)
            {
                for (int l = num3; l < num4; l++)
                {
                    int maxValue = 7;
                    if (Cell(k, l).TileType == 2 && (_settings.Anniversary || _random.Next(maxValue) == 0))
                    {
                        if (_random.Next(2) == 0)
                        {
                            GrowTreeWithSettings(k, l, 616);
                        }
                        else
                        {
                            GrowTreeWithSettings(k, l, 596);
                        }
                    }
                    else
                    {
                        GrowTree(k, l);
                    }
                }
            }
        }

        private void CheckTree(int i, int j)
        {
            int num = -1;
            int num2 = -1;
            int num3 = -1;
            int num4 = -1;
            ref TileSnapshot tile = ref Cell(i, j, true);
            int type = tile.TileType;
            tile = ref Cell(i, j);
            int frameX = tile.FrameX;
            tile = ref Cell(i, j);
            int frameY = tile.FrameY;

            {
                tile = ref Cell(i - 1, j);
                if (tile.HasTile)
                {
                    tile = ref Cell(i - 1, j);
                    num2 = tile.TileType;
                }
            }

            {
                tile = ref Cell(i + 1, j);
                if (tile.HasTile)
                {
                    tile = ref Cell(i + 1, j);
                    num3 = tile.TileType;
                }
            }

            {
                tile = ref Cell(i, j - 1);
                if (tile.HasTile)
                {
                    tile = ref Cell(i, j - 1);
                    num = tile.TileType;
                }
            }

            {
                tile = ref Cell(i, j + 1);
                if (tile.HasTile)
                {
                    tile = ref Cell(i, j + 1);
                    num4 = tile.TileType;
                }
            }

            {
                tile = ref Cell(i - 1, j - 1);
                if (tile.HasTile)
                {
                    tile = ref Cell(i - 1, j - 1);
                    _ = tile.TileType;
                }
            }

            {
                tile = ref Cell(i + 1, j - 1);
                if (tile.HasTile)
                {
                    tile = ref Cell(i + 1, j - 1);
                    _ = tile.TileType;
                }
            }

            {
                tile = ref Cell(i - 1, j + 1);
                if (tile.HasTile)
                {
                    tile = ref Cell(i - 1, j + 1);
                    _ = tile.TileType;
                }
            }

            {
                tile = ref Cell(i + 1, j + 1);
                if (tile.HasTile)
                {
                    tile = ref Cell(i + 1, j + 1);
                    _ = tile.TileType;
                }
            }
            if (num4 == 23 || num4 == 661)
            {
                num4 = 2;
            }
            if (num4 == 477)
            {
                num4 = 2;
            }
            if (num4 == 60)
            {
                num4 = 2;
            }
            if (num4 == 70)
            {
                num4 = 2;
            }
            if (num4 == 109)
            {
                num4 = 2;
            }
            if (num4 == 147)
            {
                num4 = 2;
            }
            if (num4 == 199 || num4 == 662)
            {
                num4 = 2;
            }
            if (num4 == 492)
            {
                num4 = 2;
            }
            if (_settings.DecorationRules.CanGrowModTree(num4))
            {
                num4 = 2;
            }
            if (num4 != 2 && num4 != type)
            {
                tile = ref Cell(i, j);
                if (tile.FrameX == 0)
                {
                    tile = ref Cell(i, j);
                    if (tile.FrameY <= 130)
                    {
                        goto IL_03b4;
                    }
                }
                tile = ref Cell(i, j);
                if (tile.FrameX == 22)
                {
                    tile = ref Cell(i, j);
                    if (tile.FrameY <= 130)
                    {
                        goto IL_03b4;
                    }
                }
                tile = ref Cell(i, j);
                if (tile.FrameX == 44)
                {
                    tile = ref Cell(i, j);
                    if (tile.FrameY <= 130)
                    {
                        goto IL_03b4;
                    }
                }
            }
            goto IL_03be;
            IL_03b4:
            KillDecorationTile(i, j);
            goto IL_03be;
            IL_05e9:
            if (num2 == type && num3 == type)
            {
                tile = ref Cell(i, j);
                if (tile.TileFrameNumber == 0)
                {
                    tile = ref Cell(i, j);
                    tile.FrameX = 110;
                    tile = ref Cell(i, j);
                    tile.FrameY = 66;
                }
                tile = ref Cell(i, j);
                if (tile.TileFrameNumber == 1)
                {
                    tile = ref Cell(i, j);
                    tile.FrameX = 110;
                    tile = ref Cell(i, j);
                    tile.FrameY = 88;
                }
                tile = ref Cell(i, j);
                if (tile.TileFrameNumber == 2)
                {
                    tile = ref Cell(i, j);
                    tile.FrameX = 110;
                    tile = ref Cell(i, j);
                    tile.FrameY = 110;
                }
            }
            else if (num2 == type)
            {
                tile = ref Cell(i, j);
                if (tile.TileFrameNumber == 0)
                {
                    tile = ref Cell(i, j);
                    tile.FrameX = 88;
                    tile = ref Cell(i, j);
                    tile.FrameY = 0;
                }
                tile = ref Cell(i, j);
                if (tile.TileFrameNumber == 1)
                {
                    tile = ref Cell(i, j);
                    tile.FrameX = 88;
                    tile = ref Cell(i, j);
                    tile.FrameY = 22;
                }
                tile = ref Cell(i, j);
                if (tile.TileFrameNumber == 2)
                {
                    tile = ref Cell(i, j);
                    tile.FrameX = 88;
                    tile = ref Cell(i, j);
                    tile.FrameY = 44;
                }
            }
            else if (num3 == type)
            {
                tile = ref Cell(i, j);
                if (tile.TileFrameNumber == 0)
                {
                    tile = ref Cell(i, j);
                    tile.FrameX = 66;
                    tile = ref Cell(i, j);
                    tile.FrameY = 66;
                }
                tile = ref Cell(i, j);
                if (tile.TileFrameNumber == 1)
                {
                    tile = ref Cell(i, j);
                    tile.FrameX = 66;
                    tile = ref Cell(i, j);
                    tile.FrameY = 88;
                }
                tile = ref Cell(i, j);
                if (tile.TileFrameNumber == 2)
                {
                    tile = ref Cell(i, j);
                    tile.FrameX = 66;
                    tile = ref Cell(i, j);
                    tile.FrameY = 110;
                }
            }
            else
            {
                tile = ref Cell(i, j);
                if (tile.TileFrameNumber == 0)
                {
                    tile = ref Cell(i, j);
                    tile.FrameX = 0;
                    tile = ref Cell(i, j);
                    tile.FrameY = 0;
                }
                tile = ref Cell(i, j);
                if (tile.TileFrameNumber == 1)
                {
                    tile = ref Cell(i, j);
                    tile.FrameX = 0;
                    tile = ref Cell(i, j);
                    tile.FrameY = 22;
                }
                tile = ref Cell(i, j);
                if (tile.TileFrameNumber == 2)
                {
                    tile = ref Cell(i, j);
                    tile.FrameX = 0;
                    tile = ref Cell(i, j);
                    tile.FrameY = 44;
                }
            }
            goto IL_0978;
            IL_0e29:
            tile = ref Cell(i, j);
            if (tile.FrameX == 44)
            {
                tile = ref Cell(i, j);
                if (tile.FrameY != 198)
                {
                    tile = ref Cell(i, j);
                    if (tile.FrameY != 220)
                    {
                        tile = ref Cell(i, j);
                        if (tile.FrameY != 242)
                        {
                            goto IL_0eb1;
                        }
                    }
                }
                goto IL_0e9a;
            }
            goto IL_0eb1;
            IL_0f1f:
            tile = ref Cell(i, j);
            if (tile.FrameX == 66)
            {
                tile = ref Cell(i, j);
                if (tile.FrameY != 198)
                {
                    tile = ref Cell(i, j);
                    if (tile.FrameY != 220)
                    {
                        tile = ref Cell(i, j);
                        if (tile.FrameY != 242)
                        {
                            goto IL_0fa7;
                        }
                    }
                }
                goto IL_0f90;
            }
            goto IL_0fa7;
            IL_103b:
            if (num2 == type || num3 == type)
            {
                if (num4 == type)
                {
                    if (num2 == type && num3 == type)
                    {
                        tile = ref Cell(i, j);
                        if (tile.TileFrameNumber == 0)
                        {
                            tile = ref Cell(i, j);
                            tile.FrameX = 132;
                            tile = ref Cell(i, j);
                            tile.FrameY = 132;
                        }
                        tile = ref Cell(i, j);
                        if (tile.TileFrameNumber == 1)
                        {
                            tile = ref Cell(i, j);
                            tile.FrameX = 132;
                            tile = ref Cell(i, j);
                            tile.FrameY = 154;
                        }
                        tile = ref Cell(i, j);
                        if (tile.TileFrameNumber == 2)
                        {
                            tile = ref Cell(i, j);
                            tile.FrameX = 132;
                            tile = ref Cell(i, j);
                            tile.FrameY = 176;
                        }
                    }
                    else if (num2 == type)
                    {
                        tile = ref Cell(i, j);
                        if (tile.TileFrameNumber == 0)
                        {
                            tile = ref Cell(i, j);
                            tile.FrameX = 132;
                            tile = ref Cell(i, j);
                            tile.FrameY = 0;
                        }
                        tile = ref Cell(i, j);
                        if (tile.TileFrameNumber == 1)
                        {
                            tile = ref Cell(i, j);
                            tile.FrameX = 132;
                            tile = ref Cell(i, j);
                            tile.FrameY = 22;
                        }
                        tile = ref Cell(i, j);
                        if (tile.TileFrameNumber == 2)
                        {
                            tile = ref Cell(i, j);
                            tile.FrameX = 132;
                            tile = ref Cell(i, j);
                            tile.FrameY = 44;
                        }
                    }
                    else if (num3 == type)
                    {
                        tile = ref Cell(i, j);
                        if (tile.TileFrameNumber == 0)
                        {
                            tile = ref Cell(i, j);
                            tile.FrameX = 132;
                            tile = ref Cell(i, j);
                            tile.FrameY = 66;
                        }
                        tile = ref Cell(i, j);
                        if (tile.TileFrameNumber == 1)
                        {
                            tile = ref Cell(i, j);
                            tile.FrameX = 132;
                            tile = ref Cell(i, j);
                            tile.FrameY = 88;
                        }
                        tile = ref Cell(i, j);
                        if (tile.TileFrameNumber == 2)
                        {
                            tile = ref Cell(i, j);
                            tile.FrameX = 132;
                            tile = ref Cell(i, j);
                            tile.FrameY = 110;
                        }
                    }
                }
                else if (num2 == type && num3 == type)
                {
                    tile = ref Cell(i, j);
                    if (tile.TileFrameNumber == 0)
                    {
                        tile = ref Cell(i, j);
                        tile.FrameX = 154;
                        tile = ref Cell(i, j);
                        tile.FrameY = 132;
                    }
                    tile = ref Cell(i, j);
                    if (tile.TileFrameNumber == 1)
                    {
                        tile = ref Cell(i, j);
                        tile.FrameX = 154;
                        tile = ref Cell(i, j);
                        tile.FrameY = 154;
                    }
                    tile = ref Cell(i, j);
                    if (tile.TileFrameNumber == 2)
                    {
                        tile = ref Cell(i, j);
                        tile.FrameX = 154;
                        tile = ref Cell(i, j);
                        tile.FrameY = 176;
                    }
                }
                else if (num2 == type)
                {
                    tile = ref Cell(i, j);
                    if (tile.TileFrameNumber == 0)
                    {
                        tile = ref Cell(i, j);
                        tile.FrameX = 154;
                        tile = ref Cell(i, j);
                        tile.FrameY = 0;
                    }
                    tile = ref Cell(i, j);
                    if (tile.TileFrameNumber == 1)
                    {
                        tile = ref Cell(i, j);
                        tile.FrameX = 154;
                        tile = ref Cell(i, j);
                        tile.FrameY = 22;
                    }
                    tile = ref Cell(i, j);
                    if (tile.TileFrameNumber == 2)
                    {
                        tile = ref Cell(i, j);
                        tile.FrameX = 154;
                        tile = ref Cell(i, j);
                        tile.FrameY = 44;
                    }
                }
                else if (num3 == type)
                {
                    tile = ref Cell(i, j);
                    if (tile.TileFrameNumber == 0)
                    {
                        tile = ref Cell(i, j);
                        tile.FrameX = 154;
                        tile = ref Cell(i, j);
                        tile.FrameY = 66;
                    }
                    tile = ref Cell(i, j);
                    if (tile.TileFrameNumber == 1)
                    {
                        tile = ref Cell(i, j);
                        tile.FrameX = 154;
                        tile = ref Cell(i, j);
                        tile.FrameY = 88;
                    }
                    tile = ref Cell(i, j);
                    if (tile.TileFrameNumber == 2)
                    {
                        tile = ref Cell(i, j);
                        tile.FrameX = 154;
                        tile = ref Cell(i, j);
                        tile.FrameY = 110;
                    }
                }
            }
            else
            {
                tile = ref Cell(i, j);
                if (tile.TileFrameNumber == 0)
                {
                    tile = ref Cell(i, j);
                    tile.FrameX = 110;
                    tile = ref Cell(i, j);
                    tile.FrameY = 0;
                }
                tile = ref Cell(i, j);
                if (tile.TileFrameNumber == 1)
                {
                    tile = ref Cell(i, j);
                    tile.FrameX = 110;
                    tile = ref Cell(i, j);
                    tile.FrameY = 22;
                }
                tile = ref Cell(i, j);
                if (tile.TileFrameNumber == 2)
                {
                    tile = ref Cell(i, j);
                    tile.FrameX = 110;
                    tile = ref Cell(i, j);
                    tile.FrameY = 44;
                }
            }
            goto IL_16e6;
            IL_0f90:
            if (num2 != type)
            {
                KillDecorationTile(i, j);
            }
            goto IL_16e6;
            IL_0fa7:
            if (num4 == -1 || num4 == 23)
            {
                KillDecorationTile(i, j);
            }
            else if (num != type)
            {
                tile = ref Cell(i, j);
                if (tile.FrameY < 198)
                {
                    tile = ref Cell(i, j);
                    if (tile.FrameX != 22)
                    {
                        tile = ref Cell(i, j);
                        if (tile.FrameX != 44)
                        {
                            goto IL_103b;
                        }
                    }
                    tile = ref Cell(i, j);
                    if (tile.FrameY < 132)
                    {
                        goto IL_103b;
                    }
                }
            }
            goto IL_16e6;
            IL_0978:
            tile = ref Cell(i, j);
            if (tile.FrameY >= 132)
            {
                tile = ref Cell(i, j);
                if (tile.FrameY <= 176)
                {
                    tile = ref Cell(i, j);
                    if (tile.FrameX != 0)
                    {
                        tile = ref Cell(i, j);
                        if (tile.FrameX != 66)
                        {
                            tile = ref Cell(i, j);
                            if (tile.FrameX != 88)
                            {
                                goto IL_0dbd;
                            }
                        }
                    }
                    if (num4 != 2)
                    {
                        KillDecorationTile(i, j);
                    }
                    if (num2 != type && num3 != type)
                    {
                        tile = ref Cell(i, j);
                        if (tile.TileFrameNumber == 0)
                        {
                            tile = ref Cell(i, j);
                            tile.FrameX = 0;
                            tile = ref Cell(i, j);
                            tile.FrameY = 0;
                        }
                        tile = ref Cell(i, j);
                        if (tile.TileFrameNumber == 1)
                        {
                            tile = ref Cell(i, j);
                            tile.FrameX = 0;
                            tile = ref Cell(i, j);
                            tile.FrameY = 22;
                        }
                        tile = ref Cell(i, j);
                        if (tile.TileFrameNumber == 2)
                        {
                            tile = ref Cell(i, j);
                            tile.FrameX = 0;
                            tile = ref Cell(i, j);
                            tile.FrameY = 44;
                        }
                    }
                    else if (num2 != type)
                    {
                        tile = ref Cell(i, j);
                        if (tile.TileFrameNumber == 0)
                        {
                            tile = ref Cell(i, j);
                            tile.FrameX = 0;
                            tile = ref Cell(i, j);
                            tile.FrameY = 132;
                        }
                        tile = ref Cell(i, j);
                        if (tile.TileFrameNumber == 1)
                        {
                            tile = ref Cell(i, j);
                            tile.FrameX = 0;
                            tile = ref Cell(i, j);
                            tile.FrameY = 154;
                        }
                        tile = ref Cell(i, j);
                        if (tile.TileFrameNumber == 2)
                        {
                            tile = ref Cell(i, j);
                            tile.FrameX = 0;
                            tile = ref Cell(i, j);
                            tile.FrameY = 176;
                        }
                    }
                    else if (num3 != type)
                    {
                        tile = ref Cell(i, j);
                        if (tile.TileFrameNumber == 0)
                        {
                            tile = ref Cell(i, j);
                            tile.FrameX = 66;
                            tile = ref Cell(i, j);
                            tile.FrameY = 132;
                        }
                        tile = ref Cell(i, j);
                        if (tile.TileFrameNumber == 1)
                        {
                            tile = ref Cell(i, j);
                            tile.FrameX = 66;
                            tile = ref Cell(i, j);
                            tile.FrameY = 154;
                        }
                        tile = ref Cell(i, j);
                        if (tile.TileFrameNumber == 2)
                        {
                            tile = ref Cell(i, j);
                            tile.FrameX = 66;
                            tile = ref Cell(i, j);
                            tile.FrameY = 176;
                        }
                    }
                    else
                    {
                        tile = ref Cell(i, j);
                        if (tile.TileFrameNumber == 0)
                        {
                            tile = ref Cell(i, j);
                            tile.FrameX = 88;
                            tile = ref Cell(i, j);
                            tile.FrameY = 132;
                        }
                        tile = ref Cell(i, j);
                        if (tile.TileFrameNumber == 1)
                        {
                            tile = ref Cell(i, j);
                            tile.FrameX = 88;
                            tile = ref Cell(i, j);
                            tile.FrameY = 154;
                        }
                        tile = ref Cell(i, j);
                        if (tile.TileFrameNumber == 2)
                        {
                            tile = ref Cell(i, j);
                            tile.FrameX = 88;
                            tile = ref Cell(i, j);
                            tile.FrameY = 176;
                        }
                    }
                }
            }
            goto IL_0dbd;
            IL_0dbd:
            tile = ref Cell(i, j);
            if (tile.FrameX != 66)
            {
                goto IL_0e29;
            }
            tile = ref Cell(i, j);
            if (tile.FrameY != 0)
            {
                tile = ref Cell(i, j);
                if (tile.FrameY != 22)
                {
                    tile = ref Cell(i, j);
                    if (tile.FrameY != 44)
                    {
                        goto IL_0e29;
                    }
                }
            }
            goto IL_0e9a;
            IL_0e9a:
            if (num3 != type)
            {
                KillDecorationTile(i, j);
            }
            goto IL_16e6;
            IL_16e6:
            tile = ref Cell(i, j);
            if (tile.FrameX != frameX)
            {
                tile = ref Cell(i, j);
                if (tile.FrameY != frameY && frameX >= 0 && frameY >= 0)
                {
                    FrameDecorationTile(i - 1, j);
                    FrameDecorationTile(i + 1, j);
                    FrameDecorationTile(i, j - 1);
                    FrameDecorationTile(i, j + 1);
                }
            }
            return;
            IL_0eb1:
            tile = ref Cell(i, j);
            if (tile.FrameX != 88)
            {
                goto IL_0f1f;
            }
            tile = ref Cell(i, j);
            if (tile.FrameY != 66)
            {
                tile = ref Cell(i, j);
                if (tile.FrameY != 88)
                {
                    tile = ref Cell(i, j);
                    if (tile.FrameY != 110)
                    {
                        goto IL_0f1f;
                    }
                }
            }
            goto IL_0f90;
            IL_03be:
            tile = ref Cell(i, j);
            if (tile.FrameX >= 22)
            {
                tile = ref Cell(i, j);
                if (tile.FrameX <= 44)
                {
                    tile = ref Cell(i, j);
                    if (tile.FrameY >= 132)
                    {
                        tile = ref Cell(i, j);
                        if (tile.FrameY <= 176)
                        {
                            if (num4 != 2)
                            {
                                KillDecorationTile(i, j);
                            }
                            else
                            {
                                tile = ref Cell(i, j);
                                if (tile.FrameX != 22 || num2 != type)
                                {
                                    tile = ref Cell(i, j);
                                    if (tile.FrameX != 44 || num3 != type)
                                    {
                                        KillDecorationTile(i, j);
                                    }
                                }
                            }
                            goto IL_0978;
                        }
                    }
                }
            }
            tile = ref Cell(i, j);
            if (tile.FrameX == 88)
            {
                tile = ref Cell(i, j);
                if (tile.FrameY >= 0)
                {
                    tile = ref Cell(i, j);
                    if (tile.FrameY <= 44)
                    {
                        goto IL_05e9;
                    }
                }
            }
            tile = ref Cell(i, j);
            if (tile.FrameX == 66)
            {
                tile = ref Cell(i, j);
                if (tile.FrameY >= 66)
                {
                    tile = ref Cell(i, j);
                    if (tile.FrameY <= 130)
                    {
                        goto IL_05e9;
                    }
                }
            }
            tile = ref Cell(i, j);
            if (tile.FrameX == 110)
            {
                tile = ref Cell(i, j);
                if (tile.FrameY >= 66)
                {
                    tile = ref Cell(i, j);
                    if (tile.FrameY <= 110)
                    {
                        goto IL_05e9;
                    }
                }
            }
            tile = ref Cell(i, j);
            if (tile.FrameX == 132)
            {
                tile = ref Cell(i, j);
                if (tile.FrameY >= 0)
                {
                    tile = ref Cell(i, j);
                    if (tile.FrameY <= 176)
                    {
                        goto IL_05e9;
                    }
                }
            }
            goto IL_0978;
        }

        private void CheckTreeWithSettings(int x, int y, ushort treeType)
        {
            int num = -1;
            int num2 = -1;
            int num3 = -1;
            int num4 = -1;
            ref TileSnapshot tile = ref Cell(x, y, true);
            int type = tile.TileType;
            int frameX = tile.FrameX;
            int frameY = tile.FrameY;
            if (Cell(x - 1, y).HasTile)
            {
                num2 = Cell(x - 1, y).TileType;
            }
            if (Cell(x + 1, y).HasTile)
            {
                num3 = Cell(x + 1, y).TileType;
            }
            if (Cell(x, y - 1).HasTile)
            {
                num = Cell(x, y - 1).TileType;
            }
            if (Cell(x, y + 1).HasTile)
            {
                num4 = Cell(x, y + 1).TileType;
            }
            bool flag = num4 >= 0 && _settings.DecorationRules.ConvertibleGrass[num4];
            bool flag2 = num3 == type;
            bool flag3 = num2 == type;
            if (!flag && num4 != type && ((tile.FrameX == 0 && tile.FrameY <= 130) || (tile.FrameX == 22 && tile.FrameY <= 130) || (tile.FrameX == 44 && tile.FrameY <= 130)))
            {
                KillDecorationTile(x, y);
            }
            if (tile.FrameX >= 22 && tile.FrameX <= 44 && tile.FrameY >= 132 && tile.FrameY <= 176)
            {
                if (!flag)
                {
                    KillDecorationTile(x, y);
                }
                else if (!(tile.FrameX == 22 && flag3) && !(tile.FrameX == 44 && flag2))
                {
                    KillDecorationTile(x, y);
                }
            }
            else if ((tile.FrameX == 88 && tile.FrameY >= 0 && tile.FrameY <= 44) || (tile.FrameX == 66 && tile.FrameY >= 66 && tile.FrameY <= 130) || (tile.FrameX == 110 && tile.FrameY >= 66 && tile.FrameY <= 110) || (tile.FrameX == 132 && tile.FrameY >= 0 && tile.FrameY <= 176))
            {
                if (flag3 && flag2)
                {
                    if (tile.TileFrameNumber == 0)
                    {
                        tile.FrameX = 110;
                        tile.FrameY = 66;
                    }
                    if (tile.TileFrameNumber == 1)
                    {
                        tile.FrameX = 110;
                        tile.FrameY = 88;
                    }
                    if (tile.TileFrameNumber == 2)
                    {
                        tile.FrameX = 110;
                        tile.FrameY = 110;
                    }
                }
                else if (flag3)
                {
                    if (tile.TileFrameNumber == 0)
                    {
                        tile.FrameX = 88;
                        tile.FrameY = 0;
                    }
                    if (tile.TileFrameNumber == 1)
                    {
                        tile.FrameX = 88;
                        tile.FrameY = 22;
                    }
                    if (tile.TileFrameNumber == 2)
                    {
                        tile.FrameX = 88;
                        tile.FrameY = 44;
                    }
                }
                else if (flag2)
                {
                    if (tile.TileFrameNumber == 0)
                    {
                        tile.FrameX = 66;
                        tile.FrameY = 66;
                    }
                    if (tile.TileFrameNumber == 1)
                    {
                        tile.FrameX = 66;
                        tile.FrameY = 88;
                    }
                    if (tile.TileFrameNumber == 2)
                    {
                        tile.FrameX = 66;
                        tile.FrameY = 110;
                    }
                }
                else
                {
                    if (tile.TileFrameNumber == 0)
                    {
                        tile.FrameX = 0;
                        tile.FrameY = 0;
                    }
                    if (tile.TileFrameNumber == 1)
                    {
                        tile.FrameX = 0;
                        tile.FrameY = 22;
                    }
                    if (tile.TileFrameNumber == 2)
                    {
                        tile.FrameX = 0;
                        tile.FrameY = 44;
                    }
                }
            }
            if (tile.FrameY >= 132 && tile.FrameY <= 176 && (tile.FrameX == 0 || tile.FrameX == 66 || tile.FrameX == 88))
            {
                if (!flag)
                {
                    KillDecorationTile(x, y);
                }
                if (!flag3 && !flag2)
                {
                    if (tile.TileFrameNumber == 0)
                    {
                        tile.FrameX = 0;
                        tile.FrameY = 0;
                    }
                    if (tile.TileFrameNumber == 1)
                    {
                        tile.FrameX = 0;
                        tile.FrameY = 22;
                    }
                    if (tile.TileFrameNumber == 2)
                    {
                        tile.FrameX = 0;
                        tile.FrameY = 44;
                    }
                }
                else if (!flag3)
                {
                    if (tile.TileFrameNumber == 0)
                    {
                        tile.FrameX = 0;
                        tile.FrameY = 132;
                    }
                    if (tile.TileFrameNumber == 1)
                    {
                        tile.FrameX = 0;
                        tile.FrameY = 154;
                    }
                    if (tile.TileFrameNumber == 2)
                    {
                        tile.FrameX = 0;
                        tile.FrameY = 176;
                    }
                }
                else if (!flag2)
                {
                    if (tile.TileFrameNumber == 0)
                    {
                        tile.FrameX = 66;
                        tile.FrameY = 132;
                    }
                    if (tile.TileFrameNumber == 1)
                    {
                        tile.FrameX = 66;
                        tile.FrameY = 154;
                    }
                    if (tile.TileFrameNumber == 2)
                    {
                        tile.FrameX = 66;
                        tile.FrameY = 176;
                    }
                }
                else
                {
                    if (tile.TileFrameNumber == 0)
                    {
                        tile.FrameX = 88;
                        tile.FrameY = 132;
                    }
                    if (tile.TileFrameNumber == 1)
                    {
                        tile.FrameX = 88;
                        tile.FrameY = 154;
                    }
                    if (tile.TileFrameNumber == 2)
                    {
                        tile.FrameX = 88;
                        tile.FrameY = 176;
                    }
                }
            }
            if ((tile.FrameX == 66 && (tile.FrameY == 0 || tile.FrameY == 22 || tile.FrameY == 44)) || (tile.FrameX == 44 && (tile.FrameY == 198 || tile.FrameY == 220 || tile.FrameY == 242)))
            {
                if (!flag2)
                {
                    KillDecorationTile(x, y);
                }
            }
            else if ((tile.FrameX == 88 && (tile.FrameY == 66 || tile.FrameY == 88 || tile.FrameY == 110)) || (tile.FrameX == 66 && (tile.FrameY == 198 || tile.FrameY == 220 || tile.FrameY == 242)))
            {
                if (!flag3)
                {
                    KillDecorationTile(x, y);
                }
            }
            else if (num4 == -1)
            {
                KillDecorationTile(x, y);
            }
            else if (num != type && tile.FrameY < 198 && ((tile.FrameX != 22 && tile.FrameX != 44) || tile.FrameY < 132))
            {
                if (flag3 || flag2)
                {
                    if (num4 == type)
                    {
                        if (flag3 && flag2)
                        {
                            if (tile.TileFrameNumber == 0)
                            {
                                tile.FrameX = 132;
                                tile.FrameY = 132;
                            }
                            if (tile.TileFrameNumber == 1)
                            {
                                tile.FrameX = 132;
                                tile.FrameY = 154;
                            }
                            if (tile.TileFrameNumber == 2)
                            {
                                tile.FrameX = 132;
                                tile.FrameY = 176;
                            }
                        }
                        else if (flag3)
                        {
                            if (tile.TileFrameNumber == 0)
                            {
                                tile.FrameX = 132;
                                tile.FrameY = 0;
                            }
                            if (tile.TileFrameNumber == 1)
                            {
                                tile.FrameX = 132;
                                tile.FrameY = 22;
                            }
                            if (tile.TileFrameNumber == 2)
                            {
                                tile.FrameX = 132;
                                tile.FrameY = 44;
                            }
                        }
                        else if (flag2)
                        {
                            if (tile.TileFrameNumber == 0)
                            {
                                tile.FrameX = 132;
                                tile.FrameY = 66;
                            }
                            if (tile.TileFrameNumber == 1)
                            {
                                tile.FrameX = 132;
                                tile.FrameY = 88;
                            }
                            if (tile.TileFrameNumber == 2)
                            {
                                tile.FrameX = 132;
                                tile.FrameY = 110;
                            }
                        }
                    }
                    else if (flag3 && flag2)
                    {
                        if (tile.TileFrameNumber == 0)
                        {
                            tile.FrameX = 154;
                            tile.FrameY = 132;
                        }
                        if (tile.TileFrameNumber == 1)
                        {
                            tile.FrameX = 154;
                            tile.FrameY = 154;
                        }
                        if (tile.TileFrameNumber == 2)
                        {
                            tile.FrameX = 154;
                            tile.FrameY = 176;
                        }
                    }
                    else if (flag3)
                    {
                        if (tile.TileFrameNumber == 0)
                        {
                            tile.FrameX = 154;
                            tile.FrameY = 0;
                        }
                        if (tile.TileFrameNumber == 1)
                        {
                            tile.FrameX = 154;
                            tile.FrameY = 22;
                        }
                        if (tile.TileFrameNumber == 2)
                        {
                            tile.FrameX = 154;
                            tile.FrameY = 44;
                        }
                    }
                    else if (flag2)
                    {
                        if (tile.TileFrameNumber == 0)
                        {
                            tile.FrameX = 154;
                            tile.FrameY = 66;
                        }
                        if (tile.TileFrameNumber == 1)
                        {
                            tile.FrameX = 154;
                            tile.FrameY = 88;
                        }
                        if (tile.TileFrameNumber == 2)
                        {
                            tile.FrameX = 154;
                            tile.FrameY = 110;
                        }
                    }
                }
                else
                {
                    if (tile.TileFrameNumber == 0)
                    {
                        tile.FrameX = 110;
                        tile.FrameY = 0;
                    }
                    if (tile.TileFrameNumber == 1)
                    {
                        tile.FrameX = 110;
                        tile.FrameY = 22;
                    }
                    if (tile.TileFrameNumber == 2)
                    {
                        tile.FrameX = 110;
                        tile.FrameY = 44;
                    }
                }
            }
            if (tile.FrameX != frameX && tile.FrameY != frameY && frameX >= 0 && frameY >= 0)
            {
                FrameDecorationTile(x - 1, y);
                FrameDecorationTile(x + 1, y);
                FrameDecorationTile(x, y - 1);
                FrameDecorationTile(x, y + 1);
            }
        }

        private void CheckPalmTree(int i, int j)
        {
            int num = -1;
            int num2 = -1;
            int type = Cell(i, j).TileType;
            int frameX = Cell(i, j).FrameX;
            int frameY = Cell(i, j).FrameY;
            if (Cell(i, j - 1).HasTile)
            {
                num = Cell(i, j - 1).TileType;
            }
            if (Cell(i, j + 1).HasTile)
            {
                num2 = Cell(i, j + 1).TileType;
            }
            if (num2 == 53)
            {
                num2 = 53;
            }
            if (num2 == 234)
            {
                num2 = 53;
            }
            if (num2 == 116)
            {
                num2 = 53;
            }
            if (num2 == 112)
            {
                num2 = 53;
            }
            if (_settings.DecorationRules.CanGrowModPalmTree(num2))
            {
                num2 = 53;
            }
            if (num2 != 53 && num2 != type)
            {
                KillDecorationTile(i, j);
            }
            if ((Cell(i, j).FrameX == 66 || Cell(i, j).FrameX == 220) && num2 != 53)
            {
                KillDecorationTile(i, j);
            }
            if (num != type && Cell(i, j).FrameX <= 44)
            {
                Cell(i, j, true).FrameX = (short)(_random.Next(7, 10) * 22);
            }
            else if (num != type && Cell(i, j).FrameX == 66)
            {
                Cell(i, j, true).FrameX = 220;
            }
            if (Cell(i, j).FrameX != frameX && Cell(i, j).FrameY != frameY && frameX >= 0 && frameY >= 0)
            {
                FrameDecorationTile(i - 1, j);
                FrameDecorationTile(i + 1, j);
                FrameDecorationTile(i, j - 1);
                FrameDecorationTile(i, j + 1);
            }
        }

        private void GeneratePlantingTrees()
        {
            if (!_settings.Drunk && !_settings.Anniversary)
            {
                for (int i = 0; (double)i < (double)_settings.Width * 0.003; i++)
                {
                    int num = _random.Next(50, _settings.Width - 50);
                    int num2 = _random.Next(25, 50);
                    for (int j = num - num2; j < num + num2; j++)
                    {
                        for (int k = 20; (double)k < _region._worldSurface; k++)
                        {
                            GrowEpicTree(j, k);
                        }
                    }
                }
            }
            AddTrees();
        }

        private bool InsideDecorationRegion(int x, int y, int margin = 0) => x >= margin && x < _settings.Width - margin && y >= margin && y < _settings.Height - margin;


        private void RangeFrame(int left, int top, int right, int bottom)
        {
            for (int x = left - 1; x <= right + 1; x++)
            for (int y = top - 1; y <= bottom + 1; y++)
            {
                if (!InsideDecorationRegion(x, y, 1)) continue;
                FrameDecorationTile(x, y);
                TileSnapshot wall = Cell(x, y);
                if (wall.WallType == 0) continue;
                int mask = (Cell(x, y - 1).WallType != 0 ? 1 : 0) | (Cell(x - 1, y).WallType != 0 ? 2 : 0) | (Cell(x + 1, y).WallType != 0 ? 4 : 0) | (Cell(x, y + 1).WallType != 0 ? 8 : 0);
                ushort frame = JungleField.DesertWallFrame(mask, x, y, wall.WallFrameBits & 3);
                if (wall.WallFrameBits != frame) Cell(x, y, true).WallFrameBits = frame;
            }
        }

        private void FrameDecorationTile(int x, int y, bool reset = false)
        {
            if (InsideDecorationRegion(x, y, 6))
            {
                TileSnapshot before = Cell(x, y);
                FrameDecorationMaterial(x, y, reset);
                if (_version < ChunkGenerator.RegionalVinesVersion && before.HasTile && before.TileType == 178) FrameDecorationGem(x, y);
                else if (before.HasTile && before.TileType == 443) FrameDecorationGeyser(x, y);
                else if (_latePassSolid == null && before.HasTile && before.TileType == 165 && !_checkingDecoration) CheckTight(x, y);
                else if (before.HasTile && before.TileType is 5 or 72) CheckTree(x, y);
                else if (before.HasTile && before.TileType is 616 or 596) CheckTreeWithSettings(x, y, before.TileType);
                else if (_version == ChunkGenerator.RegionalStalacVersion && before.HasTile && before.TileType is >= 583 and <= 589) FrameFinalTree(x, y, before.TileType);
                else if (_version == ChunkGenerator.RegionalRemoveBrokenTrapsVersion && before.HasTile && _settings.StructureRules.IsBoulder(before.TileType)) FrameBrokenTrapBoulder(x, y);
                else if (before.HasTile && before.TileType == 323) CheckPalmTree(x, y);
                if (_version >= ChunkGenerator.RegionalWaterPlantsVersion && before.HasTile) FrameFinalWaterPlant(x, y);
            }
        }

        private void KillDecorationTile(int x, int y)
        {
            if (Cell(x, y).HasTile)
            {
                ref TileSnapshot tile = ref Cell(x, y, true);
                // 蜘蛛墙上的蛛网在建图禁止掉落时仍会执行掉落判定。
                if (_version == ChunkGenerator.RegionalSettleLiquidsAgainVersion && tile.TileType == 51 && tile.WallType == 62) _random.Next(4);
                // RangeFrame 折断宝石树时，母本即使在专服也会为粒子抽取随机数。
                if (_version == ChunkGenerator.RegionalStalacVersion && tile.TileType is >= 583 and <= 589)
                    for (int dust = 0; dust < 10; dust++) _random.Next(10);
                tile.HasTile = tile.HalfBlock = tile.Inactive = tile.InvisibleBlock = tile.FullbrightBlock = false;
                tile.TileType = tile.TileFrameNumber = tile.TileColor = 0;
                tile.FrameX = tile.FrameY = -1;
                FrameDecorationSquare(x, y);
            }
        }
    }
}
