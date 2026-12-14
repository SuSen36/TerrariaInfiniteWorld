using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal sealed partial class BatchField
    {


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

        internal bool CanUnderwaterPlantGrowHere(ushort type, int x, int y, bool ignoreSelf)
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

        internal void CheckLilyPad(int x, int y)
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
