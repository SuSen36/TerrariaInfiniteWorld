using System;
using System.Collections.Generic;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void DecorateDungeon(ushort brick, int[] array)
        {
            int num79 = 5;
            if (_settings.Drunk)
            {
                num79 = 6;
            }
            for (int num80 = 0; num80 < num79; num80++)
            {
                bool flag5 = false;
                while (!flag5)
                {
                    int num81 = _random.Next(_dMinX, _dMaxX);
                    int num82 = _random.Next((int)_region._worldSurface, _dMaxY);
                    TileSnapshot entry = Cell(num81, num82);
                    if (!(entry.WallType is >= 7 and <= 9 or >= 94 and <= 99) || entry.HasTile)
                    {
                        continue;
                    }
                    ushort chestTileType = 21;
                    int contain = 0;
                    int style2 = 0;
                    switch (num80)
                    {
                    case 0:
                        style2 = 23;
                        contain = 1156;
                        break;
                    case 1:
                        if (!_settings.Crimson)
                        {
                            style2 = 24;
                            contain = 1571;
                        }
                        else
                        {
                            style2 = 25;
                            contain = 1569;
                        }
                        break;
                    case 5:
                        if (_settings.Crimson)
                        {
                            style2 = 24;
                            contain = 1571;
                        }
                        else
                        {
                            style2 = 25;
                            contain = 1569;
                        }
                        break;
                    case 2:
                        style2 = 26;
                        contain = 1260;
                        break;
                    case 3:
                        style2 = 27;
                        contain = 1572;
                        break;
                    case 4:
                        chestTileType = 467;
                        style2 = 13;
                        contain = 4607;
                        break;
                    }
                    flag5 = PlaceStructureChest(num81, num82, contain, style2, chestTileType);
                }
            }
            int[] array2 = new int[3]
            {
                _random.Next(9, 13),
                _random.Next(9, 13),
                0
            };
            while (array2[1] == array2[0])
            {
                array2[1] = _random.Next(9, 13);
            }
            array2[2] = _random.Next(9, 13);
            while (array2[2] == array2[0] || array2[2] == array2[1])
            {
                array2[2] = _random.Next(9, 13);
            }

            int num13 = 0;
            const int num14 = 1000;
            int num15 = 0;
            while (num15 < _settings.Width / 20)
            {
                num13++;
                int num83 = _random.Next(_dMinX, _dMaxX);
                int num84 = _random.Next(_dMinY, _dMaxY);
                bool flag6 = true;
                TileSnapshot platform = Cell(num83, num84);
                if ((platform.WallType is >= 7 and <= 9 or >= 94 and <= 99) && !platform.HasTile)
                {
                    int num85 = 1;
                    if (_random.Next(2) == 0)
                    {
                        num85 = -1;
                    }
                    while (flag6 && !Cell(num83, num84).HasTile)
                    {
                        num83 -= num85;
                        if (num83 < 5 || num83 > _settings.Width - 5)
                        {
                            flag6 = false;
                        }
                        else if (Cell(num83, num84).HasTile && !(Cell(num83, num84).TileType is 41 or 43 or 44))
                        {
                            flag6 = false;
                        }
                    }
                    if (flag6 && Cell(num83, num84).HasTile && (Cell(num83, num84).TileType is 41 or 43 or 44) && Cell(num83, num84 - 1).HasTile && (Cell(num83, num84 - 1).TileType is 41 or 43 or 44) && Cell(num83, num84 + 1).HasTile && (Cell(num83, num84 + 1).TileType is 41 or 43 or 44))
                    {
                        num83 += num85;
                        for (int num86 = num83 - 3; num86 <= num83 + 3; num86++)
                        {
                            for (int num87 = num84 - 3; num87 <= num84 + 3; num87++)
                            {
                                if (Cell(num86, num87).HasTile && Cell(num86, num87).TileType == 19)
                                {
                                    flag6 = false;
                                    break;
                                }
                            }
                        }
                        if (flag6 && (!Cell(num83, num84 - 1).HasTile & !Cell(num83, num84 - 2).HasTile & !Cell(num83, num84 - 3).HasTile))
                        {
                            int num88 = num83;
                            int num89 = num83;
                            for (; num88 > _dMinX && num88 < _dMaxX && !Cell(num88, num84).HasTile && !Cell(num88, num84 - 1).HasTile && !Cell(num88, num84 + 1).HasTile; num88 += num85)
                            {
                            }
                            num88 = Math.Abs(num83 - num88);
                            bool flag7 = false;
                            if (_random.Next(2) == 0)
                            {
                                flag7 = true;
                            }
                            if (num88 > 5)
                            {
                                for (int num90 = _random.Next(1, 4); num90 > 0; num90--)
                                {
                                    Cell(num83, num84, true).HasTile = true;
                                    Cell(num83, num84, true).Slope = 0;
                                    Cell(num83, num84, true).HalfBlock = false;
                                    Cell(num83, num84, true).TileType = 19;
                                    if (Cell(num83, num84).WallType == array[0])
                                    {
                                        Cell(num83, num84, true).FrameY = (short)(18 * array2[0]);
                                    }
                                    else if (Cell(num83, num84).WallType == array[1])
                                    {
                                        Cell(num83, num84, true).FrameY = (short)(18 * array2[1]);
                                    }
                                    else
                                    {
                                        Cell(num83, num84, true).FrameY = (short)(18 * array2[2]);
                                    }
                                    FrameDungeonPlatform(num83, num84);
                                    if (flag7)
                                    {
                                        PlaceDungeonDecor(num83, num84 - 1, 50);
                                        if (_random.Next(50) == 0 && (double)num84 > (_region._worldSurface + _region._rockLayer) / 2.0 && Cell(num83, num84 - 1).TileType == 50)
                                        {
                                            Cell(num83, num84 - 1, true).FrameX = 90;
                                        }
                                    }
                                    num83 += num85;
                                }
                                num13 = 0;
                                num15++;
                                if (!flag7 && _random.Next(2) == 0)
                                {
                                    num83 = num89;
                                    num84--;
                                    int num91 = 0;
                                    if (_random.Next(4) == 0)
                                    {
                                        num91 = 1;
                                    }
                                    switch (num91)
                                    {
                                    case 0:
                                        num91 = 13;
                                        break;
                                    case 1:
                                        num91 = 49;
                                        break;
                                    }
                                    PlaceDungeonDecor(num83, num84, (ushort)num91);
                                    if (Cell(num83, num84).TileType == 13)
                                    {
                                        if (_random.Next(2) == 0)
                                        {
                                            Cell(num83, num84, true).FrameX = 18;
                                        }
                                        else
                                        {
                                            Cell(num83, num84, true).FrameX = 36;
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                if (num13 > num14)
                {
                    num13 = 0;
                    num15++;
                }
            }

            int num92 = 1;
            for (int num93 = 0; num93 < _numDRooms; num93++)
            {
                int num94 = 0;
                while (num94 < 1000)
                {
                    int num95 = (int)((double)_dRoomSize[num93] * 0.4);
                    int i3 = _dRoomX[num93] + _random.Next(-num95, num95 + 1);
                    int num96 = _dRoomY[num93] + _random.Next(-num95, num95 + 1);
                    int num97 = 0;
                    int style3 = 2;
                    if (num92 == 1)
                    {
                        num92++;
                    }
                    switch (num92)
                    {
                    case 2:
                        num97 = 155;
                        break;
                    case 3:
                        num97 = 156;
                        break;
                    case 4:
                        num97 = ((!_settings.Remix) ? 157 : 2623);
                        break;
                    case 5:
                        num97 = 163;
                        break;
                    case 6:
                        num97 = 113;
                        break;
                    case 7:
                        num97 = 3317;
                        break;
                    case 8:
                        num97 = 327;
                        style3 = 0;
                        break;
                    default:
                        num97 = 164;
                        num92 = 0;
                        break;
                    }
                    if ((double)num96 < _region._worldSurface + 50.0)
                    {
                        num97 = 327;
                        style3 = 0;
                    }
                    if (num97 == 0 && _random.Next(2) == 0)
                    {
                        num94 = 1000;
                        continue;
                    }
                    if (PlaceStructureChest(i3, num96, num97, style3))
                    {
                        num94 += 1000;
                        num92++;
                    }
                    num94++;
                }
            }
            _dMinX -= 25;
            _dMaxX += 25;
            _dMinY -= 25;
            _dMaxY += 25;
            if (_dMinX < 0)
            {
                _dMinX = 0;
            }
            if (_dMaxX > _settings.Width)
            {
                _dMaxX = _settings.Width;
            }
            if (_dMinY < 0)
            {
                _dMinY = 0;
            }
            if (_dMaxY > _settings.Height)
            {
                _dMaxY = _settings.Height;
            }
            num13 = num15 = 0;
            MakeDungeon_Lights(brick, ref num13, num14, ref num15, array);
            num13 = num15 = 0;
            MakeDungeon_Traps(ref num13, num14, ref num15);
            double count = MakeDungeon_GroundFurniture(array[0]);
            count = MakeDungeon_Pictures(array, count);
            MakeDungeon_Banners(array, count);
        }

        private void MakeDungeon_Traps(ref int failCount, int failMax, ref int numAdd)
        {
            while (numAdd < _settings.Width / 500)
            {
                failCount++;
                int num = _random.Next(_dMinX, _dMaxX);
                int num2 = _random.Next(_dMinY, _dMaxY);
                while ((double)num2 < _region._worldSurface)
                {
                    num2 = _random.Next(_dMinY, _dMaxY);
                }
                if (_settings.StructureRules.IsDungeonWall(Cell(num, num2).WallType) && PlaceDungeonDartTrap(num, num2))
                {
                    failCount = failMax;
                }
                if (failCount > failMax)
                {
                    numAdd++;
                    failCount = 0;
                }
            }
        }
        private void MakeDungeon_Lights(ushort tileType, ref int failCount, int failMax, ref int numAdd, int[] roomWall)
        {

            int[] array = new int[3]
            {
                _random.Next(7),
                _random.Next(7),
                0
            };
            while (array[1] == array[0])
            {
                array[1] = _random.Next(7);
            }
            array[2] = _random.Next(7);
            while (array[2] == array[0] || array[2] == array[1])
            {
                array[2] = _random.Next(7);
            }
            while (numAdd < _settings.Width / 150)
            {
                failCount++;
                int num = _random.Next(_dMinX, _dMaxX);
                int num2 = _random.Next(_dMinY, _dMaxY);
                if (_settings.StructureRules.IsDungeonWall(Cell(num, num2).WallType))
                {
                    for (int num3 = num2; num3 > _dMinY; num3--)
                    {
                        if (Cell(num, num3 - 1).HasTile && Cell(num, num3 - 1).TileType == tileType)
                        {
                            bool flag = false;
                            for (int i = Math.Max(num - 15, 1); i <= Math.Min(num + 14, _settings.Width - 1); i++)
                            {
                                for (int j = Math.Max(num3 - 15, 1); j <= Math.Min(num3 + 14, _settings.Height - 1); j++)
                                {
                                    TileSnapshot tile = Cell(i, j);
                                    if (tile.TileType == 42 || tile.TileType == 34)
                                    {
                                        flag = true;
                                        break;
                                    }
                                }
                            }
                            if (Cell(num - 1, num3).HasTile || Cell(num + 1, num3).HasTile || Cell(num - 1, num3 + 1).HasTile || Cell(num + 1, num3 + 1).HasTile || Cell(num, num3 + 2).HasTile)
                            {
                                flag = true;
                            }
                            if (flag)
                            {
                                break;
                            }
                            bool flag2 = false;
                            if (!flag2 && _random.Next(7) == 0)
                            {
                                int style = 27;
                                switch (roomWall[0])
                                {
                                case 7:
                                    style = 27;
                                    break;
                                case 8:
                                    style = 28;
                                    break;
                                case 9:
                                    style = 29;
                                    break;
                                }
                                bool flag3 = false;
                                for (int k = 0; k < 15; k++)
                                {
                                    if (SolidCell(num, num3 + k))
                                    {
                                        flag3 = true;
                                        break;
                                    }
                                }
                                if (!flag3)
                                {
                                    PlaceDungeonDecor(num, num3, 34, style);
                                }
                                if (Cell(num, num3).TileType == 34)
                                {
                                    flag2 = true;
                                    failCount = 0;
                                    numAdd++;
                                    for (int l = 0; l < 1000; l++)
                                    {
                                        int num4 = num + _random.Next(-12, 13);
                                        int num5 = num3 + _random.Next(3, 21);
                                        if (Cell(num4, num5).HasTile || Cell(num4, num5 + 1).HasTile || !(Cell(num4 - 1, num5).TileType is 41 or 43 or 44) || !(Cell(num4 + 1, num5).TileType is 41 or 43 or 44) || !DungeonSwitchVisible((num4, num5), (num, num3)))
                                        {
                                            continue;
                                        }
                                        if (((SolidCell(num4 - 1, num5) && Cell(num4 - 1, num5).TileType != 10) || (SolidCell(num4 + 1, num5) && Cell(num4 + 1, num5).TileType != 10) || SolidCell(num4, num5 + 1)) && _settings.StructureRules.IsDungeonWall(Cell(num4, num5).WallType) && ((Cell(num4 - 1, num5).TileType is 41 or 43 or 44) || (Cell(num4 + 1, num5).TileType is 41 or 43 or 44)))
                                        {
                                            PlaceDungeonDecor(num4, num5, 136);
                                        }
                                        if (!Cell(num4, num5).HasTile)
                                        {
                                            continue;
                                        }
                                        while (num4 != num || num5 != num3)
                                        {
                                            Cell(num4, num5, true).WireRed = true;
                                            if (num4 > num)
                                            {
                                                num4--;
                                            }
                                            if (num4 < num)
                                            {
                                                num4++;
                                            }
                                            Cell(num4, num5, true).WireRed = true;
                                            if (num5 > num3)
                                            {
                                                num5--;
                                            }
                                            if (num5 < num3)
                                            {
                                                num5++;
                                            }
                                            Cell(num4, num5, true).WireRed = true;
                                        }
                                        if (_random.Next(3) > 0)
                                        {
                                            Cell(num, num3, true).FrameX = 18;
                                            Cell(num, num3 + 1, true).FrameX = 18;
                                        }
                                        break;
                                    }
                                }
                            }
                            if (flag2)
                            {
                                break;
                            }
                            int style2 = array[0];
                            if (Cell(num, num3).WallType == roomWall[1])
                            {
                                style2 = array[1];
                            }
                            if (Cell(num, num3).WallType == roomWall[2])
                            {
                                style2 = array[2];
                            }
                            PlaceDungeonDecor(num, num3, 42, style2);
                            if (Cell(num, num3).TileType != 42)
                            {
                                break;
                            }
                            flag2 = true;
                            failCount = 0;
                            numAdd++;
                            for (int m = 0; m < 1000; m++)
                            {
                                int num6 = num + _random.Next(-12, 13);
                                int num7 = num3 + _random.Next(3, 21);
                                if (Cell(num6, num7).HasTile || Cell(num6, num7 + 1).HasTile || Cell(num6 - 1, num7).TileType == 48 || Cell(num6 + 1, num7).TileType == 48 || !DungeonSwitchVisible((num6, num7), (num, num3)))
                                {
                                    continue;
                                }
                                if ((SolidCell(num6 - 1, num7) && Cell(num6 - 1, num7).TileType != 10) || (SolidCell(num6 + 1, num7) && Cell(num6 + 1, num7).TileType != 10) || SolidCell(num6, num7 + 1))
                                {
                                    PlaceDungeonDecor(num6, num7, 136);
                                }
                                if (!Cell(num6, num7).HasTile)
                                {
                                    continue;
                                }
                                while (num6 != num || num7 != num3)
                                {
                                    Cell(num6, num7, true).WireRed = true;
                                    if (num6 > num)
                                    {
                                        num6--;
                                    }
                                    if (num6 < num)
                                    {
                                        num6++;
                                    }
                                    Cell(num6, num7, true).WireRed = true;
                                    if (num7 > num3)
                                    {
                                        num7--;
                                    }
                                    if (num7 < num3)
                                    {
                                        num7++;
                                    }
                                    Cell(num6, num7, true).WireRed = true;
                                }
                                if (_random.Next(3) > 0)
                                {
                                    Cell(num, num3, true).FrameX = 18;
                                    Cell(num, num3 + 1, true).FrameX = 18;
                                }
                                break;
                            }
                            break;
                        }
                    }
                }
                if (failCount > failMax)
                {
                    numAdd++;
                    failCount = 0;
                }
            }
        }

        private double MakeDungeon_Banners(int[] roomWall, double count)
        {
            count = 840000.0 / (double)_settings.Width;
            for (int i = 0; (double)i < count; i++)
            {
                int num = _random.Next(_dMinX, _dMaxX);
                int num2 = _random.Next(_dMinY, _dMaxY);
                while (!_settings.StructureRules.IsDungeonWall(Cell(num, num2).WallType) || Cell(num, num2).HasTile)
                {
                    num = _random.Next(_dMinX, _dMaxX);
                    num2 = _random.Next(_dMinY, _dMaxY);
                }
                while (!SolidCell(num, num2) && num2 > 10)
                {
                    num2--;
                }
                num2++;
                if (!_settings.StructureRules.IsDungeonWall(Cell(num, num2).WallType) || Cell(num, num2 - 1).TileType == 48 || Cell(num, num2).HasTile || Cell(num, num2 + 1).HasTile || Cell(num, num2 + 2).HasTile || Cell(num, num2 + 3).HasTile)
                {
                    continue;
                }
                bool flag = true;
                for (int j = num - 1; j <= num + 1; j++)
                {
                    for (int k = num2; k <= num2 + 3; k++)
                    {
                        TileSnapshot tile = Cell(j, k);
                        if (tile.HasTile && (tile.TileType == 10 || tile.TileType == 11 || tile.TileType == 91))
                        {
                            flag = false;
                        }
                    }
                }
                if (flag)
                {
                    int num3 = 10;
                    if (Cell(num, num2).WallType == roomWall[1])
                    {
                        num3 = 12;
                    }
                    if (Cell(num, num2).WallType == roomWall[2])
                    {
                        num3 = 14;
                    }
                    num3 += _random.Next(2);
                    PlaceDungeonDecor(num, num2, 91, num3);
                }
            }
            return count;
        }

        private double MakeDungeon_Pictures(int[] roomWall, double count)
        {
            count = 420000.0 / (double)_settings.Width;
            for (int i = 0; (double)i < count; i++)
            {
                int num = _random.Next(_dMinX, _dMaxX);
                int num2 = _random.Next((int)_region._worldSurface, _dMaxY);
                while (!_settings.StructureRules.IsDungeonWall(Cell(num, num2).WallType) || Cell(num, num2).HasTile)
                {
                    num = _random.Next(_dMinX, _dMaxX);
                    num2 = _random.Next((int)_region._worldSurface, _dMaxY);
                }
                int num3 = num;
                int num4 = num;
                int num5 = num2;
                int num6 = num2;
                int num7 = 0;
                int num8 = 0;
                for (int j = 0; j < 2; j++)
                {
                    num3 = num;
                    num4 = num;
                    while (!Cell(num3, num2).HasTile && _settings.StructureRules.IsDungeonWall(Cell(num3, num2).WallType))
                    {
                        num3--;
                    }
                    num3++;
                    for (; !Cell(num4, num2).HasTile && _settings.StructureRules.IsDungeonWall(Cell(num4, num2).WallType); num4++)
                    {
                    }
                    num4--;
                    num = (num3 + num4) / 2;
                    num5 = num2;
                    num6 = num2;
                    while (!Cell(num, num5).HasTile && _settings.StructureRules.IsDungeonWall(Cell(num, num5).WallType))
                    {
                        num5--;
                    }
                    num5++;
                    for (; !Cell(num, num6).HasTile && _settings.StructureRules.IsDungeonWall(Cell(num, num6).WallType); num6++)
                    {
                    }
                    num6--;
                    num2 = (num5 + num6) / 2;
                }
                num3 = num;
                num4 = num;
                while (!Cell(num3, num2).HasTile && !Cell(num3, num2 - 1).HasTile && !Cell(num3, num2 + 1).HasTile)
                {
                    num3--;
                }
                num3++;
                for (; !Cell(num4, num2).HasTile && !Cell(num4, num2 - 1).HasTile && !Cell(num4, num2 + 1).HasTile; num4++)
                {
                }
                num4--;
                num5 = num2;
                num6 = num2;
                while (!Cell(num, num5).HasTile && !Cell(num - 1, num5).HasTile && !Cell(num + 1, num5).HasTile)
                {
                    num5--;
                }
                num5++;
                for (; !Cell(num, num6).HasTile && !Cell(num - 1, num6).HasTile && !Cell(num + 1, num6).HasTile; num6++)
                {
                }
                num6--;
                num = (num3 + num4) / 2;
                num2 = (num5 + num6) / 2;
                num7 = num4 - num3;
                num8 = num6 - num5;
                if (num7 <= 7 || num8 <= 5)
                {
                    continue;
                }
                bool[] array = new bool[3] { true, false, false };
                if (num7 > num8 * 3 && num7 > 21)
                {
                    array[1] = true;
                }
                if (num8 > num7 * 3 && num8 > 21)
                {
                    array[2] = true;
                }
                int num9 = _random.Next(3);
                if (Cell(num, num2).WallType == roomWall[0])
                {
                    num9 = 0;
                }
                while (!array[num9])
                {
                    num9 = _random.Next(3);
                }
                if (NearDungeonPictureGroup(num, num2))
                {
                    num9 = -1;
                }
                switch (num9)
                {
                case 0:
                {
                    (int tileType, int style) paintingEntry2 = RollDungeonPicture();
                    if (Cell(num, num2).WallType != roomWall[0])
                    {
                        paintingEntry2 = RollDungeonBonePicture();
                    }
                    if (!NearDungeonPicture(num, num2))
                    {
                        PlaceDungeonDecor(num, num2, paintingEntry2.tileType, paintingEntry2.style);
                    }
                    break;
                }
                case 1:
                {
                    (int tileType, int style) paintingEntry3 = RollDungeonPicture();
                    if (Cell(num, num2).WallType != roomWall[0])
                    {
                        paintingEntry3 = RollDungeonBonePicture();
                    }
                    if (!Cell(num, num2).HasTile)
                    {
                        PlaceDungeonDecor(num, num2, paintingEntry3.tileType, paintingEntry3.style);
                    }
                    int num13 = num;
                    int num14 = num2;
                    int num15 = num2;
                    for (int m = 0; m < 2; m++)
                    {
                        num += 7;
                        num5 = num15;
                        num6 = num15;
                        while (!Cell(num, num5).HasTile && !Cell(num - 1, num5).HasTile && !Cell(num + 1, num5).HasTile)
                        {
                            num5--;
                        }
                        num5++;
                        for (; !Cell(num, num6).HasTile && !Cell(num - 1, num6).HasTile && !Cell(num + 1, num6).HasTile; num6++)
                        {
                        }
                        num6--;
                        num15 = (num5 + num6) / 2;
                        paintingEntry3 = RollDungeonPicture();
                        if (Cell(num, num15).WallType != roomWall[0])
                        {
                            paintingEntry3 = RollDungeonBonePicture();
                        }
                        if (Math.Abs(num14 - num15) >= 4 || NearDungeonPicture(num, num15))
                        {
                            break;
                        }
                        PlaceDungeonDecor(num, num15, paintingEntry3.tileType, paintingEntry3.style);
                    }
                    num15 = num2;
                    num = num13;
                    for (int n = 0; n < 2; n++)
                    {
                        num -= 7;
                        num5 = num15;
                        num6 = num15;
                        while (!Cell(num, num5).HasTile && !Cell(num - 1, num5).HasTile && !Cell(num + 1, num5).HasTile)
                        {
                            num5--;
                        }
                        num5++;
                        for (; !Cell(num, num6).HasTile && !Cell(num - 1, num6).HasTile && !Cell(num + 1, num6).HasTile; num6++)
                        {
                        }
                        num6--;
                        num15 = (num5 + num6) / 2;
                        paintingEntry3 = RollDungeonPicture();
                        if (Cell(num, num15).WallType != roomWall[0])
                        {
                            paintingEntry3 = RollDungeonBonePicture();
                        }
                        if (Math.Abs(num14 - num15) >= 4 || NearDungeonPicture(num, num15))
                        {
                            break;
                        }
                        PlaceDungeonDecor(num, num15, paintingEntry3.tileType, paintingEntry3.style);
                    }
                    break;
                }
                case 2:
                {
                    (int tileType, int style) paintingEntry = RollDungeonPicture();
                    if (Cell(num, num2).WallType != roomWall[0])
                    {
                        paintingEntry = RollDungeonBonePicture();
                    }
                    if (!Cell(num, num2).HasTile)
                    {
                        PlaceDungeonDecor(num, num2, paintingEntry.tileType, paintingEntry.style);
                    }
                    int num10 = num2;
                    int num11 = num;
                    int num12 = num;
                    for (int k = 0; k < 3; k++)
                    {
                        num2 += 7;
                        num3 = num12;
                        num4 = num12;
                        while (!Cell(num3, num2).HasTile && !Cell(num3, num2 - 1).HasTile && !Cell(num3, num2 + 1).HasTile)
                        {
                            num3--;
                        }
                        num3++;
                        for (; !Cell(num4, num2).HasTile && !Cell(num4, num2 - 1).HasTile && !Cell(num4, num2 + 1).HasTile; num4++)
                        {
                        }
                        num4--;
                        num12 = (num3 + num4) / 2;
                        paintingEntry = RollDungeonPicture();
                        if (Cell(num12, num2).WallType != roomWall[0])
                        {
                            paintingEntry = RollDungeonBonePicture();
                        }
                        if (Math.Abs(num11 - num12) >= 4 || NearDungeonPicture(num12, num2))
                        {
                            break;
                        }
                        PlaceDungeonDecor(num12, num2, paintingEntry.tileType, paintingEntry.style);
                    }
                    num12 = num;
                    num2 = num10;
                    for (int l = 0; l < 3; l++)
                    {
                        num2 -= 7;
                        num3 = num12;
                        num4 = num12;
                        while (!Cell(num3, num2).HasTile && !Cell(num3, num2 - 1).HasTile && !Cell(num3, num2 + 1).HasTile)
                        {
                            num3--;
                        }
                        num3++;
                        for (; !Cell(num4, num2).HasTile && !Cell(num4, num2 - 1).HasTile && !Cell(num4, num2 + 1).HasTile; num4++)
                        {
                        }
                        num4--;
                        num12 = (num3 + num4) / 2;
                        paintingEntry = RollDungeonPicture();
                        if (Cell(num12, num2).WallType != roomWall[0])
                        {
                            paintingEntry = RollDungeonBonePicture();
                        }
                        if (Math.Abs(num11 - num12) >= 4 || NearDungeonPicture(num12, num2))
                        {
                            break;
                        }
                        PlaceDungeonDecor(num12, num2, paintingEntry.tileType, paintingEntry.style);
                    }
                    break;
                }
                }
            }
            return count;
        }

        private double MakeDungeon_GroundFurniture(int wallType)
        {
            double num = (double)(2000 * _settings.Width) / 4200.0;
            int num2 = 1 + (int)((double)_settings.Width / 4200.0);
            int num3 = 1 + (int)((double)_settings.Width / 4200.0);
            for (int i = 0; (double)i < num; i++)
            {
                if (num2 > 0 || num3 > 0)
                {
                    i--;
                }
                int num4 = _random.Next(_dMinX, _dMaxX);
                int j = _random.Next((int)_region._worldSurface + 10, _dMaxY);
                TileSnapshot tile;
                while (true)
                {
                    tile = Cell(num4, j);
                    if (_settings.StructureRules.IsDungeonWall(tile.WallType))
                    {
                        if (!tile.HasTile)
                        {
                            break;
                        }
                    }
                    num4 = _random.Next(_dMinX, _dMaxX);
                    j = _random.Next((int)_region._worldSurface + 10, _dMaxY);
                }
                if (!_settings.StructureRules.IsDungeonWall(tile.WallType))
                {
                    continue;
                }
                if (tile.HasTile)
                {
                    continue;
                }
                for (; !SolidCell(num4, j) && j < (_settings.Height - 200); j++)
                {
                }
                j--;
                int num5 = num4;
                int num6 = num4;
                while (true)
                {
                    tile = Cell(num5, j);
                    if (tile.HasTile || !SolidCell(num5, j + 1))
                    {
                        break;
                    }
                    num5--;
                }
                num5++;
                while (true)
                {
                    tile = Cell(num6, j);
                    if (tile.HasTile || !SolidCell(num6, j + 1))
                    {
                        break;
                    }
                    num6++;
                }
                num6--;
                int num7 = num6 - num5;
                int num8 = (num6 + num5) / 2;
                tile = Cell(num8, j);
                if (tile.HasTile)
                {
                    continue;
                }
                if (!_settings.StructureRules.IsDungeonWall(tile.WallType) || !SolidCell(num8, j + 1))
                {
                    continue;
                }
                tile = Cell(num8, j + 1);
                if (tile.TileType == 48)
                {
                    continue;
                }
                int style = 13;
                int style2 = 10;
                int style3 = 11;
                int num9 = 1;
                int num10 = 46;
                int style4 = 1;
                int num11 = 5;
                int num12 = 11;
                int num13 = 5;
                int num14 = 6;
                int num15 = 21;
                int num16 = 22;
                int num17 = 24;
                int num18 = 30;
                switch (wallType)
                {
                case 8:
                    style = 14;
                    style2 = 11;
                    style3 = 12;
                    num9 = 2;
                    num10 = 47;
                    style4 = 2;
                    num11 = 6;
                    num12 = 12;
                    num13 = 6;
                    num14 = 7;
                    num15 = 22;
                    num16 = 23;
                    num17 = 25;
                    num18 = 31;
                    break;
                case 9:
                    style = 15;
                    style2 = 12;
                    style3 = 13;
                    num9 = 3;
                    num10 = 48;
                    style4 = 3;
                    num11 = 7;
                    num12 = 13;
                    num13 = 7;
                    num14 = 8;
                    num15 = 23;
                    num16 = 24;
                    num17 = 26;
                    num18 = 32;
                    break;
                }
                tile = Cell(num8, j);
                if (tile.WallType >= 94)
                {
                    tile = Cell(num8, j);
                    if (tile.WallType <= 105)
                    {
                        style = 17;
                        style2 = 14;
                        style3 = 15;
                        num9 = -1;
                        num10 = -1;
                        style4 = 5;
                        num11 = -1;
                        num12 = -1;
                        num13 = -1;
                        num14 = -1;
                        num15 = -1;
                        num16 = -1;
                        num17 = -1;
                        num18 = -1;
                    }
                }
                int num19 = _random.Next(13);
                if ((num19 == 10 || num19 == 11 || num19 == 12) && _random.Next(4) != 0)
                {
                    num19 = _random.Next(13);
                }
                while ((num19 == 2 && num10 == -1) || (num19 == 5 && num11 == -1) || (num19 == 6 && num12 == -1) || (num19 == 7 && num13 == -1) || (num19 == 8 && num14 == -1) || (num19 == 9 && num15 == -1) || (num19 == 10 && num16 == -1) || (num19 == 11 && num17 == -1) || (num19 == 12 && num18 == -1))
                {
                    num19 = _random.Next(13);
                }
                int num20 = 0;
                int num21 = 0;
                if (num19 == 0)
                {
                    num20 = 5;
                    num21 = 4;
                }
                if (num19 == 1)
                {
                    num20 = 4;
                    num21 = 3;
                }
                if (num19 == 2)
                {
                    num20 = 3;
                    num21 = 5;
                }
                if (num19 == 3)
                {
                    num20 = 4;
                    num21 = 6;
                }
                if (num19 == 4)
                {
                    num20 = 3;
                    num21 = 3;
                }
                if (num19 == 5)
                {
                    num20 = 5;
                    num21 = 3;
                }
                if (num19 == 6)
                {
                    num20 = 5;
                    num21 = 4;
                }
                if (num19 == 7)
                {
                    num20 = 5;
                    num21 = 4;
                }
                if (num19 == 8)
                {
                    num20 = 5;
                    num21 = 4;
                }
                if (num19 == 9)
                {
                    num20 = 5;
                    num21 = 3;
                }
                if (num19 == 10)
                {
                    num20 = 2;
                    num21 = 4;
                }
                if (num19 == 11)
                {
                    num20 = 3;
                    num21 = 3;
                }
                if (num19 == 12)
                {
                    num20 = 2;
                    num21 = 5;
                }
                for (int k = num8 - num20; k <= num8 + num20; k++)
                {
                    for (int l = j - num21; l <= j; l++)
                    {
                        tile = Cell(k, l);
                        if (tile.HasTile)
                        {
                            num19 = -1;
                            break;
                        }
                    }
                }
                if ((double)num7 < (double)num20 * 1.75)
                {
                    num19 = -1;
                }
                if (num2 > 0 || num3 > 0)
                {
                    if (num2 > 0)
                    {
                        PlaceDungeonDecor(num8, j, 355);
                        tile = Cell(num8, j);
                        if (tile.TileType == 355)
                        {
                            num2--;
                        }
                    }
                    else if (num3 > 0)
                    {
                        PlaceDungeonDecor(num8, j, 354);
                        tile = Cell(num8, j);
                        if (tile.TileType == 354)
                        {
                            num3--;
                        }
                    }
                    continue;
                }
                switch (num19)
                {
                case 0:
                {
                    PlaceDungeonDecor(num8, j, 14, style2);
                    tile = Cell(num8, j);
                    if (tile.HasTile)
                    {
                        tile = Cell(num8 - 2, j);
                        if (!tile.HasTile)
                        {
                            PlaceDungeonDecor(num8 - 2, j, 15, style);
                            tile = Cell(num8 - 2, j);
                            if (tile.HasTile)
                            {
                                Cell(num8 - 2, j, true).FrameX += 18;
                                Cell(num8 - 2, j - 1, true).FrameX += 18;
                            }
                        }
                        tile = Cell(num8 + 2, j);
                        if (!tile.HasTile)
                        {
                            PlaceDungeonDecor(num8 + 2, j, 15, style);
                        }
                    }
                    for (int n = num8 - 1; n <= num8 + 1; n++)
                    {
                        if (_random.Next(2) != 0)
                        {
                            continue;
                        }
                        tile = Cell(n, j - 2);
                        if (tile.HasTile)
                        {
                            continue;
                        }
                        int num23 = _random.Next(5);
                        if (num9 != -1 && num23 <= 1)
                        {
                            tile = Cell(n - 1, j - 2);
                            if (!DungeonTileLighted(tile.TileType))
                            {
                                PlaceDungeonDecor(n, j - 2, 33, num9);
                            }
                        }
                        if (num23 == 2)
                        {
                            tile = Cell(n - 1, j - 2);
                            if (!DungeonTileLighted(tile.TileType))
                            {
                                PlaceDungeonDecor(n, j - 2, 49);
                            }
                        }
                        if (num23 == 3)
                        {
                            PlaceDungeonDecor(n, j - 2, 50);
                        }
                        if (num23 == 4)
                        {
                            PlaceDungeonDecor(n, j - 2, 103);
                        }
                    }
                    break;
                }
                case 1:
                {
                    PlaceDungeonDecor(num8, j, 18, style3);
                    tile = Cell(num8, j);
                    if (!tile.HasTile)
                    {
                        break;
                    }
                    if (_random.Next(2) == 0)
                    {
                        tile = Cell(num8 - 1, j);
                        if (!tile.HasTile)
                        {
                            PlaceDungeonDecor(num8 - 1, j, 15, style);
                            tile = Cell(num8 - 1, j);
                            if (tile.HasTile)
                            {
                                Cell(num8 - 1, j, true).FrameX += 18;
                                Cell(num8 - 1, j - 1, true).FrameX += 18;
                            }
                        }
                    }
                    else
                    {
                        tile = Cell(num8 + 2, j);
                        if (!tile.HasTile)
                        {
                            PlaceDungeonDecor(num8 + 2, j, 15, style);
                        }
                    }
                    for (int m = num8; m <= num8 + 1; m++)
                    {
                        if (_random.Next(2) != 0)
                        {
                            continue;
                        }
                        tile = Cell(m, j - 1);
                        if (tile.HasTile)
                        {
                            continue;
                        }
                        int num22 = _random.Next(5);
                        if (num9 != -1 && num22 <= 1)
                        {
                            tile = Cell(m - 1, j - 1);
                            if (!DungeonTileLighted(tile.TileType))
                            {
                                PlaceDungeonDecor(m, j - 1, 33, num9);
                            }
                        }
                        if (num22 == 2)
                        {
                            tile = Cell(m - 1, j - 1);
                            if (!DungeonTileLighted(tile.TileType))
                            {
                                PlaceDungeonDecor(m, j - 1, 49);
                            }
                        }
                        if (num22 == 3)
                        {
                            PlaceDungeonDecor(m, j - 1, 50);
                        }
                        if (num22 == 4)
                        {
                            PlaceDungeonDecor(m, j - 1, 103);
                        }
                    }
                    break;
                }
                case 2:
                    PlaceDungeonDecor(num8, j, 105, num10);
                    break;
                case 3:
                    PlaceDungeonDecor(num8, j, 101, style4);
                    break;
                case 4:
                    if (_random.Next(2) == 0)
                    {
                        PlaceDungeonDecor(num8, j, 15, style);
                        Cell(num8, j, true).FrameX += 18;
                        Cell(num8, j - 1, true).FrameX += 18;
                    }
                    else
                    {
                        PlaceDungeonDecor(num8, j, 15, style);
                    }
                    break;
                case 5:
                    if (_random.Next(2) == 0)
                    {
                        PlaceDungeonDecor(num8, j, 79, num11, 1);
                    }
                    else
                    {
                        PlaceDungeonDecor(num8, j, 79, num11, -1);
                    }
                    break;
                case 6:
                    PlaceDungeonDecor(num8, j, 87, num12);
                    break;
                case 7:
                    PlaceDungeonDecor(num8, j, 88, num13);
                    break;
                case 8:
                    PlaceDungeonDecor(num8, j, 89, num14);
                    break;
                case 9:
                    if (_random.Next(2) == 0)
                    {
                        PlaceDungeonDecor(num8, j, 90, num15, 1);
                    }
                    else
                    {
                        PlaceDungeonDecor(num8, j, 90, num15, -1);
                    }
                    break;
                case 10:
                    PlaceDungeonDecor(num8, j, 93, num17);
                    break;
                case 11:
                    PlaceDungeonDecor(num8, j, 100, num16);
                    break;
                case 12:
                    PlaceDungeonDecor(num8, j, 104, num18);
                    break;
                }
            }
            return num;
        }
        private (int tileType, int style) RollDungeonBonePicture()
        {
            int num = _random.Next(2);
            int num2 = 0;
            switch (num)
            {
            case 0:
                num = 240;
                num2 = _random.Next(2);
                switch (num2)
                {
                case 0:
                    num2 = 16;
                    break;
                case 1:
                    num2 = 17;
                    break;
                }
                break;
            case 1:
                num = 241;
                num2 = _random.Next(9);
                break;
            }
            return (num, num2);
        }
        private (int tileType, int style) RollDungeonPicture()
        {
            int num = _random.Next(3);
            int num2 = 0;
            if (num <= 1)
            {
                int maxValue = 7;
                num = 240;
                num2 = _random.Next(maxValue);
                if (num2 == 6)
                {
                    num2 = _random.Next(maxValue);
                }
                switch (num2)
                {
                case 0:
                    num2 = 12;
                    break;
                case 1:
                    num2 = 13;
                    break;
                case 2:
                    num2 = 14;
                    break;
                case 3:
                    num2 = 15;
                    break;
                case 4:
                    num2 = 18;
                    break;
                case 5:
                    num2 = 19;
                    break;
                case 6:
                    num2 = 23;
                    break;
                }
            }
            else if (num == 2)
            {
                num = 242;
                int maxValue2 = 17;
                num2 = _random.Next(maxValue2);
                switch (num2)
                {
                case 14:
                    num2 = 15;
                    break;
                case 15:
                    num2 = 16;
                    break;
                case 16:
                    num2 = 30;
                    break;
                }
            }
            return (num, num2);
        }
        private bool NearDungeonPicture(int x, int y)
        {
            for (int i = x - 4; i <= x + 3; i++)
            {
                for (int j = y - 3; j <= y + 2; j++)
                {
                    if (Cell(i, j).HasTile)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private bool NearDungeonPictureGroup(int x, int y)
        {
            TileSnapshot origin = Cell(x, y);
            if (origin.WallType != 7 && origin.WallType != 8 && origin.WallType != 9)
            {
                for (int i = x - 8; i <= x + 8; i++)
                {
                    for (int j = y - 5; j <= y + 5; j++)
                    {
                        TileSnapshot tile = Cell(i, j);
                        if (tile.HasTile && (tile.TileType == 240 || tile.TileType == 241 || tile.TileType == 242))
                        {
                            return true;
                        }
                    }
                }
            }
            else
            {
                for (int k = x - 15; k <= x + 15; k++)
                {
                    for (int l = y - 10; l <= y + 10; l++)
                    {
                        TileSnapshot tile = Cell(k, l);
                        if (tile.HasTile && (tile.TileType == 240 || tile.TileType == 241 || tile.TileType == 242))
                        {
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        // 地牢装饰检查相邻图格的材料 ID，即使该格已经失活。
        private static bool DungeonTileLighted(ushort type) => type is
            4 or 17 or 19 or 20 or 22 or 26 or 27 or 31 or >= 33 and <= 35 or 37 or 42 or 49 or 58 or 61 or >= 70 and <= 72 or
            76 or 77 or 83 or 84 or 92 or 93 or 95 or 96 or 98 or 100 or 109 or 125 or 126 or 129 or 133 or 140 or
            149 or 160 or 171 or 173 or 174 or 184 or 190 or 204 or 209 or 215 or 237 or 238 or >= 262 and <= 268 or
            270 or 271 or 286 or 302 or >= 316 and <= 318 or 327 or 336 or >= 340 and <= 344 or >= 346 and <= 350 or
            354 or 356 or 370 or 372 or 381 or 390 or 391 or 405 or >= 415 and <= 418 or 429 or 463 or 491 or
            >= 500 and <= 503 or 517 or 519 or 528 or >= 534 and <= 537 or 539 or 540 or 548 or 564 or >= 568 and <= 570 or
            572 or 578 or >= 580 and <= 582 or >= 592 and <= 594 or 597 or 598 or 613 or 614 or 619 or 620 or
            >= 625 and <= 628 or 633 or 634 or 637 or 638 or 646 or 656 or >= 658 and <= 660 or 663 or 667 or
            684 or >= 687 and <= 692;


        private void FrameDungeonPlatform(int x, int y)
        {
            TileSnapshot left = Cell(x - 1, y), right = Cell(x + 1, y);
            int a = Side(left), b = Side(right);
            if (a == -1 && Cell(x - 1, y - 1) is { HasTile: true, TileType: 19, Slope: 1 }) a = 19;
            if (b == -1 && Cell(x + 1, y - 1) is { HasTile: true, TileType: 19, Slope: 2 }) b = 19;
            if (a == 19 && left.Slope == 2 && b != 19) b = -1;
            if (b == 19 && right.Slope == 1 && a != 19) a = -1;
            int frame = (a, b) switch
            {
                (19, 19) => (left.Slope == 2, right.Slope == 1) switch { (true,true) => 252, (true,false) => 216, (false,true) => 234, _ => 0 },
                (19, -1) => left.Slope == 2 ? 270 : 18, (-1, 19) => right.Slope == 1 ? 288 : 36,
                (_, 19) => 54, (19, _) => 72, (-1, -1) => 90, (_, -1) => 108, (-1, _) => 126, _ => 90
            };
            if (Cell(x, y).FrameX != frame) Cell(x, y, true).FrameX = (short)frame;
            int Side(TileSnapshot tile) => !tile.HasTile ? -1 : _settings.StructureRules.IsPlatform(tile.TileType)
                ? (tile.HalfBlock ? -1 : 19) : tile.TileType != _crackedType && SolidGenerationMaterial(tile.TileType) ? tile.TileType : -1;
        }

        private bool DungeonSwitchVisible((int X, int Y) start, (int X, int Y) end)
        {
            (int x, int y) = start;
            bool clear = true;
            while (clear && (x != end.X || y != end.Y))
            {
                if (Math.Abs(x - end.X) > Math.Abs(y - end.Y))
                {
                    x += Math.Sign(end.X - x);
                    clear = !SolidCell(x, y - 1) || !SolidCell(x, y + 1);
                }
                else
                {
                    y += Math.Sign(end.Y - y);
                    clear = !SolidCell(x - 1, y) || !SolidCell(x + 1, y);
                }
                TileSnapshot tile = Cell(x, y);
                clear &= !tile.HasTile || tile.Inactive || tile.TileType == _crackedType || !SolidGenerationMaterial(tile.TileType);
            }
            return clear;
        }

        private bool PlaceDungeonDartTrap(int x, int y)
        {
            if (x * (long)x + y * (long)y < 10000) return false;
            bool deep = false;
            while (!TrapSolid(x, y))
            {
                if (++y > _settings.Height - 10) return false;
                deep |= y >= _settings.Height - 300;
            }
            y--;
            if (deep || x < 3 || x >= _settings.Width - 3 || y < 3 || y >= _settings.Height - 3) return false;
            TileSnapshot plate = Cell(x, y);
            if (plate.WallType == 87 || (plate.LiquidAmount > 0 && plate.LiquidType == LiquidID.Lava)) return false;
            if (!_region.StructureNoTraps)
                for (int col = Math.Max(0, x - 20); col <= Math.Min(_settings.Width - 1, x + 20); col++)
                    for (int row = Math.Max(0, y - 20); row <= Math.Min(_settings.Height - 1, y + 20); row++)
                        if (Cell(col, row) is { HasTile: true, TileType: 70 }) return false;
            for (int col = x - 1; col <= x + 1; col++)
                for (int row = y - 2; row <= y; row++)
                    if (Cell(col,row) is { HasTile: true, Inactive: false }) return false;
            if (Cell(x, y + 1).TileType is 48 or 232) return false;
            int dartY = y - _random.Next(3), left = x, right = x;
            while (left >= 0 && !TrapSolid(left, dartY) && Cell(left, dartY).TileType is not (481 or 482 or 483)) left--;
            while (right < _settings.Width && !TrapSolid(right, dartY) && Cell(right, dartY).TileType is not (481 or 482 or 483)) right++;
            if (left < 0 || right >= _settings.Width) return false;
            bool leftFits = Fits(left), rightFits = Fits(right);
            if (!leftFits && !rightFits) return false;
            bool useRight = rightFits && (!leftFits || _random.Next(2) == 0);
            int dartX = useRight ? right : left;
            if (Cell(dartX,dartY).TileType == 190) return false;
            PlaceDungeonDecor(x,y,135,plate.WallType != 0 ? 2 : _random.Next(2,4));
            ref TileSnapshot dart = ref Cell(dartX,dartY,true);
            if (dart.HasTile)
            {
                dart.HasTile = dart.HalfBlock = dart.Inactive = dart.InvisibleBlock = dart.FullbrightBlock = false;
                dart.TileType = dart.TileColor = dart.TileFrameNumber = 0;
                dart.FrameX = dart.FrameY = -1;
                FrameDungeonSquare(dartX,dartY);
            }
            PlaceDungeonDecor(dartX,dartY,137);
            if (!useRight) dart.FrameX += 18;
            while (x != dartX || y != dartY)
            {
                Cell(x,y,true).WireRed = true;
                x += Math.Sign(dartX - x);
                Cell(x,y,true).WireRed = true;
                y += Math.Sign(dartY - y);
                Cell(x,y,true).WireRed = true;
            }
            return true;
            bool TrapSolid(int col, int row) => SolidCell(col,row) && (!_region.StructureNoTraps || Cell(col,row).TileType != 138);
            bool Fits(int col) => Math.Abs(col-x) is > 5 and < 50 && TrapSolid(col,dartY+1) &&
                Cell(col,dartY).TileType is not (10 or 48) && Cell(col,dartY+1).TileType is not (10 or 48);
        }

        private void FrameDungeonSquare(int x, int y)
        {
            // 地形变帧会递归到沙漠物件，拆除失去支撑的物件时仍需沿用结构刷帧规则。
            bool previousMode = FramingStructureObjects;
            FramingStructureObjects = true;
            for (int col = x - 1; col <= x + 1; col++)
                for (int row = y - 1; row <= y + 1; row++)
                {
                    TileSnapshot tile = Cell(col,row);
                    if (tile.HasTile && _settings.StructureRules.IsFrameImportant(tile.TileType) && tile.LiquidAmount > 0 &&
                        !tile.CheckingLiquid && !BlocksQuickWater(tile) && LiquidCount < ActiveLiquidLimit + BufferedLiquidLimit)
                    {
                        Cell(col, row, true).CheckingLiquid = true;
                        ChunkCoord owner = _geometry.GetChunkCoord(col, row);
                        if (!Water.TryGetValue(owner, out List<(int, int, int)>? queue)) Water.Add(owner, queue = new());
                        queue.Add((col, row, LiquidCount++));
                    }
                    if (tile is { HasTile: true, TileType: 19, HalfBlock: false, Slope: 0 }) FrameDungeonPlatform(col,row);
                    else if (tile is { HasTile: true, TileType: 135 } && !Cell(col, row + 1).HasTile)
                    {
                        // 箭头替换支撑砖前有一次空格刷帧，母本 Check1x1 在这里拆除压力板。
                        ref TileSnapshot plate = ref Cell(col, row, true);
                        plate.HasTile = plate.HalfBlock = plate.Inactive = plate.InvisibleBlock = plate.FullbrightBlock = false;
                        plate.TileType = plate.TileColor = plate.TileFrameNumber = 0;
                        plate.FrameX = plate.FrameY = -1;
                        FrameDungeonSquare(col, row);
                    }
                    else if (tile is { HasTile: true, TileType: 136 })
                    {
                        TileSnapshot below = Cell(col, row + 1), left = Cell(col - 1, row), right = Cell(col + 1, row);
                        bool Supports(TileSnapshot support) => support.HasTile && !support.Inactive && !support.HalfBlock && support.TileType != _crackedType &&
                            SolidGenerationMaterial(support.TileType) && _settings.StructureRules.AllowsAttachment(support.TileType);
                        bool SideSupport(int at, TileSnapshot side) => side.HasTile && !side.Inactive && (TileID.Sets.IsBeam[side.TileType] ||
                            TileID.Sets.IsATreeTrunk[side.TileType] && Cell(at, row - 1) is { HasTile: true, Inactive: false } above && TileID.Sets.IsATreeTrunk[above.TileType] &&
                            Cell(at, row + 1) is { HasTile: true, Inactive: false } under && TileID.Sets.IsATreeTrunk[under.TileType]);
                        short frame = 54;
                        if (Supports(below) && below.Slope is 0 or 3 or 4) frame = 0;
                        else if (Supports(left) && left.Slope is 0 or 2 or 4 || SideSupport(col - 1, left)) frame = 18;
                        else if (Supports(right) && right.Slope is 0 or 1 or 3 || SideSupport(col + 1, right)) frame = 36;
                        if (tile.FrameX != frame) Cell(col, row, true).FrameX = frame;
                    }
                    else FrameHellNeighbor(col, row, 0, col == x && row == y, underworld: true);
                }
            FramingStructureObjects = previousMode;
        }

        private void PlaceDungeonDecor(int x, int y, int type, int style = 0, int direction = -1)
        {
            bool direct = type is 34 or 42 or 79 or 90;
            bool hanging = type is 34 or 42 or 91;
            bool picture = type is 240 or 241 or 242;
            ref TileSnapshot anchor = ref Cell(x, y);
            if (!direct && TileID.Sets.ResetsHalfBrickPlacementAttempt[type] && (!anchor.HasTile || !_settings.StructureRules.IsFrameImportant(anchor.TileType)))
            {
                Cell(x,y,true);
                anchor.HalfBlock = false;
                anchor.FrameX = anchor.FrameY = 0;
            }
            (int left, int top, int width, int height, int frameX, int frameY) = type switch
            {
                13 or 49 or 50 or 136 or 137 => (x,y,1,1,0,0), 135 => (x,y,1,1,0,18*style),
                14 or 87 or 88 or 89 => (x-1,y-1,3,2,54*style,0), 15 => (x,y-1,1,2,0,40*style),
                18 or 103 => (x,y,2,1,36*style,0), 33 => (x,y,1,1,0,22*style),
                34 => (x-1,y,3,3,0,54*style), 42 => (x,y,1,2,0,36*style),
                79 or 90 => (x-1,y-1,4,2,direction == 1 ? 72 : 0,36*style), 91 => (x,y,1,3,18*style,0),
                93 => (x,y-2,1,3,0,54*style), 100 => (x-1,y-1,2,2,0,36*style),
                101 => (x-1,y-3,3,4,54*style,0), 104 => (x,y-4,2,5,36*style,0), 105 => (x,y-2,2,3,36*style,0),
                240 => (x-1,y-1,3,3,54*(style%36),54*(style/36)), 241 => (x-1,y-1,4,3,0,54*style),
                242 => (x-2,y-2,6,4,108*(style/27),72*(style%27)), 354 or 355 => (x-1,y-2,3,3,54*style,0),
                _ => throw new ArgumentOutOfRangeException(nameof(type))
            };
            bool valid = true;
            for (int col = left; col < left + width; col++)
            {
                for (int row = top; row < top + height; row++)
                {
                    TileSnapshot tile = Cell(col,row);
                    valid &= (!tile.HasTile || (type == 42 && row == top) || type == 137)
                        && (!picture || tile.WallType != 0) && (type != 93 || tile.LiquidAmount == 0);
                }
                if (picture || hanging || type is 136 or 137) continue;
                TileSnapshot floor = Cell(col,y+1);
                bool table = floor.HasTile && !floor.Inactive && (floor.TileType is 14 or 18 or 19 or 87 or 88 or 101);
                if (type is 93 or 354 or 355)
                {
                    bool platform = _settings.StructureRules.IsPlatform(floor.TileType);
                    valid &= floor.HasTile && !floor.Inactive && !floor.HalfBlock
                        && (floor.Slope == 0 || (platform && floor.Slope is 1 or 2))
                        && (platform || floor.TileType != _crackedType && SolidGenerationMaterial(floor.TileType));
                }
                else
                {
                    valid &= type is 13 or 33 or 49 or 50 or 103 ? table : StructureSupport(col,y+1) || (type == 100 && table);
                }
            }
            if (hanging) valid &= Cell(x,y-1) is { HasTile: true, Inactive: false } ceiling && ceiling.TileType != _crackedType && SolidGenerationMaterial(ceiling.TileType);
            if (type == 136) valid &= anchor.WallType != 0 || SolidCell(x-1,y) || SolidCell(x+1,y) || SolidCell(x,y+1);
            if (valid && type == 88) valid = ReserveHellDresser(left,top);
            if (valid)
            {
                if (type == 50) frameX = 18 * _random.Next(5);
                for (int col = left; col < left + width; col++)
                    for (int row = top; row < top + height; row++)
                    {
                        ref TileSnapshot tile = ref Cell(col,row,true);
                        tile.HasTile = true;
                        tile.TileType = (ushort)type;
                        tile.FrameX = (short)(frameX + 18*(col-left));
                        tile.FrameY = (short)(frameY + 18*(row-top));
                    }
            }
            if (!direct && !picture && type is not (100 or 137) && (type != 136 || valid)) FrameDungeonSquare(x,y);
            if (!direct && anchor.HasTile) FrameDungeonSquare(x,y);
        }
    }
}
