using System;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private bool _checkingDecoration;


        private void PlaceTight(int x, int y, bool spiders = false)
        {
            if (Cell(x, y).LiquidKind != LiquidKind.Shimmer)
            {
                PlaceUncheckedStalactite(x, y, _random.Next(2) == 0, _random.Next(3), spiders);
                if (Cell(x, y).TileType == 165)
                {
                    CheckTight(x, y);
                }
            }
        }

        private void PlaceUncheckedStalactite(int x, int y, bool preferSmall, int variation, bool spiders)
        {
            ushort num = 165;
            variation = Math.Clamp(variation, 0, 2);
            if (DecorationSolid(x, y - 1) && !Cell(x, y).HasTile && !Cell(x, y + 1).HasTile)
            {
                if (spiders)
                {
                    int num2 = 108 + variation * 18;
                    Cell(x, y, true).TileType = num;
                    Cell(x, y, true).HasTile = true;
                    Cell(x, y, true).FrameX = (short)num2;
                    Cell(x, y, true).FrameY = 0;
                    Cell(x, y + 1, true).TileType = num;
                    Cell(x, y + 1, true).HasTile = true;
                    Cell(x, y + 1, true).FrameX = (short)num2;
                    Cell(x, y + 1, true).FrameY = 18;
                    return;
                }
                if (Cell(x, y - 1).TileType == 147 || Cell(x, y - 1).TileType == 161 || Cell(x, y - 1).TileType == 163 || Cell(x, y - 1).TileType == 164 || Cell(x, y - 1).TileType == 200)
                {
                    if (preferSmall)
                    {
                        int num3 = variation * 18;
                        Cell(x, y, true).TileType = num;
                        Cell(x, y, true).HasTile = true;
                        Cell(x, y, true).FrameX = (short)num3;
                        Cell(x, y, true).FrameY = 72;
                    }
                    else
                    {
                        int num4 = variation * 18;
                        Cell(x, y, true).TileType = num;
                        Cell(x, y, true).HasTile = true;
                        Cell(x, y, true).FrameX = (short)num4;
                        Cell(x, y, true).FrameY = 0;
                        Cell(x, y + 1, true).TileType = num;
                        Cell(x, y + 1, true).HasTile = true;
                        Cell(x, y + 1, true).FrameX = (short)num4;
                        Cell(x, y + 1, true).FrameY = 18;
                    }
                }
                if (Cell(x, y - 1).TileType == 1 || _settings.DecorationRules.ConvertibleMoss[Cell(x, y - 1).TileType] || Cell(x, y - 1).TileType == 117 || Cell(x, y - 1).TileType == 25 || Cell(x, y - 1).TileType == 203)
                {
                    if (preferSmall)
                    {
                        int num5 = 54 + variation * 18;
                        Cell(x, y, true).TileType = num;
                        Cell(x, y, true).HasTile = true;
                        Cell(x, y, true).FrameX = (short)num5;
                        Cell(x, y, true).FrameY = 72;
                    }
                    else
                    {
                        int num6 = 54 + variation * 18;
                        Cell(x, y, true).TileType = num;
                        Cell(x, y, true).HasTile = true;
                        Cell(x, y, true).FrameX = (short)num6;
                        Cell(x, y, true).FrameY = 0;
                        Cell(x, y + 1, true).TileType = num;
                        Cell(x, y + 1, true).HasTile = true;
                        Cell(x, y + 1, true).FrameX = (short)num6;
                        Cell(x, y + 1, true).FrameY = 18;
                    }
                }
                if (Cell(x, y - 1).TileType == 225)
                {
                    int num7 = 162 + variation * 18;
                    Cell(x, y, true).TileType = num;
                    Cell(x, y, true).HasTile = true;
                    Cell(x, y, true).FrameX = (short)num7;
                    Cell(x, y, true).FrameY = 72;
                }
                if (Cell(x, y - 1).TileType == 396 || Cell(x, y - 1).TileType == 397)
                {
                    if (preferSmall)
                    {
                        int num8 = 378 + variation * 18;
                        Cell(x, y, true).TileType = num;
                        Cell(x, y, true).HasTile = true;
                        Cell(x, y, true).FrameX = (short)num8;
                        Cell(x, y, true).FrameY = 72;
                    }
                    else
                    {
                        int num9 = 378 + variation * 18;
                        Cell(x, y, true).TileType = num;
                        Cell(x, y, true).HasTile = true;
                        Cell(x, y, true).FrameX = (short)num9;
                        Cell(x, y, true).FrameY = 0;
                        Cell(x, y + 1, true).TileType = num;
                        Cell(x, y + 1, true).HasTile = true;
                        Cell(x, y + 1, true).FrameX = (short)num9;
                        Cell(x, y + 1, true).FrameY = 18;
                    }
                }
                if (Cell(x, y - 1).TileType == 368)
                {
                    if (preferSmall)
                    {
                        int num10 = 432 + variation * 18;
                        Cell(x, y, true).TileType = num;
                        Cell(x, y, true).HasTile = true;
                        Cell(x, y, true).FrameX = (short)num10;
                        Cell(x, y, true).FrameY = 72;
                    }
                    else
                    {
                        int num11 = 432 + variation * 18;
                        Cell(x, y, true).TileType = num;
                        Cell(x, y, true).HasTile = true;
                        Cell(x, y, true).FrameX = (short)num11;
                        Cell(x, y, true).FrameY = 0;
                        Cell(x, y + 1, true).TileType = num;
                        Cell(x, y + 1, true).HasTile = true;
                        Cell(x, y + 1, true).FrameX = (short)num11;
                        Cell(x, y + 1, true).FrameY = 18;
                    }
                }
                if (Cell(x, y - 1).TileType == 367)
                {
                    if (preferSmall)
                    {
                        int num12 = 486 + variation * 18;
                        Cell(x, y, true).TileType = num;
                        Cell(x, y, true).HasTile = true;
                        Cell(x, y, true).FrameX = (short)num12;
                        Cell(x, y, true).FrameY = 72;
                    }
                    else
                    {
                        int num13 = 486 + variation * 18;
                        Cell(x, y, true).TileType = num;
                        Cell(x, y, true).HasTile = true;
                        Cell(x, y, true).FrameX = (short)num13;
                        Cell(x, y, true).FrameY = 0;
                        Cell(x, y + 1, true).TileType = num;
                        Cell(x, y + 1, true).HasTile = true;
                        Cell(x, y + 1, true).FrameX = (short)num13;
                        Cell(x, y + 1, true).FrameY = 18;
                    }
                }
            }
            else
            {
                if (spiders || !DecorationSolid(x, y + 1) || Cell(x, y).HasTile || Cell(x, y - 1).HasTile)
                {
                    return;
                }
                if (Cell(x, y + 1).TileType == 1 || _settings.DecorationRules.ConvertibleMoss[Cell(x, y + 1).TileType] || Cell(x, y - 1).TileType == 117 || Cell(x, y - 1).TileType == 25 || Cell(x, y - 1).TileType == 203)
                {
                    if (preferSmall)
                    {
                        int num14 = 54 + variation * 18;
                        Cell(x, y, true).TileType = num;
                        Cell(x, y, true).HasTile = true;
                        Cell(x, y, true).FrameX = (short)num14;
                        Cell(x, y, true).FrameY = 90;
                    }
                    else
                    {
                        int num15 = 54 + variation * 18;
                        Cell(x, y - 1, true).TileType = num;
                        Cell(x, y - 1, true).HasTile = true;
                        Cell(x, y - 1, true).FrameX = (short)num15;
                        Cell(x, y - 1, true).FrameY = 36;
                        Cell(x, y, true).TileType = num;
                        Cell(x, y, true).HasTile = true;
                        Cell(x, y, true).FrameX = (short)num15;
                        Cell(x, y, true).FrameY = 54;
                    }
                }
                if (Cell(x, y + 1).TileType == 225)
                {
                    int num16 = 162 + variation * 18;
                    Cell(x, y, true).TileType = num;
                    Cell(x, y, true).HasTile = true;
                    Cell(x, y, true).FrameX = (short)num16;
                    Cell(x, y, true).FrameY = 90;
                }
                if (Cell(x, y + 1).TileType == 396 || Cell(x, y + 1).TileType == 397)
                {
                    if (preferSmall)
                    {
                        int num17 = 378 + variation * 18;
                        Cell(x, y, true).TileType = num;
                        Cell(x, y, true).HasTile = true;
                        Cell(x, y, true).FrameX = (short)num17;
                        Cell(x, y, true).FrameY = 90;
                    }
                    else
                    {
                        int num18 = 378 + variation * 18;
                        Cell(x, y - 1, true).TileType = num;
                        Cell(x, y - 1, true).HasTile = true;
                        Cell(x, y - 1, true).FrameX = (short)num18;
                        Cell(x, y - 1, true).FrameY = 36;
                        Cell(x, y, true).TileType = num;
                        Cell(x, y, true).HasTile = true;
                        Cell(x, y, true).FrameX = (short)num18;
                        Cell(x, y, true).FrameY = 54;
                    }
                }
                if (Cell(x, y + 1).TileType == 368)
                {
                    if (preferSmall)
                    {
                        int num19 = 432 + variation * 18;
                        Cell(x, y, true).TileType = num;
                        Cell(x, y, true).HasTile = true;
                        Cell(x, y, true).FrameX = (short)num19;
                        Cell(x, y, true).FrameY = 90;
                    }
                    else
                    {
                        int num20 = 432 + variation * 18;
                        Cell(x, y - 1, true).TileType = num;
                        Cell(x, y - 1, true).HasTile = true;
                        Cell(x, y - 1, true).FrameX = (short)num20;
                        Cell(x, y - 1, true).FrameY = 36;
                        Cell(x, y, true).TileType = num;
                        Cell(x, y, true).HasTile = true;
                        Cell(x, y, true).FrameX = (short)num20;
                        Cell(x, y, true).FrameY = 54;
                    }
                }
                if (Cell(x, y + 1).TileType == 367)
                {
                    if (preferSmall)
                    {
                        int num21 = 486 + variation * 18;
                        Cell(x, y, true).TileType = num;
                        Cell(x, y, true).HasTile = true;
                        Cell(x, y, true).FrameX = (short)num21;
                        Cell(x, y, true).FrameY = 90;
                    }
                    else
                    {
                        int num22 = 486 + variation * 18;
                        Cell(x, y - 1, true).TileType = num;
                        Cell(x, y - 1, true).HasTile = true;
                        Cell(x, y - 1, true).FrameX = (short)num22;
                        Cell(x, y - 1, true).FrameY = 36;
                        Cell(x, y, true).TileType = num;
                        Cell(x, y, true).HasTile = true;
                        Cell(x, y, true).FrameX = (short)num22;
                        Cell(x, y, true).FrameY = 54;
                    }
                }
            }
        }

        private void CheckTight(int x, int j)
        {
            int num = j;
            if (Cell(x, num).FrameY == 72)
            {
                bool flag = false;
                if (!DecorationSolid(x, num - 1))
                {
                    flag = true;
                }
                if (!flag && !UpdateStalagtiteStyle(x, num))
                {
                    flag = true;
                }
                if (flag)
                {
                    _checkingDecoration = true;
                    if (Cell(x, num).TileType == Cell(x, j).TileType)
                    {
                        KillDecorationTile(x, num);
                    }
                    _checkingDecoration = false;
                }
                return;
            }
            if (Cell(x, num).FrameY == 90)
            {
                bool flag2 = false;
                if (!DecorationSolid(x, num + 1))
                {
                    flag2 = true;
                }
                if (!flag2 && !UpdateStalagtiteStyle(x, num))
                {
                    flag2 = true;
                }
                if (flag2)
                {
                    _checkingDecoration = true;
                    if (Cell(x, num).TileType == Cell(x, j).TileType)
                    {
                        KillDecorationTile(x, num);
                    }
                    _checkingDecoration = false;
                }
                return;
            }
            if (Cell(x, num).FrameY >= 36)
            {
                if (Cell(x, num).FrameY == 54)
                {
                    num--;
                }
                bool flag3 = false;
                if (!DecorationSolid(x, num + 2))
                {
                    flag3 = true;
                }
                if (Cell(x, num + 1).TileType != Cell(x, num).TileType)
                {
                    flag3 = true;
                }
                if (Cell(x, num + 1).FrameX != Cell(x, num).FrameX)
                {
                    flag3 = true;
                }
                if (!flag3 && !UpdateStalagtiteStyle(x, num))
                {
                    flag3 = true;
                }
                if (flag3)
                {
                    _checkingDecoration = true;
                    if (Cell(x, num).TileType == Cell(x, j).TileType)
                    {
                        KillDecorationTile(x, num);
                    }
                    if (Cell(x, num + 1).TileType == Cell(x, j).TileType)
                    {
                        KillDecorationTile(x, num + 1);
                    }
                    _checkingDecoration = false;
                }
                return;
            }
            if (Cell(x, num).FrameY == 18)
            {
                num--;
            }
            bool flag4 = false;
            if (!DecorationSolid(x, num - 1))
            {
                flag4 = true;
            }
            if (Cell(x, num + 1).TileType != Cell(x, num).TileType)
            {
                flag4 = true;
            }
            if (Cell(x, num + 1).FrameX != Cell(x, num).FrameX)
            {
                flag4 = true;
            }
            if (!flag4 && !UpdateStalagtiteStyle(x, num))
            {
                flag4 = true;
            }
            if (flag4)
            {
                _checkingDecoration = true;
                if (Cell(x, num).TileType == Cell(x, j).TileType)
                {
                    KillDecorationTile(x, num);
                }
                if (Cell(x, num + 1).TileType == Cell(x, j).TileType)
                {
                    KillDecorationTile(x, num + 1);
                }
                _checkingDecoration = false;
            }
        }

        private bool UpdateStalagtiteStyle(int x, int j)
        {
            GetStalagtiteStyle(x, j, out int style, out bool fail);
            if (fail)
            {
                return false;
            }
            GetDesiredStalagtiteStyle(x, j, out bool fail2, out int desiredStyle, out int height, out int y);
            if (fail2)
            {
                return false;
            }
            if (style != desiredStyle)
            {
                int num = _random.Next(3) * 18;
                switch (desiredStyle)
                {
                case 0:
                    num += 54;
                    break;
                case 1:
                    num += 216;
                    break;
                case 2:
                    num += 270;
                    break;
                case 3:
                    num += 324;
                    break;
                case 4:
                    num += 378;
                    break;
                case 5:
                    num += 432;
                    break;
                case 6:
                    num += 486;
                    break;
                case 7:
                    break;
                case 8:
                    num += 540;
                    break;
                case 9:
                    num += 594;
                    break;
                case 10:
                    num += 648;
                    break;
                }
                for (int i = y; i < y + height; i++)
                {
                    Cell(x, i, true).FrameX = (short)num;
                }
            }
            return true;
        }

        private void GetStalagtiteStyle(int x, int y, out int style, out bool fail)
        {
            style = 0;
            fail = false;
            switch (Cell(x, y).FrameX / 54)
            {
            default:
                fail = true;
                break;
            case 0:
                style = 7;
                break;
            case 1:
                style = 0;
                break;
            case 4:
                style = 1;
                break;
            case 5:
                style = 2;
                break;
            case 6:
                style = 3;
                break;
            case 7:
                style = 4;
                break;
            case 8:
                style = 5;
                break;
            case 9:
                style = 6;
                break;
            case 10:
                style = 8;
                break;
            case 11:
                style = 9;
                break;
            case 12:
                style = 10;
                break;
            }
        }

        private void GetDesiredStalagtiteStyle(int x, int j, out bool fail, out int desiredStyle, out int height, out int y)
        {
            fail = false;
            desiredStyle = 0;
            height = 1;
            y = j;
            if (Cell(x, y).FrameY == 72)
            {
                desiredStyle = Cell(x, y - 1).TileType;
            }
            else if (Cell(x, y).FrameY == 90)
            {
                desiredStyle = Cell(x, y + 1).TileType;
            }
            else if (Cell(x, y).FrameY >= 36)
            {
                if (Cell(x, y).FrameY == 54)
                {
                    y--;
                }
                height = 2;
                desiredStyle = Cell(x, y + 2).TileType;
            }
            else
            {
                if (Cell(x, y).FrameY == 18)
                {
                    y--;
                }
                height = 2;
                desiredStyle = Cell(x, y - 1).TileType;
            }
            if (desiredStyle == 1 || _settings.DecorationRules.ConvertibleMoss[desiredStyle])
            {
                desiredStyle = 0;
            }
            else if (desiredStyle == 200)
            {
                desiredStyle = 10;
            }
            else if (desiredStyle == 164)
            {
                desiredStyle = 8;
            }
            else if (desiredStyle == 163)
            {
                desiredStyle = 9;
            }
            else if (desiredStyle == 117 || desiredStyle == 402 || desiredStyle == 403)
            {
                desiredStyle = 1;
            }
            else if (desiredStyle == 25 || desiredStyle == 398 || desiredStyle == 400)
            {
                desiredStyle = 2;
            }
            else if (desiredStyle == 203 || desiredStyle == 399 || desiredStyle == 401)
            {
                desiredStyle = 3;
            }
            else if (desiredStyle == 396 || desiredStyle == 397)
            {
                desiredStyle = 4;
            }
            else if (desiredStyle == 367)
            {
                desiredStyle = 6;
            }
            else if (desiredStyle == 368)
            {
                desiredStyle = 5;
            }
            else if (desiredStyle == 161 || desiredStyle == 147)
            {
                desiredStyle = 7;
            }
            else
            {
                fail = true;
            }
        }
    }
}
