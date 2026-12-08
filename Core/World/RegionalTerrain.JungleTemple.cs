using System;
using System.Drawing;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal (GlobalTilePosition TopLeft, GlobalTilePosition BottomRight, int Rooms, GlobalTilePosition Altar)? TempleState { get; private set; }

    private sealed partial class BatchField
    {
        internal Point TempleOrigin { get; private set; }
        internal Rectangle TempleBounds { get; private set; }
        internal Rectangle TempleWriteBounds { get; private set; }
        internal int TempleRooms { get; private set; }
        internal int TempleAltarX { get; private set; }
        internal int TempleAltarY { get; private set; }

        private void GenerateJungleTemple(int dungeonX)
        {
            int num = 0;
            long num2 = 0L;
            double num3 = 0.25;
            bool flag = false;
            while (true)
            {
                int num4 = (int)_region._rockLayer;
                int num5 = _settings.Height - 500;
                if (num4 > num5 - 1)
                {
                    num4 = num5 - 1;
                }
                int num6 = _random.Next(num4, num5);
                int x = (int)(((_random.NextDouble() * num3 + 0.1) * (double)(-_settings.DungeonSide) + 0.5) * (double)_settings.Width);
                if (_settings.Remix)
                {
                    if (_settings.NotTheBees)
                    {
                        x = ((_settings.DungeonSide <= 0) ? _random.Next((int)((double)_settings.Width * 0.6), (int)((double)_settings.Width * 0.8)) : _random.Next((int)((double)_settings.Width * 0.2), (int)((double)_settings.Width * 0.4)));
                    }
                    else
                    {
                        x = _random.Next((int)((double)_settings.Width * 0.2), (int)((double)_settings.Width * 0.8));
                        while ((double)x > (double)_settings.Width * 0.4 && (double)x < (double)_settings.Width * 0.6)
                        {
                            x = _random.Next((int)((double)_settings.Width * 0.2), (int)((double)_settings.Width * 0.8));
                        }
                    }
                    while (Cell(x, num6).HasTile || Cell(x, num6).WallType > 0 || (double)num6 > _region._worldSurface - 5.0)
                    {
                        num6--;
                    }
                    num6++;
                    if (Cell(x, num6).HasTile && (Cell(x, num6).TileType == 60 || Cell(x, num6).TileType == 59))
                    {
                        // 引擎 IL_0299 按 row < 10 遍历，IL_02a5 比较 col <= unchecked(col + 10)。
                        // 空行区间的外层循环没有副作用；非空时横向必达 Tilemap 的越界异常。
                        if (num6 - 10 < 10) throw new IndexOutOfRangeException("Jungle Temple Remix scan exceeds the tilemap bounds.");
                        flag = true;
                        num6 -= 10 + _random.Next(10);
                        MakeTemple(x, num6);
                        break;
                    }
                }
                else if (Cell(x, num6).HasTile && Cell(x, num6).TileType == 60)
                {
                    flag = true;
                    MakeTemple(x, num6);
                    break;
                }
                if (num2++ > 2000000)
                {
                    if (num3 == 0.35)
                    {
                        num++;
                        if (num > 10)
                        {
                            break;
                        }
                    }
                    num3 = Math.Min(0.35, num3 + 0.05);
                    num2 = 0L;
                }
            }
            if (!flag)
            {
                int x2 = _settings.Width - dungeonX;
                int y = (int)_region._rockLayer + 100;
                if (_settings.Remix)
                {
                    x2 = (_settings.NotTheBees ? ((_settings.DungeonSide > 0) ? ((int)((double)_settings.Width * 0.3)) : ((int)((double)_settings.Width * 0.7))) : ((_settings.DungeonSide > 0) ? ((int)((double)_settings.Width * 0.4)) : ((int)((double)_settings.Width * 0.6))));
                }
                MakeTemple(x2, y);
            }
        }

        private void CleanTempleBrick(int x, int y)
        {
            TileSnapshot right = Cell(x + 1, y), left = Cell(x - 1, y);
            TileSnapshot below = Cell(x, y + 1), above = Cell(x, y - 1);
            TileSnapshot center = Cell(x, y);
            int num = 0;
            if (right.HasTile && right.TileType == 226)
            {
                num++;
            }
            if (left.HasTile && left.TileType == 226)
            {
                num++;
            }
            if (below.HasTile && below.TileType == 226)
            {
                num++;
            }
            if (above.HasTile && above.TileType == 226)
            {
                num++;
            }
            if (center.HasTile && center.TileType == 226)
            {
                if (num <= 1)
                {
                    ref TileSnapshot editedTile = ref Cell(x, y, true);
                    editedTile.HasTile = false;
                    editedTile.WallType = 87;
                }
            }
            else if (!center.HasTile && num == 3)
            {
                ref TileSnapshot editedTile = ref Cell(x, y, true);
                editedTile.HasTile = true;
                editedTile.TileType = 226;
                editedTile.LiquidAmount = 0;
                if (editedTile.LiquidKind == LiquidKind.Water) editedTile.LiquidKind = LiquidKind.None;
                editedTile.Slope = 0;
                editedTile.HalfBlock = false;
            }
        }

        private (double X, double Y) CarveTemplePath((double X, double Y) templePath, int destX, int destY)
        {

            int num = (int)templePath.X;
            int num2 = (int)templePath.Y;
            int num3 = _random.Next(5, 20);
            int num4 = _random.Next(2, 5);
            while (num3 > 0 && (num != destX || num2 != destY))
            {
                num3--;
                if (num > destX)
                {
                    num--;
                }
                if (num < destX)
                {
                    num++;
                }
                if (num2 > destY)
                {
                    num2--;
                }
                if (num2 < destY)
                {
                    num2++;
                }
                for (int i = num - num4; i < num + num4; i++)
                {
                    for (int j = num2 - num4; j < num2 + num4; j++)
                    {
                        ref TileSnapshot editedTile = ref Cell(i, j, true);
                        editedTile.HasTile = false;
                        editedTile.WallType = 87;
                    }
                }
            }
            return ((double)num, (double)num2);
        }

        private void FillOuterTemple(int x, int y)
        {
            TileSnapshot center = Cell(x, y);
            if ((center.HasTile & (center.TileType == 226)) || center.WallType == 87)
            {
                return;
            }
            int num = 6;
            for (int i = x - num; i <= x + num; i++)
            {
                for (int j = y - num; j <= y + num; j++)
                {
                    TileSnapshot tile = Cell(i, j);
                    if (!tile.HasTile && tile.WallType == 87)
                    {
                        i = x;
                        j = y;
                        {
                            ref TileSnapshot editedTile = ref Cell(i, j, true);
                            editedTile.HasTile = true;
                            editedTile.TileType = 226;
                            editedTile.LiquidAmount = 0;
                            if (editedTile.LiquidKind == LiquidKind.Water) editedTile.LiquidKind = LiquidKind.None;
                            editedTile.Slope = 0;
                            editedTile.HalfBlock = false;
                        }
                        return;
                    }
                }
            }
        }

        private void PlaceTempleDoor(int x, int y)
        {
            if (!Cell(x, y).HasTile)
            {
                TileSnapshot upper = Cell(x, y - 3), lower = Cell(x, y + 3);
                bool up = !Cell(x, y - 1).HasTile && !Cell(x, y - 2).HasTile && upper.HasTile && IsJunglePassSolid(upper.TileType);
                bool down = !Cell(x, y + 1).HasTile && !Cell(x, y + 2).HasTile && lower.HasTile && IsJunglePassSolid(lower.TileType);
                if (up || down)
                {
                    int top = up ? y - 2 : y;
                    TileSnapshot ceiling = Cell(x, top - 1);
                    if (ceiling.HasTile && !ceiling.Inactive && IsJunglePassSolid(ceiling.TileType) && SolidJungleCell(x, top + 3))
                    {
                        for (int dy = 0; dy < 3; dy++)
                        {
                            ref TileSnapshot door = ref Cell(x, top + dy, true);
                            door.HasTile = true;
                            door.TileType = 10;
                            door.FrameY = (short)(11 * 54 + dy * 18);
                            door.FrameX = (short)(_random.Next(3) * 18);
                        }
                    }
                    FrameJungleNeighbors(x, y);
                    if (Cell(x, y).HasTile) FrameJungleNeighbors(x, y);
                }
            }
        }

        private void MakeTemple(int x, int y)
        {

            double worldScale = _settings.Width / 4200.0;
            int roomCount = _random.Next((int)(worldScale * 10.0), (int)(worldScale * 16.0));
            if (_settings.Drunk)
            {
                roomCount *= 3;
            }
            else if (_settings.Good)
            {
                roomCount *= 3;
            }
            else if (_settings.Remix)
            {
                roomCount *= 2;
            }
            Rectangle[] rooms = new Rectangle[roomCount];
            int direction = 1;
            if (_random.Next(2) == 0)
            {
                direction = -1;
            }
            int initialDirection = direction;
            int startX = x;
            int startY = y;
            TempleOrigin = new Point(x, y);
            int lastX = x;
            int lastY = y;
            int rowLength = _random.Next(1, 3);
            int roomsOnRow = 0;
            Rectangle room = default;
            for (int i = 0; i < roomCount; i++)
            {
                roomsOnRow++;
                int nextDirection = direction;
                int roomX = lastX;
                int roomY = lastY;
                bool flag = true;
                int roomWidth = 0;
                int roomHeight = 0;
                int gap = -10;
                room = new Rectangle(roomX - roomWidth / 2, roomY - roomHeight / 2, roomWidth, roomHeight);
                while (flag)
                {
                    roomX = lastX;
                    roomY = lastY;
                    roomWidth = _random.Next(25, 50);
                    roomHeight = _random.Next(20, 35);
                    if (roomHeight > roomWidth)
                    {
                        roomHeight = roomWidth;
                    }
                    if (i == roomCount - 1)
                    {
                        roomWidth = _random.Next(55, 65);
                        roomHeight = _random.Next(45, 50);
                        if (roomHeight > roomWidth)
                        {
                            roomHeight = roomWidth;
                        }
                        roomWidth = (int)((double)roomWidth * 1.6);
                        roomHeight = (int)((double)roomHeight * 1.35);
                        roomY += _random.Next(5, 10);
                    }
                    if (roomsOnRow > rowLength)
                    {
                        roomY += _random.Next(roomHeight + 1, roomHeight + 3) + gap;
                        roomX += _random.Next(-5, 6);
                        nextDirection = direction * -1;
                    }
                    else
                    {
                        roomX += (_random.Next(roomWidth + 1, roomWidth + 3) + gap) * nextDirection;
                        roomY += _random.Next(-5, 6);
                    }
                    flag = false;
                    room = new Rectangle(roomX - roomWidth / 2, roomY - roomHeight / 2, roomWidth, roomHeight);
                    for (int j = 0; j < i; j++)
                    {
                        if (room.IntersectsWith(rooms[j]))
                        {
                            flag = true;
                        }
                        if (_random.Next(100) == 0)
                        {
                            gap++;
                        }
                    }
                }
                if (roomsOnRow > rowLength)
                {
                    rowLength++;
                    roomsOnRow = 1;
                }
                rooms[i] = room;
                direction = nextDirection;
                lastX = roomX;
                lastY = roomY;
            }
            for (int k = 0; k < roomCount; k++)
            {
                for (int l = 0; l < 2; l++)
                {
                    for (int m = 0; m < roomCount; m++)
                    {
                        for (int n = 0; n < 2; n++)
                        {
                            int num17 = rooms[k].X;
                            if (l == 1)
                            {
                                num17 += rooms[k].Width - 1;
                            }
                            int num18 = rooms[k].Y;
                            int num19 = num18 + rooms[k].Height;
                            int num20 = rooms[m].X;
                            if (n == 1)
                            {
                                num20 += rooms[m].Width - 1;
                            }
                            int y2 = rooms[m].Y;
                            int num21 = y2 + rooms[m].Height;
                            while (num17 != num20 || num18 != y2 || num19 != num21)
                            {
                                if (num17 < num20)
                                {
                                    num17++;
                                }
                                if (num17 > num20)
                                {
                                    num17--;
                                }
                                if (num18 < y2)
                                {
                                    num18++;
                                }
                                if (num18 > y2)
                                {
                                    num18--;
                                }
                                if (num19 < num21)
                                {
                                    num19++;
                                }
                                if (num19 > num21)
                                {
                                    num19--;
                                }
                                int x2 = num17;
                                for (int num22 = num18; num22 < num19; num22++)
                                {
                                    ref TileSnapshot editedTile = ref Cell(x2, num22, true);
                                    editedTile.HasTile = true;
                                    editedTile.TileType = 226;
                                    editedTile.LiquidAmount = 0;
                                    if (editedTile.LiquidKind == LiquidKind.Water) editedTile.LiquidKind = LiquidKind.None;
                                    editedTile.Slope = 0;
                                    editedTile.HalfBlock = false;
                                }
                            }
                        }
                    }
                }
            }
            for (int num23 = 0; num23 < roomCount; num23++)
            {
                for (int num24 = rooms[num23].X; num24 < rooms[num23].X + rooms[num23].Width; num24++)
                {
                    for (int num25 = rooms[num23].Y; num25 < rooms[num23].Y + rooms[num23].Height; num25++)
                    {
                        ref TileSnapshot editedTile = ref Cell(num24, num25, true);
                        editedTile.HasTile = true;
                        editedTile.TileType = 226;
                        editedTile.LiquidAmount = 0;
                        if (editedTile.LiquidKind == LiquidKind.Water) editedTile.LiquidKind = LiquidKind.None;
                        editedTile.Slope = 0;
                        editedTile.HalfBlock = false;
                    }
                }
                int x3 = rooms[num23].X;
                int num26 = x3 + rooms[num23].Width;
                int y3 = rooms[num23].Y;
                int num27 = y3 + rooms[num23].Height;
                x3 += _random.Next(3, 8);
                num26 -= _random.Next(3, 8);
                y3 += _random.Next(3, 8);
                num27 -= _random.Next(3, 8);
                int num28 = x3;
                int num29 = num26;
                int num30 = y3;
                int num31 = num27;
                int num32 = (x3 + num26) / 2;
                int num33 = (y3 + num27) / 2;
                for (int num34 = x3; num34 < num26; num34++)
                {
                    for (int num35 = y3; num35 < num27; num35++)
                    {
                        if (_random.Next(20) == 0)
                        {
                            num30 += _random.Next(-1, 2);
                        }
                        if (_random.Next(20) == 0)
                        {
                            num31 += _random.Next(-1, 2);
                        }
                        if (_random.Next(20) == 0)
                        {
                            num28 += _random.Next(-1, 2);
                        }
                        if (_random.Next(20) == 0)
                        {
                            num29 += _random.Next(-1, 2);
                        }
                        if (num28 < x3)
                        {
                            num28 = x3;
                        }
                        if (num29 > num26)
                        {
                            num29 = num26;
                        }
                        if (num30 < y3)
                        {
                            num30 = y3;
                        }
                        if (num31 > num27)
                        {
                            num31 = num27;
                        }
                        if (num28 > num32)
                        {
                            num28 = num32;
                        }
                        if (num29 < num32)
                        {
                            num29 = num32;
                        }
                        if (num30 > num33)
                        {
                            num30 = num33;
                        }
                        if (num31 < num33)
                        {
                            num31 = num33;
                        }
                        if (num34 >= num28 && num34 < num29 && num35 >= num30 && num35 <= num31)
                        {
                            ref TileSnapshot editedTile = ref Cell(num34, num35, true);
                            editedTile.HasTile = false;
                            editedTile.WallType = 87;
                        }
                    }
                }
                for (int num36 = num27; num36 > y3; num36--)
                {
                    for (int num37 = num26; num37 > x3; num37--)
                    {
                        if (_random.Next(20) == 0)
                        {
                            num30 += _random.Next(-1, 2);
                        }
                        if (_random.Next(20) == 0)
                        {
                            num31 += _random.Next(-1, 2);
                        }
                        if (_random.Next(20) == 0)
                        {
                            num28 += _random.Next(-1, 2);
                        }
                        if (_random.Next(20) == 0)
                        {
                            num29 += _random.Next(-1, 2);
                        }
                        if (num28 < x3)
                        {
                            num28 = x3;
                        }
                        if (num29 > num26)
                        {
                            num29 = num26;
                        }
                        if (num30 < y3)
                        {
                            num30 = y3;
                        }
                        if (num31 > num27)
                        {
                            num31 = num27;
                        }
                        if (num28 > num32)
                        {
                            num28 = num32;
                        }
                        if (num29 < num32)
                        {
                            num29 = num32;
                        }
                        if (num30 > num33)
                        {
                            num30 = num33;
                        }
                        if (num31 < num33)
                        {
                            num31 = num33;
                        }
                        if (num37 >= num28 && num37 < num29 && num36 >= num30 && num36 <= num31)
                        {
                            ref TileSnapshot editedTile = ref Cell(num37, num36, true);
                            editedTile.HasTile = false;
                            editedTile.WallType = 87;
                        }
                    }
                }
            }
            (double X, double Y) path;
            path = ((double)startX, (double)startY);
            for (int num38 = 0; num38 < roomCount; num38++)
            {
                Rectangle targetRoom = rooms[num38];
                targetRoom.X += 8;
                targetRoom.Y += 8;
                targetRoom.Width -= 16;
                targetRoom.Height -= 16;
                bool flag2 = true;
                while (flag2)
                {
                    int num39 = _random.Next(targetRoom.X, targetRoom.X + targetRoom.Width);
                    int num40 = _random.Next(targetRoom.Y, targetRoom.Y + targetRoom.Height);
                    if (num38 == roomCount - 1)
                    {
                        num39 = targetRoom.X + targetRoom.Width / 2 + _random.Next(-10, 10);
                        num40 = targetRoom.Y + targetRoom.Height / 2 + _random.Next(-10, 10);
                    }
                    path = CarveTemplePath(path, num39, num40);
                    if (path.X == (double)num39 && path.Y == (double)num40)
                    {
                        flag2 = false;
                    }
                }
                if (num38 >= roomCount - 1)
                {
                    continue;
                }
                if (_random.Next(3) != 0)
                {
                    int num41 = num38 + 1;
                    if (rooms[num41].Y >= rooms[num38].Y + rooms[num38].Height)
                    {
                        targetRoom.X = rooms[num41].X;
                        if (num38 == 0)
                        {
                            if (direction > 0)
                            {
                                targetRoom.X += (int)((double)rooms[num41].Width * 0.8);
                            }
                            else
                            {
                                targetRoom.X += (int)((double)rooms[num41].Width * 0.2);
                            }
                        }
                        else if (rooms[num41].X < rooms[num38].X)
                        {
                            targetRoom.X += (int)((double)rooms[num41].Width * 0.2);
                        }
                        else
                        {
                            targetRoom.X += (int)((double)rooms[num41].Width * 0.8);
                        }
                        targetRoom.Y = rooms[num41].Y;
                    }
                    else
                    {
                        targetRoom.X = (rooms[num38].X + rooms[num38].Width / 2 + rooms[num41].X + rooms[num41].Width / 2) / 2;
                        targetRoom.Y = (int)((double)rooms[num41].Y + (double)rooms[num41].Height * 0.8);
                    }
                    int x4 = targetRoom.X;
                    int y4 = targetRoom.Y;
                    flag2 = true;
                    while (flag2)
                    {
                        int num42 = _random.Next(x4 - 6, x4 + 7);
                        int num43 = _random.Next(y4 - 6, y4 + 7);
                        path = CarveTemplePath(path, num42, num43);
                        if (path.X == (double)num42 && path.Y == (double)num43)
                        {
                            flag2 = false;
                        }
                    }
                    continue;
                }
                int num44 = num38 + 1;
                int num45 = (rooms[num38].X + rooms[num38].Width / 2 + rooms[num44].X + rooms[num44].Width / 2) / 2;
                int num46 = (rooms[num38].Y + rooms[num38].Height / 2 + rooms[num44].Y + rooms[num44].Height / 2) / 2;
                flag2 = true;
                while (flag2)
                {
                    int num47 = _random.Next(num45 - 6, num45 + 7);
                    int num48 = _random.Next(num46 - 6, num46 + 7);
                    path = CarveTemplePath(path, num47, num48);
                    if (path.X == (double)num47 && path.Y == (double)num48)
                    {
                        flag2 = false;
                    }
                }
            }
            int left = _settings.Width - 20;
            int right = 20;
            int top = _settings.Height - 20;
            int bottom = 20;
            for (int num53 = 0; num53 < roomCount; num53++)
            {
                if (rooms[num53].X < left)
                {
                    left = rooms[num53].X;
                }
                if (rooms[num53].X + rooms[num53].Width > right)
                {
                    right = rooms[num53].X + rooms[num53].Width;
                }
                if (rooms[num53].Y < top)
                {
                    top = rooms[num53].Y;
                }
                if (rooms[num53].Y + rooms[num53].Height > bottom)
                {
                    bottom = rooms[num53].Y + rooms[num53].Height;
                }
            }
            left -= 10;
            right += 10;
            top -= 10;
            bottom += 10;
            for (int num54 = left; num54 < right; num54++)
            {
                for (int num55 = top; num55 < bottom; num55++)
                {
                    FillOuterTemple(num54, num55);
                }
            }
            for (int num56 = right; num56 >= left; num56--)
            {
                for (int num57 = top; num57 < bottom / 2; num57++)
                {
                    FillOuterTemple(num56, num57);
                }
            }
            for (int num58 = top; num58 < bottom; num58++)
            {
                for (int num59 = left; num59 < right; num59++)
                {
                    FillOuterTemple(num59, num58);
                }
            }
            for (int num60 = bottom; num60 >= top; num60--)
            {
                for (int num61 = left; num61 < right; num61++)
                {
                    FillOuterTemple(num61, num60);
                }
            }
            int num62 = startY;
            direction = -initialDirection;
            (double X, double Y) entrance;
            entrance = ((double)startX, (double)startY);
            int num63 = _random.Next(2, 5);
            bool flag3 = true;
            int num64 = 0;
            int num65 = _random.Next(9, 14);
            while (flag3)
            {
                num64++;
                if (num64 >= num65)
                {
                    num64 = 0;
                    entrance.Y -= 1.0;
                }
                entrance.X += direction;
                int x5 = (int)entrance.X;
                flag3 = false;
                for (int num66 = (int)entrance.Y - num63; (double)num66 < entrance.Y + (double)num63; num66++)
                {
                    TileSnapshot snapshot = Cell(x5, num66);
                    if (snapshot.WallType == 87 || (snapshot.HasTile && snapshot.TileType == 226))
                    {
                        flag3 = true;
                    }
                    if (snapshot.HasTile && snapshot.TileType == 226)
                    {
                        if (num66 > num62)
                        {
                            num62 = num66;
                        }
                        {
                            ref TileSnapshot editedTile = ref Cell(x5, num66, true);
                            editedTile.HasTile = false;
                            editedTile.WallType = 87;
                        }
                    }
                }
            }
            num62 += 2;
            int num67 = startX;
            int num68 = startY;
            while (!Cell(num67, num68).HasTile)
            {
                num68++;
                if (num68 >= num62)
                {
                    num68 = num62;
                    Cell(num67, num68, true) = default;
                    {
                        ref TileSnapshot editedTile = ref Cell(num67, num68, true);
                        editedTile.HasTile = true;
                        editedTile.TileType = 226;
                    }
                    break;
                }
            }
            num68 -= 4;
            int num69 = num68;
            TileSnapshot tile = Cell(num67, num69);
            while ((tile.HasTile && tile.TileType == 226) || tile.WallType == 87)
            {
                num69--;
                tile = Cell(num67, num69);
            }
            num69 += 2;
            for (int num70 = num67 - 1; num70 <= num67 + 1; num70++)
            {
                for (int num71 = num69; num71 <= num68; num71++)
                {
                    ref TileSnapshot editedTile = ref Cell(num70, num71, true);
                    editedTile.HasTile = true;
                    editedTile.TileType = 226;
                    editedTile.LiquidAmount = 0;
                    if (editedTile.LiquidKind == LiquidKind.Water) editedTile.LiquidKind = LiquidKind.None;
                    editedTile.Slope = 0;
                    editedTile.HalfBlock = false;
                }
            }
            for (int num72 = num67 - 4; num72 <= num67 + 4; num72++)
            {
                for (int num73 = num68 - 1; num73 < num68 + 3; num73++)
                {
                    ref TileSnapshot editedTile = ref Cell(num72, num73, true);
                    editedTile.HasTile = false;
                    editedTile.WallType = 87;
                }
            }
            for (int num74 = num67 - 1; num74 <= num67 + 1; num74++)
            {
                for (int num75 = num68 - 5; num75 <= num68 + 8; num75++)
                {
                    ref TileSnapshot editedTile = ref Cell(num74, num75, true);
                    editedTile.HasTile = true;
                    editedTile.TileType = 226;
                    editedTile.LiquidAmount = 0;
                    if (editedTile.LiquidKind == LiquidKind.Water) editedTile.LiquidKind = LiquidKind.None;
                    editedTile.Slope = 0;
                    editedTile.HalfBlock = false;
                }
            }
            for (int num76 = num67 - 3; num76 <= num67 + 3; num76++)
            {
                for (int num77 = num68 - 2; num77 < num68 + 3; num77++)
                {
                    if (num77 >= num68 || num76 < startX - 1 || num76 > startX + 1)
                    {
                        ref TileSnapshot editedTile = ref Cell(num76, num77, true);
                        editedTile.HasTile = false;
                        editedTile.WallType = 87;
                    }
                }
            }
            PlaceTempleDoor(num67, num68);
            for (int num78 = left; num78 < right; num78++)
            {
                for (int num79 = top; num79 < bottom; num79++)
                {
                    CleanTempleBrick(num78, num79);
                }
            }
            for (int num80 = bottom; num80 >= top; num80--)
            {
                for (int num81 = right; num81 >= left; num81--)
                {
                    CleanTempleBrick(num81, num80);
                }
            }
            for (int num82 = left; num82 < right; num82++)
            {
                for (int num83 = top; num83 < bottom; num83++)
                {
                    bool flag4 = true;
                    for (int num84 = num82 - 1; num84 <= num82 + 1; num84++)
                    {
                        for (int num85 = num83 - 1; num85 <= num83 + 1; num85++)
                        {
                            TileSnapshot snapshot = Cell(num84, num85);
                            if ((!snapshot.HasTile || snapshot.TileType != 226) && snapshot.WallType != 87)
                            {
                                flag4 = false;
                                break;
                            }
                        }
                    }
                    if (flag4)
                    {
                        Cell(num82, num83, true).WallType = 87;
                    }
                }
            }
            int altarAttempts = 0;
            Rectangle altarRoom = rooms[roomCount - 1];
            int num87 = altarRoom.Width / 2;
            int num88 = altarRoom.Height / 2;
            while (true)
            {
                altarAttempts++;
                int num89 = altarRoom.X + num87 + 15 - _random.Next(30);
                int num90 = altarRoom.Y + num88 + 15 - _random.Next(30);
                ref TileSnapshot candidate = ref Cell(num89, num90);
                // PlaceTile 在 Place3x2 检查支撑前就清除候选格半砖与帧，失败的尝试也留下该写入。
                if ((!candidate.HasTile || !IsJungleFrameImportant(candidate.TileType)) &&
                    (candidate.HalfBlock || candidate.FrameX != 0 || candidate.FrameY != 0))
                {
                    Cell(num89, num90, true);
                    candidate.HalfBlock = false;
                    candidate.FrameX = candidate.FrameY = 0;
                }
                if (!candidate.HasTile)
                {
                    PlaceRegionalAltar(new Point(num89, num90), -1);
                }
                if (Cell(num89, num90).HasTile) FrameJungleNeighbors(num89, num90);
                if (Cell(num89, num90).TileType == 237)
                {
                    TempleAltarX = num89 - Cell(num89, num90).FrameX / 18;
                    TempleAltarY = num90 - Cell(num89, num90).FrameY / 18;
                    break;
                }
                if (altarAttempts < 1000)
                {
                    continue;
                }
                num89 = altarRoom.X + num87;
                num90 = altarRoom.Y + num88;
                num89 += _random.Next(-10, 11);
                for (num90 += _random.Next(-10, 11); !Cell(num89, num90).HasTile; num90++)
                {
                }
                {
                    ref TileSnapshot editedTile = ref Cell(num89 - 1, num90, true);
                    editedTile.HasTile = true;
                    editedTile.Slope = 0;
                    editedTile.HalfBlock = false;
                    editedTile.TileType = 226;
                }
                {
                    ref TileSnapshot editedTile = ref Cell(num89, num90, true);
                    editedTile.HasTile = true;
                    editedTile.Slope = 0;
                    editedTile.HalfBlock = false;
                    editedTile.TileType = 226;
                }
                {
                    ref TileSnapshot editedTile = ref Cell(num89 + 1, num90, true);
                    editedTile.HasTile = true;
                    editedTile.Slope = 0;
                    editedTile.HalfBlock = false;
                    editedTile.TileType = 226;
                }
                num90 -= 2;
                num89--;
                for (int num91 = -1; num91 <= 3; num91++)
                {
                    for (int num92 = -1; num92 <= 1; num92++)
                    {
                        x = num89 + num91;
                        y = num90 + num92;
                        Cell(x, y, true).HasTile = false;
                    }
                }
                TempleAltarX = num89;
                TempleAltarY = num90;
                for (int num93 = 0; num93 <= 2; num93++)
                {
                    for (int num94 = 0; num94 <= 1; num94++)
                    {
                        x = num89 + num93;
                        y = num90 + num94;
                        {
                            ref TileSnapshot editedTile = ref Cell(x, y, true);
                            editedTile.HasTile = true;
                            editedTile.TileType = 237;
                            editedTile.FrameX = (short)(num93 * 18);
                            editedTile.FrameY = (short)(num94 * 18);
                        }
                    }
                }
                for (int num95 = 0; num95 <= 2; num95++)
                {
                    for (int num96 = 0; num96 <= 1; num96++)
                    {
                        x = num89 + num95;
                        y = num90 + num96;
                        FrameJungleNeighbors(x, y);
                    }
                }
                break;
            }
            double spikeGroups = (double)roomCount * 1.1;
            spikeGroups *= 1.0 + (double)_random.Next(-25, 26) * 0.01;
            if (_settings.Drunk)
            {
                spikeGroups *= 1.5;
            }
            int num98 = 0;
            while (spikeGroups > 0.0)
            {
                num98++;
                int num99 = _random.Next(roomCount);
                int num100 = _random.Next(rooms[num99].X, rooms[num99].X + rooms[num99].Width);
                int num101 = _random.Next(rooms[num99].Y, rooms[num99].Y + rooms[num99].Height);
                if (Cell(num100, num101).WallType == 87 && !Cell(num100, num101).HasTile)
                {
                    bool flag5 = false;
                    if (_random.Next(2) == 0)
                    {
                        int num102 = 1;
                        if (_random.Next(2) == 0)
                        {
                            num102 = -1;
                        }
                        for (; !Cell(num100, num101).HasTile; num101 += num102)
                        {
                        }
                        num101 -= num102;
                        int num103 = _random.Next(2);
                        int num104 = _random.Next(3, 10);
                        bool flag6 = true;
                        for (int num105 = num100 - num104; num105 < num100 + num104; num105++)
                        {
                            for (int num106 = num101 - num104; num106 < num101 + num104; num106++)
                            {
                                TileSnapshot snapshot = Cell(num105, num106);
                                if (snapshot.HasTile && (snapshot.TileType == 10 || snapshot.TileType == 237))
                                {
                                    flag6 = false;
                                    break;
                                }
                            }
                        }
                        if (flag6)
                        {
                            for (int num107 = num100 - num104; num107 < num100 + num104; num107++)
                            {
                                for (int num108 = num101 - num104; num108 < num101 + num104; num108++)
                                {
                                    if (!SolidJungleCell(num107, num108) || Cell(num107, num108).TileType == 232 || SolidJungleCell(num107, num108 - num102))
                                    {
                                        continue;
                                    }
                                    Cell(num107, num108, true).TileType = 232;
                                    flag5 = true;
                                    if (num103 == 0)
                                    {
                                        {
                                            ref TileSnapshot editedTile = ref Cell(num107, num108 - 1, true);
                                            editedTile.TileType = 232;
                                            editedTile.HasTile = true;
                                        }
                                        if (_settings.Drunk)
                                        {
                                            ref TileSnapshot editedTile = ref Cell(num107, num108 - 2, true);
                                            editedTile.TileType = 232;
                                            editedTile.HasTile = true;
                                        }
                                    }
                                    else
                                    {
                                        {
                                            ref TileSnapshot editedTile = ref Cell(num107, num108 + 1, true);
                                            editedTile.TileType = 232;
                                            editedTile.HasTile = true;
                                        }
                                        if (_settings.Drunk)
                                        {
                                            ref TileSnapshot editedTile = ref Cell(num107, num108 + 2, true);
                                            editedTile.TileType = 232;
                                            editedTile.HasTile = true;
                                        }
                                    }
                                    num103++;
                                    if (num103 > 1)
                                    {
                                        num103 = 0;
                                    }
                                }
                            }
                        }
                        if (flag5)
                        {
                            num98 = 0;
                            spikeGroups -= 1.0;
                        }
                    }
                    else
                    {
                        int num109 = 1;
                        if (_random.Next(2) == 0)
                        {
                            num109 = -1;
                        }
                        for (; !Cell(num100, num101).HasTile; num100 += num109)
                        {
                        }
                        num100 -= num109;
                        int num110 = _random.Next(2);
                        int num111 = _random.Next(3, 10);
                        bool flag7 = true;
                        for (int num112 = num100 - num111; num112 < num100 + num111; num112++)
                        {
                            for (int num113 = num101 - num111; num113 < num101 + num111; num113++)
                            {
                                TileSnapshot snapshot = Cell(num112, num113);
                                if (snapshot.HasTile && snapshot.TileType == 10)
                                {
                                    flag7 = false;
                                    break;
                                }
                            }
                        }
                        if (flag7)
                        {
                            for (int num114 = num100 - num111; num114 < num100 + num111; num114++)
                            {
                                for (int num115 = num101 - num111; num115 < num101 + num111; num115++)
                                {
                                    if (!SolidJungleCell(num114, num115) || Cell(num114, num115).TileType == 232 || SolidJungleCell(num114 - num109, num115))
                                    {
                                        continue;
                                    }
                                    Cell(num114, num115, true).TileType = 232;
                                    flag5 = true;
                                    if (num110 == 0)
                                    {
                                        {
                                            ref TileSnapshot editedTile = ref Cell(num114 - 1, num115, true);
                                            editedTile.TileType = 232;
                                            editedTile.HasTile = true;
                                        }
                                        if (_settings.Drunk)
                                        {
                                            ref TileSnapshot editedTile = ref Cell(num114 - 2, num115, true);
                                            editedTile.TileType = 232;
                                            editedTile.HasTile = true;
                                        }
                                    }
                                    else
                                    {
                                        {
                                            ref TileSnapshot editedTile = ref Cell(num114 + 1, num115, true);
                                            editedTile.TileType = 232;
                                            editedTile.HasTile = true;
                                        }
                                        if (_settings.Drunk)
                                        {
                                            ref TileSnapshot editedTile = ref Cell(num114 - 2, num115, true);
                                            editedTile.TileType = 232;
                                            editedTile.HasTile = true;
                                        }
                                    }
                                    num110++;
                                    if (num110 > 1)
                                    {
                                        num110 = 0;
                                    }
                                }
                            }
                        }
                        if (flag5)
                        {
                            num98 = 0;
                            spikeGroups -= 1.0;
                        }
                    }
                }
                if (num98 > 1000)
                {
                    num98 = 0;
                    spikeGroups -= 1.0;
                }
            }
            TempleBounds = Rectangle.FromLTRB(left, top, right, bottom);
            TempleRooms = roomCount;
            long regionStart = _geometry.GetChunkStartX(new ChunkCoord(_firstChunk, 0));
            _region.TempleState = (new(checked(regionStart + left), top), new(checked(regionStart + right), bottom),
                roomCount, new(checked(regionStart + TempleAltarX), TempleAltarY));
            TempleWriteBounds = CollectJungleWriteBounds(null);
            PlacedStructures.Add((StructureType.JungleTemple, TempleOrigin.X, TempleOrigin.Y, TempleWriteBounds));
        }
    }
}
