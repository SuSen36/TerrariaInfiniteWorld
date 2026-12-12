using System.Drawing;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void GenerateWaterPlants()
        {
            PrepareCoastalFraming();
            int end = _settings.Remix ? _settings.Height - 200 : _region._worldSurface;
            FinalPassIndex index = _region._finalPassIndex!;
            for (int x = 20; x < _settings.Width - 20; x++)
            {
                int cursor = 1;
                foreach (int y in index.Rows(FinalMask.Water, x, 1, end))
                {
                    for (; cursor < y; cursor++) _random.Next(5);
                    cursor = y + 1;
                    if (_random.Next(5) != 0 || Cell(x, y).LiquidAmount == 0) continue;
                    if (!Cell(x, y).HasTile)
                    {
                        if (_random.Next(2) == 0) PlaceLilyPad(x, y);
                        else
                        {
                            Point stem = PlaceCatTail(x, y);
                            if (InsideDecorationRegion(stem.X, stem.Y))
                            {
                                int growth = _random.Next(14);
                                for (int k = 0; k < growth; k++) GrowCatTail(stem.X, stem.Y);
                                FrameDecorationSquare(stem.X, stem.Y);
                            }
                        }
                    }
                    if ((!Cell(x, y).HasTile || Cell(x, y).TileType is 61 or 74) && PlaceBamboo(x, y))
                    {
                        int height = _random.Next(10, 20);
                        for (int k = 0; k < height; k++)
                            if (!PlaceBamboo(x, y - k)) break;
                    }
                }
                for (; cursor < end; cursor++) _random.Next(5);
                int done = _settings.Height - 199;
                foreach (int seed in index.Rows(FinalMask.Seaweed, x, _region._worldSurface + 1, done, true))
                {
                    if (seed >= done) continue;
                    int y = seed;
                    do
                    {
                        ushort type = Cell(x, y).TileType;
                        if (type == 53 && _random.Next(3) != 0 || type == 549) GrowCheckSeaweed(x, y);
                        done = y--;
                    } while (y > _region._worldSurface && Cell(x, y).TileType == 549);
                }
            }
        }


        private void FrameFinalWaterPlant(int x, int y)
        {
            TileSnapshot tile = Cell(x, y);
            if (tile.HasTile)
            {
                switch (tile.TileType)
                {
                    case 518: CheckLilyPad(x, y); break;
                    case 519: CheckCatTail(x, y); break;
                    case 549: CheckUnderwaterPlant(549, x, y); break;
                    case 571: CheckBamboo(x, y); break;
                }
            }
        }

        private int GetWaterDepth(int x, int y)
        {
            int num = y;
            while (!CoastalSolid(x, num))
            {
                num++;
                if (num > _settings.Height - 1)
                {
                    return 0;
                }
            }
            num--;
            int num2 = num;
            while (Cell(x, num2).LiquidAmount > 0 && !CoastalSolid(x, num2))
            {
                num2--;
            }
            return num - num2;
        }

        private int CountGrowingPlantTiles(int x, int y, int range, int type)
        {
            int num = 0;
            for (int i = x - range; i <= x + range; i++)
            {
                for (int j = y - range * 3; j <= y + range * 3; j++)
                {
                    if (Cell(i, j).HasTile && Cell(i, j).TileType == type)
                    {
                        num++;
                    }
                }
            }
            return num;
        }

        private bool PlaceBamboo(int x, int y)
        {
            int num = 2;
            int num2 = 5;
            int num3 = _random.Next(1, 21);
            if (Cell(x, y).WallType > 0 && (double)y <= _region._worldSurface)
            {
                return false;
            }
            if (Cell(x, y).HasTile && Cell(x, y).TileType == 314)
            {
                return false;
            }
            if (Cell(x, y + 1).TileType == 571 || Cell(x, y + 1).TileType == 60)
            {
                int waterDepth = GetWaterDepth(x, y);
                if (waterDepth < num || waterDepth > num2)
                {
                    return false;
                }
                int num4 = CountGrowingPlantTiles(x, y, 5, 571);
                int i = 1;
                if (Cell(x, y + 1).TileType == 571)
                {
                    for (; !CoastalSolid(x, y + i); i++)
                    {
                    }
                    if (i + num4 / _random.Next(1, 21) > num3)
                    {
                        return false;
                    }
                }
                else
                {
                    num4 += 25;
                }
                num4 += i * 2;
                if (num4 > _random.Next(40, 61))
                {
                    return false;
                }
                Cell(x, y, true).HasTile = true;
                Cell(x, y, true).TileType = 571;
                Cell(x, y, true).FrameX = 0;
                Cell(x, y, true).FrameY = 0;
                Cell(x, y, true).Slope = 0;
                Cell(x, y, true).HalfBlock = false;
                FrameDecorationSquare(x, y);
                return true;
            }
            return false;
        }

        private void CheckBamboo(int x, int y)
        {
            if (!Cell(x, y + 1).HasTile || (Cell(x, y + 1).TileType != 60 && Cell(x, y + 1).TileType != 571))
            {
                KillDecorationTile(x, y);
                FrameDecorationSquare(x, y);
                return;
            }
            bool num = Cell(x, y - 1).HasTile && Cell(x, y - 1).TileType == 571;
            bool flag = Cell(x, y + 1).HasTile && Cell(x, y + 1).TileType == 571;
            int num2 = Cell(x, y).FrameX / 18;
            Cell(x, y, true).FrameY = 0;
            if (num)
            {
                if (flag)
                {
                    if (num2 < 5 || num2 > 14)
                    {
                        Cell(x, y, true).FrameX = (short)(_random.Next(5, 15) * 18);
                    }
                }
                else if (num2 < 1 || num2 > 4)
                {
                    Cell(x, y, true).FrameX = (short)(_random.Next(1, 5) * 18);
                }
            }
            else if (flag)
            {
                if (num2 < 15 || num2 > 19)
                {
                    Cell(x, y, true).FrameX = (short)(_random.Next(15, 20) * 18);
                }
            }
            else if (num2 != 0)
            {
                Cell(x, y, true).FrameX = 0;
            }
        }

        private void PlaceUnderwaterPlant(ushort type, int x, int y)
        {
            if (CanUnderwaterPlantGrowHere(type, x, y, ignoreSelf: false))
            {
                Cell(x, y + 1, true).Slope = 0;
                Cell(x, y + 1, true).HalfBlock = false;
                Cell(x, y, true).HasTile = true;
                Cell(x, y, true).TileType = type;
                Cell(x, y, true).FrameX = 0;
                Cell(x, y, true).FrameY = 0;
                Cell(x, y, true).Slope = 0;
                Cell(x, y, true).HalfBlock = false;
                FrameDecorationSquare(x, y);
            }
        }

        private bool CanUnderwaterPlantGrowHere(ushort type, int x, int y, bool ignoreSelf)
        {
            if (!InsideDecorationRegion(x, y, 50))
            {
                return false;
            }
            if (!ignoreSelf && Cell(x, y).HasTile)
            {
                return false;
            }
            for (int i = 0; i < 3; i++)
            {
                if (Cell(x, y - i).LiquidAmount == 0 || Cell(x, y - i).LiquidType is (ushort)LiquidID.Lava or (ushort)LiquidID.Honey or (ushort)LiquidID.Shimmer)
                {
                    return false;
                }
            }
            if (!(Cell(x, y + 1).HasTile && !Cell(x, y + 1).Inactive))
            {
                return false;
            }
            if (!_settings.DecorationRules.Sand[Cell(x, y + 1).TileType] && type != Cell(x, y + 1).TileType)
            {
                return false;
            }
            ushort wall = Cell(x, y).WallType;
            if (wall != 0 && (uint)(wall - 63) > 6u && (uint)(wall - 80) > 1u)
            {
                return false;
            }
            return true;
        }

        private void CheckUnderwaterPlant(ushort type, int x, int y)
        {
            if (!CanUnderwaterPlantGrowHere(type, x, y, ignoreSelf: true))
            {
                KillDecorationTile(x, y);
                FrameDecorationSquare(x, y);
                return;
            }
            bool num = Cell(x, y - 1).HasTile && Cell(x, y - 1).TileType == type;
            bool flag = Cell(x, y + 1).HasTile && Cell(x, y + 1).TileType == type;
            int num2 = Cell(x, y).FrameX / 18;
            Cell(x, y, true).FrameY = 0;
            if (num)
            {
                if (1 > num2 || num2 > 7)
                {
                    Cell(x, y, true).FrameX = (short)(_random.Next(1, 8) * 18);
                }
            }
            else if (flag)
            {
                if (7 > num2 || num2 > 12)
                {
                    Cell(x, y, true).FrameX = (short)(_random.Next(7, 13) * 18);
                }
            }
            else if (num2 != 0)
            {
                Cell(x, y, true).FrameX = 0;
            }
        }

        private void CheckCatTail(int x, int j)
        {
            int num = j;
            bool flag = false;
            int num2 = num;
            while ((!Cell(x, num2).HasTile || !LateSolid(Cell(x, num2).TileType) || _settings.DecorationRules.SolidTops[Cell(x, num2).TileType]) && num2 < _settings.Height - 50)
            {
                if (Cell(x, num2).HasTile && Cell(x, num2).TileType != 519)
                {
                    flag = true;
                }
                if (!Cell(x, num2).HasTile)
                {
                    break;
                }
                num2++;
            }
            num = num2 - 1;
            while (Cell(x, num).LiquidAmount > 0 && num > 50)
            {
                if ((Cell(x, num).HasTile && Cell(x, num).TileType != 519) || Cell(x, num).LiquidType is (ushort)LiquidID.Lava or (ushort)LiquidID.Honey or (ushort)LiquidID.Shimmer)
                {
                    flag = true;
                }
                num--;
            }
            num++;
            int num3 = num;
            int num4 = 8;
            if (num2 - num3 > num4)
            {
                flag = true;
            }
            int type = Cell(x, num2).TileType;
            int num5 = -1;
            switch (type)
            {
            case 2:
            case 477:
                num5 = 0;
                break;
            case 53:
                num5 = 18;
                break;
            case 199:
            case 234:
            case 662:
                num5 = 54;
                break;
            case 23:
            case 112:
            case 661:
                num5 = 72;
                break;
            case 70:
                num5 = 90;
                break;
            }
            if (!(Cell(x, num2).HasTile && !Cell(x, num2).Inactive))
            {
                flag = true;
            }
            if (num5 < 0)
            {
                flag = true;
            }
            num = num2 - 1;
            if (!Cell(x, num).HasTile)
            {
                for (int num6 = num; num6 >= num3; num6--)
                {
                    if (Cell(x, num6).HasTile && Cell(x, num6).TileType == 519)
                    {
                        num = num6;
                        break;
                    }
                }
            }
            while (Cell(x, num).HasTile && Cell(x, num).TileType == 519)
            {
                num--;
            }
            num++;
            if (Cell(x, num2 - 1).LiquidAmount < 127 && _random.Next(4) == 0)
            {
                flag = true;
            }
            if (Cell(x, num).FrameX >= 180 && Cell(x, num).LiquidAmount > 127 && _random.Next(4) == 0)
            {
                flag = true;
            }
            if (Cell(x, num).FrameX > 18)
            {
                if (Cell(x, num2 - 1).FrameX < 36 || Cell(x, num2 - 1).FrameX > 72)
                {
                    flag = true;
                }
                else if (Cell(x, num).FrameX < 90)
                {
                    flag = true;
                }
                else if (Cell(x, num).FrameX >= 108 && Cell(x, num).FrameX <= 162)
                {
                    Cell(x, num, true).FrameX = 90;
                }
            }
            if (num2 > num + 4 && Cell(x, num + 4).LiquidAmount == 0 && Cell(x, num + 3).TileType == 519)
            {
                flag = true;
            }
            if (flag)
            {
                int num7 = num3;
                if (num < num3)
                {
                    num7 = num;
                }
                num7 -= 4;
                for (int i = num7; i <= num2; i++)
                {
                    if (Cell(x, i).HasTile && Cell(x, i).TileType == 519)
                    {
                        KillDecorationTile(x, i);
                        FrameDecorationSquare(x, i);
                    }
                }
            }
            else
            {
                if (num5 == Cell(x, num).FrameY)
                {
                    return;
                }
                for (int k = num; k < num2; k++)
                {
                    if (Cell(x, k).HasTile && Cell(x, k).TileType == 519)
                    {
                        Cell(x, k, true).FrameY = (short)num5;
                    }
                }
            }
        }

        private void GrowCheckSeaweed(int x, int y)
        {
            int maxValue = 1;
            if ((Cell(x, y).TileType == 549 && Cell(x, y).LiquidAmount < 200) || Cell(x, y - 1).LiquidAmount < 200)
            {
                if (Cell(x, y).HasTile && Cell(x, y).TileType == 549 && _random.Next(2) == 0)
                {
                    KillDecorationTile(x, y);
                }
            }
            else
            {
                if (Cell(x, y - 1).HasTile || Cell(x, y - 2).HasTile || _random.Next(maxValue) != 0 || Cell(x, y - 2).LiquidAmount != byte.MaxValue || Cell(x, y - 3).LiquidAmount != byte.MaxValue)
                {
                    return;
                }
                int num = 17;
                int num2 = 4;
                int num3 = 30;
                int num4 = 0;
                for (int i = x - num2; i <= x + num2; i++)
                {
                    for (int j = y; j <= y + num2 * 3; j++)
                    {
                        if (Cell(i, j).HasTile && Cell(i, j).TileType == 549)
                        {
                            num4++;
                            if (num4 > num3)
                            {
                                return;
                            }
                        }
                    }
                }
                int k;
                for (k = y; !CoastalSolid(x, k) && k < _settings.Height - 50; k++)
                {
                }
                if (k - y < num - _random.Next(20))
                {
                    if (PreparePlantPlacement((x, y - 1), 549))
                    {
                        PlaceUnderwaterPlant(549, x, y - 1);
                        if (Cell(x, y - 1).HasTile)
                        {
                            if (_settings.StructureRules.BlocksWaterDrawing(Cell(x, y - 1).TileType)) SquareWallFrame(x, y - 1);
                            FrameDecorationSquare(x, y - 1);
                        }
                    }
                }
            }
        }

        private bool PlaceLilyPad(int x, int j)
        {
            int num = j;
            if (x < 50 || x > _settings.Width - 50 || num < 50 || num > _settings.Height - 50)
            {
                return false;
            }
            if (Cell(x, num).HasTile || Cell(x, num).LiquidAmount == 0 || Cell(x, num).LiquidType is (ushort)LiquidID.Lava or (ushort)LiquidID.Honey or (ushort)LiquidID.Shimmer)
            {
                return false;
            }
            while (Cell(x, num).LiquidAmount > 0 && num > 50)
            {
                num--;
            }
            num++;
            if (Cell(x, num).HasTile || Cell(x, num - 1).HasTile || Cell(x, num).LiquidAmount == 0 || Cell(x, num).LiquidType is (ushort)LiquidID.Lava or (ushort)LiquidID.Honey or (ushort)LiquidID.Shimmer)
            {
                return false;
            }
            if (Cell(x, num).WallType != 0 && Cell(x, num).WallType != 15 && Cell(x, num).WallType != 70 && (Cell(x, num).WallType < 63 || Cell(x, num).WallType > 68))
            {
                return false;
            }
            int num2 = 5;
            int num3 = 0;
            for (int i = x - num2; i <= x + num2; i++)
            {
                for (int k = num - num2; k <= num + num2; k++)
                {
                    if (Cell(i, k).HasTile && Cell(i, k).TileType == 518)
                    {
                        num3++;
                    }
                }
            }
            if (num3 > 3)
            {
                return false;
            }
            int l;
            for (l = num; (!Cell(x, l).HasTile || !LateSolid(Cell(x, l).TileType) || _settings.DecorationRules.SolidTops[Cell(x, l).TileType]) && l < _settings.Height - 50; l++)
            {
                if (Cell(x, l).HasTile && Cell(x, l).TileType == 519)
                {
                    return false;
                }
            }
            int num4 = 12;
            if (l - num > num4)
            {
                return false;
            }
            if (l - num < 3)
            {
                return false;
            }
            int type = Cell(x, l).TileType;
            int num5 = -1;
            if (type == 2 || type == 477)
            {
                num5 = 0;
            }
            if (type == 109 || type == 116)
            {
                num5 = 18;
            }
            if (type == 60)
            {
                num5 = 36;
            }
            if (num5 < 0)
            {
                return false;
            }
            Cell(x, num, true).HasTile = true;
            Cell(x, num, true).TileType = 518;
            if (_random.Next(2) == 0)
            {
                Cell(x, num, true).FrameX = (short)(18 * _random.Next(3));
            }
            else if (_random.Next(15) == 0)
            {
                Cell(x, num, true).FrameX = (short)(18 * _random.Next(18));
            }
            else
            {
                int num6 = _settings.Width / 5;
                if (x < num6)
                {
                    Cell(x, num, true).FrameX = (short)(18 * _random.Next(6, 9));
                }
                else if (x < num6 * 2)
                {
                    Cell(x, num, true).FrameX = (short)(18 * _random.Next(9, 12));
                }
                else if (x < num6 * 3)
                {
                    Cell(x, num, true).FrameX = (short)(18 * _random.Next(3, 6));
                }
                else if (x < num6 * 4)
                {
                    Cell(x, num, true).FrameX = (short)(18 * _random.Next(15, 18));
                }
                else
                {
                    Cell(x, num, true).FrameX = (short)(18 * _random.Next(12, 15));
                }
            }
            Cell(x, num, true).FrameY = (short)num5;
            Cell(x, num, true).HalfBlock = false;
            Cell(x, num, true).Slope = 0;
            FrameDecorationSquare(x, num);
            return true;
        }

        private void CheckLilyPad(int x, int y)
        {
            if (Cell(x, y).LiquidType is (ushort)LiquidID.Lava or (ushort)LiquidID.Honey or (ushort)LiquidID.Shimmer)
            {
                KillDecorationTile(x, y);
                return;
            }
            int num = y;
            while (true)
            {
                if (Cell(x, num).HasTile)
                {
                    if (LateSolid(Cell(x, num).TileType))
                    {
                        if (!_settings.DecorationRules.SolidTops[Cell(x, num).TileType])
                        {
                            break;
                        }
                    }
                }
                if (num >= _settings.Height - 50)
                {
                    break;
                }
                num++;
            }
            int type = Cell(x, num).TileType;
            int num2 = -1;
            if (type == 2 || type == 477)
            {
                num2 = 0;
            }
            if (type == 109 || type == 116)
            {
                num2 = 18;
            }
            if (type == 60)
            {
                num2 = 36;
            }
            if (num2 >= 0)
            {
                int num3 = num2;
                if (num3 != Cell(x, y).FrameY)
                {
                    Cell(x, y, true).FrameY = (short)num2;
                }
                if (Cell(x, y - 1).LiquidAmount > 0)
                {
                    if (!Cell(x, y - 1).HasTile)
                    {
                        Cell(x, y - 1, true).HasTile = true;
                        Cell(x, y - 1, true).TileType = 518;
                        Cell(x, y - 1, true).FrameX = Cell(x, y).FrameX;
                        Cell(x, y - 1, true).FrameY = Cell(x, y).FrameY;
                        Cell(x, y - 1, true).HalfBlock = false;
                        Cell(x, y - 1, true).Slope = 0;
                        Cell(x, y, true).HasTile = false;
                        Cell(x, y, true).TileType = 0;
                        FrameDecorationSquare(x, y - 1, resetFrame: false);
                        return;
                    }
                }
                if (Cell(x, y).LiquidAmount != 0)
                {
                    return;
                }
                if (!Cell(x, y + 1).HasTile)
                {
                    Cell(x, y + 1, true).HasTile = true;
                    Cell(x, y + 1, true).TileType = 518;
                    Cell(x, y + 1, true).FrameX = Cell(x, y).FrameX;
                    Cell(x, y + 1, true).FrameY = Cell(x, y).FrameY;
                    Cell(x, y + 1, true).HalfBlock = false;
                    Cell(x, y + 1, true).Slope = 0;
                    Cell(x, y, true).HasTile = false;
                    Cell(x, y, true).TileType = 0;
                    FrameDecorationSquare(x, y + 1, resetFrame: false);
                }
                else if (Cell(x, y + 1).HasTile && !_settings.DecorationRules.Platforms[Cell(x, y + 1).TileType] && (!LateSolid(Cell(x, y + 1).TileType) || _settings.DecorationRules.SolidTops[Cell(x, y + 1).TileType]))
                {
                    KillDecorationTile(x, y);
                }
            }
            else
            {
                KillDecorationTile(x, y);
            }
        }
    }
}
