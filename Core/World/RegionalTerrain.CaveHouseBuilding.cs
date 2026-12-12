using System;
using System.Collections.Generic;
using System.Drawing;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private readonly record struct HouseStyle(ushort Tile, ushort Wall, ushort Beam, int Platform, int Door, int Table, int Bench, int Piano, int Bookcase, int Chest);
        private static readonly HouseStyle[] HouseStyles = [new(30, 27, 124, 0, 0, 0, 0, 0, 0, 1),
            new(158, 42, 575, 2, 2, 2, 2, 2, 12, 8),
            new(190, 74, 578, 18, 6, 27, 7, 22, 24, 32),
            new(321, 149, 574, 19, 30, 28, 23, 23, 25, 11),
            new(396, 187, 577, 42, 43, 7, 39, 38, 39, 10),
            new(369, 181, 576, 28, 34, 33, 29, 28, 30, 50),
            new(357, 179, 561, 29, 35, 34, 30, 29, 31, 51)];

        private void BuildCaveHouseShell(List<Rectangle> rooms, HouseStyle style)
        {
            foreach (Rectangle room in rooms)
            {
                for (int x = room.Left; x < room.Right; x++)
                    for (int y = room.Top; y < room.Bottom; y++) SetHouseTile(new(x, y), style.Tile);
                for (int x = room.Left + 1; x < room.Right - 1; x++)
                    for (int y = room.Top + 1; y < room.Bottom - 1; y++)
                    {
                        ClearHouseBlock(x, y);
                        PlaceHouseWall(new(x, y), style.Wall);
                    }
            }
            foreach (Rectangle room in rooms) Structures.Add(Rectangle.Inflate(room, 8, 8));
            for (int i = 1; i < rooms.Count; i++)
            {
                Rectangle lower = rooms[i], upper = rooms[i - 1];
                int direction = upper.Left - lower.Left > lower.Right - upper.Right ? -1 : 1;
                int x = direction > 0 ? lower.Left : lower.Right - 1;
                for (int dy = 0; dy < lower.Height - 2; dy++)
                {
                    int col = x + direction * (dy + 1), row = lower.Top + 1 + dy;
                    PlaceStructureObject(col, row, 19, style.Platform);
                    Cell(col, row, true).Slope = (byte)(direction > 0 ? 1 : 2);
                    FrameHouseBlock(col, row);
                }
                int landing = x + (direction > 0 ? 1 : -4);
                for (int col = landing; col < landing + 4; col++)
                {
                    Cell(col, lower.Top, true) = default;
                    PlaceHouseWall(new(col, lower.Top), style.Wall);
                    PlaceStructureObject(col, lower.Top, 19, style.Platform);
                    FrameHouseBlock(col, lower.Top);
                }
            }
            List<Point> exits = new();
            foreach (Rectangle room in rooms)
                foreach (bool left in new[] { false, true })
                    for (int y = room.Bottom - 4; y > room.Top + 1; y--)
                    {
                        if (!ExitClear(new Rectangle(left ? room.Left - 4 : room.Right, y, 4, 3))) continue;
                        exits.Add(new(left ? room.Left : room.Right - 1, y));
                        break;
                    }
            foreach (Point door in exits)
            {
                for (int y = door.Y; y < door.Y + 3; y++) ClearHouseBlock(door.X, y);
                PlaceStructureObject(door.X, door.Y, 10, style.Door);
            }
            exits.Clear();
            foreach (bool upper in new[] { true, false })
            {
                Rectangle room = upper ? rooms[0] : rooms[^1];
                int y = upper ? room.Top : room.Bottom - 1;
                for (int x = room.Right - 5; x > room.Left + 2; x--)
                {
                    if (!ExitClear(new Rectangle(x, upper ? y - 5 : y, 3, 5))) continue;
                    exits.Add(new(x, y));
                    break;
                }
            }
            foreach (Point exit in exits)
                for (int x = exit.X; x < exit.X + 3; x++)
                {
                    ref TileSnapshot cell = ref Cell(x, exit.Y, true);
                    cell = new TileSnapshot { TileType = cell.TileType, WallType = cell.WallType };
                    PlaceStructureObject(x, exit.Y, 19, style.Platform);
                    FrameHouseBlock(x, exit.Y);
                }
            List<Rectangle> beams = new();
            int first = rooms[0].Left, last = rooms[0].Right - 1;
            foreach (Rectangle room in rooms) { first = Math.Min(first, room.Left); last = Math.Max(last, room.Right - 1); }
            int spacing = 6;
            while (spacing > 4 && (last - first) % spacing != 0) spacing--;
            for (int x = first; x <= last; x += spacing)
                for (int index = 0; index < rooms.Count; index++)
                {
                    Rectangle room = rooms[index];
                    if (x < room.Left || x >= room.Right) continue;
                    int depth = 50;
                    for (int j = index + 1; j < rooms.Count; j++)
                        if (x >= rooms[j].Left && x < rooms[j].Right) depth = Math.Min(depth, rooms[j].Top - room.Bottom);
                    if (depth == 50)
                    {
                        int offset = 0;
                        while (offset < depth && !HouseSearchSolid(x, room.Bottom + offset)) offset++;
                        if (offset == depth) continue;
                        depth = offset;
                    }
                    if (depth > 1) beams.Add(new(x, room.Bottom, 1, depth));
                }
            foreach (Rectangle beam in beams)
            {
                if (Cell(beam.X, beam.Top - 1).TileType == 19) continue;
                for (int y = beam.Top; y < beam.Bottom; y++) SetHouseTile(new(beam.X, y), style.Beam);
                ref TileSnapshot foot = ref Cell(beam.X, beam.Bottom, true);
                foot.Slope = 0;
                foot.HalfBlock = false;
            }

            bool ExitClear(Rectangle area)
            {
                bool clear = true;
                for (int x = area.Left; clear && x < area.Right; x++)
                    for (int y = area.Top; y < area.Bottom; y++)
                        if (HouseSearchSolid(x, y)) { clear = false; break; }
                return clear;
            }
        }

        private void SetHouseTile(Point at, ushort type)
        {
            ref TileSnapshot tile = ref Cell(at.X, at.Y, true);
            tile.HasTile = true;
            tile.TileType = type;
            tile.FrameX = tile.FrameY = 0;
            tile.LiquidAmount = tile.TileColor = tile.WallColor = tile.Slope = 0;
            tile.HalfBlock = tile.CheckingLiquid = tile.InvisibleBlock = tile.InvisibleWall = tile.FullbrightBlock = tile.FullbrightWall = false;
            tile.LiquidType = (ushort)LiquidID.Water;
            if (tile.WallType == 0) tile.WallFrameBits &= 3;
            FrameHouseBlock(at.X, at.Y);
        }

        private void FrameHouseBlock(int x, int y)
        {
            Frame(x, y, true);
            Frame(x + 1, y, true);
            Frame(x - 1, y, true);
            Frame(x, y + 1, true);
            Frame(x, y - 1, true);
        }

        private void ClearHouseBlock(int x, int y)
        {
            ref TileSnapshot tile = ref Cell(x, y, true);
            tile.HasTile = tile.Inactive = tile.HalfBlock = false;
            tile.Slope = 0;
            Frame(x + 1, y);
            Frame(x - 1, y);
            Frame(x, y + 1);
            Frame(x, y - 1);
        }

        private void PlaceHouseWall(Point at, ushort wall)
        {
            Cell(at.X, at.Y, true).WallType = wall;
            FrameGenerationWall(at.X, at.Y);
            FrameGenerationWall(at.X + 1, at.Y);
            FrameGenerationWall(at.X - 1, at.Y);
            FrameGenerationWall(at.X, at.Y - 1);
            FrameGenerationWall(at.X, at.Y + 1);
        }
    }

    private abstract partial class RegionalTileField
    {
        private void FrameHouseFurniture(int x, int y, BatchField house)
        {
            TileSnapshot part = Cell(x, y);
            bool statue = part.TileType is 105 or 506;
            bool hanging = part.TileType == 34;
            bool workbench = part.TileType == TileID.WorkBenches;
            bool twoByOneFurniture = workbench || part.TileType == TileID.Anvils;
            bool door = part.TileType == 10, pile = part.TileType == 185;
            (int width, int height) = part.TileType switch
            {
                10 => (1, 3), 34 => (3, 3), 101 => (3, 4), 105 or 506 => (2, 3), TileID.Anvils or TileID.WorkBenches or 185 => (2, 1), _ => (3, 2)
            };
            int baseX = part.FrameX / (width * 18) * width * 18;
            int baseY = part.FrameY / (height * 18) * height * 18;
            int left = x - (part.FrameX - baseX) / 18, top = y - (part.FrameY - baseY) / 18;
            TileSnapshot ceiling = Cell(hanging ? left + 1 : x, top - 1);
            bool valid = !door || ceiling.HasTile && !ceiling.Inactive && !ceiling.HalfBlock && ceiling.Slope == 0 && house.IsCaveFrameSupport(ceiling.TileType);
            if (hanging) valid = ceiling.HasTile && !ceiling.Inactive && house.IsCaveFrameSupport(ceiling.TileType);
            for (int col = left; col < left + width; col++)
            {
                TileSnapshot floor = Cell(col, top + height);
                bool platform = _settings.StructureRules.IsPlatform(floor.TileType);
                if (door) valid &= floor.Slope == 0 && house.IsCaveFrameSupport(floor.TileType);
                valid &= hanging || floor.HasTile && !floor.Inactive && !floor.HalfBlock &&
                    (house.IsCaveFrameSupport(floor.TileType) || platform || workbench && _settings.StructureRules.IsSolidTop(floor.TileType) ||
                        !twoByOneFurniture && floor.TileType is 14 or 16 or 18 or 87 or 88 or 101 or 469) &&
                    (floor.Slope is not (1 or 2) || platform && floor.FrameX / 18 is (>= 0 and <= 7) or (>= 12 and <= 16) or 25 or 26);
                for (int row = top; row < top + height; row++)
                {
                    TileSnapshot tile = Cell(col, row);
                    valid &= twoByOneFurniture
                        ? tile.TileType == part.TileType && tile.FrameX == Cell(left, y).FrameX + (col - left) * 18
                        : tile.HasTile && tile.TileType == part.TileType && (door || tile.FrameX == baseX + (col - left) * 18 && tile.FrameY == baseY + (row - top) * 18);
                }
            }
            if (!valid)
            {
                _destroyObject = true;
                // Check3x2 的移除遍历包含地基行。Check2xX 按行遍历，其余类型按列遍历。
                int rows = width == 3 && height == 2 ? 3 : height;
                for (int index = 0; index < width * rows; index++)
                {
                    int col = left + (statue ? index % width : index / rows);
                    int row = top + (statue ? index / width : index % rows);
                    ref TileSnapshot tile = ref Cell(col, row);
                    if (!tile.HasTile || tile.TileType != part.TileType) continue;
                    // KillTile_MakeTileDust 在专服上也为吊灯的十次碎屑选择各抽一次 genRand。
                    if (hanging)
                        for (int dust = 0; dust < 10; dust++) _random.Next(2);
                    Cell(col, row, true);
                    tile.HasTile = tile.Inactive = tile.HalfBlock = tile.InvisibleBlock = tile.FullbrightBlock = false;
                    tile.TileType = tile.TileFrameNumber = tile.TileColor = 0;
                    tile.FrameX = tile.FrameY = -1;
                    if (_settings.StructureRules.BlocksWaterDrawing(part.TileType)) house.FrameGenerationWall(col, row);
                    for (int i = col - 1; i <= col + 1; i++)
                        for (int j = row - 1; j <= row + 1; j++) Frame(i, j, i == col && j == row);
                }
                _destroyObject = false;
                if (pile || twoByOneFurniture)
                    for (int col = left; col < left + 2; col++)
                        for (int i = col - 1; i <= col + 1; i++)
                            for (int j = y - 1; j <= y + 1; j++) Frame(i, j, i == col && j == y);
                if (!statue && !pile && !door && !twoByOneFurniture)
                    for (int i = left - 1; i < left + 4; i++)
                        for (int j = top - 1; j < top + 4; j++) Frame(i, j);
            }
        }
    }
}
