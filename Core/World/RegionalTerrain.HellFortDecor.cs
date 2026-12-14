using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private Dictionary<int, BitArray>? _hellFortRooms;
        private static readonly (int HalfWidth, int Height)[] HellFurnitureClearance =
            [(5, 4), (4, 3), (3, 5), (4, 6), (3, 3), (5, 3), (5, 4), (5, 4), (5, 4), (3, 5), (5, 3), (2, 4), (3, 3)];

        private void PlaceHellFortDoor((int X, int Y) anchor, int style)
        {
            (int x, int y) = anchor;
            ref TileSnapshot target = ref Cell(x, y);
            // HellFort 的四处调用均已清空锚点；PlaceTile 在选择门的朝向前重置该格。
            if (!target.HasTile && TileID.Sets.ResetsHalfBrickPlacementAttempt[TileID.ClosedDoor] &&
                (target.HalfBlock || target.FrameX != 0 || target.FrameY != 0))
            {
                Cell(x, y, true);
                target.HalfBlock = false;
                target.FrameX = target.FrameY = 0;
            }

            bool extendsUp = !Cell(x, y - 1).HasTile && !Cell(x, y - 2).HasTile &&
                Cell(x, y - 3).HasTile && HellPlatformSolid(Cell(x, y - 3).TileType);
            if (!target.HasTile && (extendsUp || (!Cell(x, y + 1).HasTile && !Cell(x, y + 2).HasTile &&
                Cell(x, y + 3).HasTile && HellPlatformSolid(Cell(x, y + 3).TileType))))
            {
                // PlaceTile 优先尝试向上；进入 PlaceDoor 后即使支撑检查失败，也不再尝试向下。
                int top = extendsUp ? y - 2 : y;
                TileSnapshot ceiling = Cell(x, top - 1);
                if (ceiling.HasTile && !ceiling.Inactive && HellPlatformSolid(ceiling.TileType) && SolidCell(x, top + 3))
                {
                    int baseX = 54 * (style / 36), baseY = 54 * (style % 36);
                    for (int row = 0; row < 3; row++)
                    {
                        ref TileSnapshot door = ref Cell(x, top + row, true);
                        door.HasTile = true;
                        door.TileType = 10;
                        door.FrameY = (short)(baseY + 18 * row);
                        door.FrameX = (short)(baseX + _random.Next(3) * 18);
                    }
                }
                FrameHellSquare(x, y);
                if (target.HasTile)
                {
                    if (_settings.StructureRules.BlocksWaterDrawing(target.TileType)) SquareWallFrame(x, y);
                    FrameHellSquare(x, y);
                }
            }
        }

        // HellFort 的 array5 已完成裁剪，矩形包含四周的堡砖。
        private void RegisterHellFortRoom(Rectangle room)
        {
            _hellFortRooms ??= new();
            int top = _settings.Height - 200;
            for (int x = Math.Max(10, room.Left); x < Math.Min(_settings.Width - 9, room.Right); x++)
            {
                if (!_hellFortRooms.TryGetValue(x, out BitArray? rows)) _hellFortRooms.Add(x, rows = new BitArray(200));
                for (int y = room.Top; y < room.Bottom; y++) rows[y - top] = true;
            }
        }

        private bool InHellFort(int x, int y) => (uint)(y - (_settings.Height - 200)) < 200 &&
            _hellFortRooms != null && _hellFortRooms.TryGetValue(x, out BitArray? rows) && rows[y - (_settings.Height - 200)];

        private void DecorateHellForts()
        {
            int width = _settings.Width, height = _settings.Height;
            for (int torch = 0; torch < 200 * (width / 4200); torch++)
            {
                for (int attempt = 0; attempt <= 1000; attempt++)
                {
                    int x = _random.Next((int)(width * 0.2), (int)(width * 0.8));
                    int y = _random.Next(height - 300, height - 20);
                    if (!InHellFort(x, y) || !Cell(x, y).HasTile || Cell(x, y).TileType is not (75 or 76)) continue;
                    int target = Cell(x - 1, y).WallType != 0 ? x - 1 : Cell(x + 1, y).WallType != 0 ? x + 1 : x;
                    if (Cell(target, y).HasTile || Cell(target, y + 1).HasTile) continue;
                    bool near = false;
                    for (int col = x - 8; col < x + 8 && !near; col++)
                        for (int row = y - 8; row < y + 8 && !near; row++) near = Cell(col, row).HasTile && TileID.Sets.Torch[Cell(col, row).TileType];
                    if (near) continue;
                    PlaceHellDecor((target, y), (4, 7, 0));
                    break;
                }
            }
            for (int i = 0; i < 4200000.0 / width; i++)
            {
                if (TryHellDecorSite(false, out Point site)) FurnishHellRoom(site);
            }
            for (int i = 0; i < 420000.0 / width; i++)
            {
                if (TryHellDecorSite(false, out Point site)) HangHellPicture(site);
            }
            int[] styles = [_random.Next(16, 22), _random.Next(16, 22), _random.Next(16, 22)];
            while (styles[1] == styles[0]) styles[1] = _random.Next(16, 22);
            while (styles[2] == styles[0] || styles[2] == styles[1]) styles[2] = _random.Next(16, 22);
            for (int i = 0; i < 420000.0 / width; i++)
            {
                if (!TryHellDecorSite(true, out Point site)) continue;
                int x = site.X, y = site.Y;
                while (y > 10 && !SolidCell(x, y)) y--;
                y++;
                if (Cell(x, y).WallType is not (13 or 14)) continue;
                int choice = _random.Next(3);
                // 母本的净空双循环一直读取同一个锚点，锚点有块时三种结果都会被拒绝。
                if (Cell(x, y).HasTile) continue;
                if (choice == 0) PlaceHellDecor((x, y), (91, styles[_random.Next(3)], 0));
                else PlaceHellDecor((x, y), (choice == 1 ? 34 : 42, 32, 0));
            }
            _hellFortRooms = null;
        }

        private bool TryHellDecorSite(bool hanging, out Point site)
        {
            int width = _settings.Width, edge = (int)(width * 0.25);
            bool found = false;
            site = default;
            // 家具和画的第一次在中段抽取，最后一次失败后还要抽一个未检查的点。
            // 吊饰从第一次起就做特殊种子重抽，第100001个点不再检查。
            int lastDraw = hanging ? 100000 : 100001;
            for (int attempt = 0; attempt <= lastDraw; attempt++)
            {
                int x = _random.Next(edge, width - edge), y = _random.Next(_settings.Height-250, _settings.Height-20);
                if ((hanging || attempt != 0) && (_settings.Drunk || _settings.Remix))
                    x = _random.Next(2) == 0 ? _random.Next(50, edge) : _random.Next(width - edge, width - 50);
                if (attempt == lastDraw || !InHellFort(x, y)) continue;
                TileSnapshot tile = Cell(x, y);
                if (tile.HasTile || tile.WallType is not (13 or 14)) continue;
                site = new Point(x, y);
                found = true;
                break;
            }
            return found;
        }

        private void FurnishHellRoom(Point site)
        {
            int x = site.X, y = site.Y;
            while (y < _settings.Height-20 && !SolidCell(x, y)) y++;
            y--;
            int left = x, right = x;
            while (left > 0 && !Cell(left, y).HasTile && SolidCell(left, y + 1)) left--;
            while (right < _settings.Width-1 && !Cell(right, y).HasTile && SolidCell(right, y + 1)) right++;
            left++; right--;
            x = (left + right) / 2;
            if (!InHellFort(x, y) || Cell(x, y).HasTile || Cell(x, y).WallType is not (13 or 14) || !SolidCell(x, y + 1)) return;
            int choice = _random.Next(13);
            (int halfWidth, int clearance) = HellFurnitureClearance[choice];
            if (right - left < halfWidth * 1.75) return;
            for (int col = x - halfWidth; col<=x + halfWidth; col++)
                for (int row = y - clearance; row<=y; row++) if (Cell(col, row).HasTile) return;
            switch (choice)
            {
                case 0:
                    PlaceHellDecor((x, y), (14, 13, 0));
                    int candle = _random.Next(6);
                    if (candle < 3) PlaceHellDecor((x + candle, y - 2), (33, 25, 0));
                    if (Cell(x, y).HasTile)
                    {
                        if (!Cell(x - 2, y).HasTile) PlaceHellDecor((x - 2, y), (15, 16, 1));
                        if (!Cell(x + 2, y).HasTile) PlaceHellDecor((x + 2, y), (15, 16, 0));
                    }
                    break;
                case 1:
                    PlaceHellDecor((x, y), (18, 14, 0));
                    int offset = _random.Next(4);
                    if (offset < 2) PlaceHellDecor((x + offset, y - 1), (33, 25, 0));
                    if (Cell(x, y).HasTile)
                    {
                        bool leftChair = _random.Next(2) == 0;
                        int seat = leftChair ? x - 1 : x + 2;
                        if (!Cell(seat, y).HasTile) PlaceHellDecor((seat, y), (15, 16, leftChair ? 1 : 0));
                    }
                    break;
                case 2: PlaceHellDecor((x, y), (105, 49, 0)); break;
                case 3: PlaceHellDecor((x, y), (101, 4, 0)); break;
                case 4: PlaceHellDecor((x, y), (15, 16, _random.Next(2) == 0 ? 2 : 0)); break;
                case 5: PlaceHellDecor((x, y), (79, 8, _random.Next(2) == 0 ? 1 : -1)); break;
                case 6: PlaceHellDecor((x, y), (87, 15, 0)); break;
                case 7: PlaceHellDecor((x, y), (88, 9, 0)); break;
                case 8: PlaceHellDecor((x, y), (89, 10, 0)); break;
                case 9: PlaceHellDecor((x, y), (104, 17, 0)); break;
                case 10: PlaceHellDecor((x, y), (90, 25, _random.Next(2) == 0 ? 1 : -1)); break;
                case 11: PlaceHellDecor((x, y), (93, 23, 0)); break;
                case 12: PlaceHellDecor((x, y), (100, 25, 0)); break;
            }
        }

        private void HangHellPicture(Point site)
        {
            int x = site.X, y = site.Y;
            int left, right, top, bottom;
            for (int i = 0; i < 2; i++)
            {
                left = right = x;
                while (left >= 0 && IsOpenWall(left, y)) left--;
                while (right < _settings.Width && IsOpenWall(right, y)) right++;
                x = (left + right) / 2;
                top = bottom = y;
                while (top >= 0 && IsOpenWall(x, top)) top--;
                while (bottom < _settings.Height && IsOpenWall(x, bottom)) bottom++;
                y = (top + bottom) / 2;
            }
            left = right = x;
            top = bottom = y;
            while (left > 0 && OpenColumn(left)) left--;
            while (right < _settings.Width - 1 && OpenColumn(right)) right++;
            while (top > 0 && OpenRow(top)) top--;
            while (bottom < _settings.Height - 1 && OpenRow(bottom)) bottom++;
            x = (left + right) / 2;
            y = (top + bottom) / 2;
            if (right - left - 2 <= 7 || bottom - top - 2 <= 5 || !InHellFort(x, y)) return;
            bool dungeon = Cell(x, y).WallType is 7 or 8 or 9;
            int dx = dungeon ? 15 : 8, dy = dungeon ? 10 : 5;
            for (int col = Math.Max(0, x - dx); col <= Math.Min(_settings.Width - 1, x + dx); col++)
                for (int row = y - dy; row <= y + dy; row++)
                    if (Cell(col, row).HasTile && Cell(col, row).TileType is 240 or 241 or 242) return;

            int choice = _random.Next(4);
            if (choice == 1) choice = _random.Next(4);
            (int type, int style) = choice switch
            {
                0 => (240, _random.Next(5) switch { 0 => 27, int i => 28 + i }),
                1 => (242, 14),
                2 => (245, _random.Next(3) switch { 0 => 1, 1 => 2, _ => 4 }),
                _ => (246, _random.Next(3) switch { 0 => 0, 1 => 16, _ => 17 })
            };
            for (int col = x - 4; col <= x + 3; col++)
                for (int row = y - 3; row <= y + 2; row++)
                    if (Cell(col, row).HasTile) return;
            PlaceHellDecor((x, y), (type, style, 0));

            bool IsOpenWall(int col, int row) => !Cell(col, row).HasTile && Cell(col, row).WallType is 13 or 14;
            bool OpenColumn(int col) => !Cell(col, y).HasTile && !Cell(col, y - 1).HasTile && !Cell(col, y + 1).HasTile;
            bool OpenRow(int row) => !Cell(x, row).HasTile && !Cell(x - 1, row).HasTile && !Cell(x + 1, row).HasTile;
        }

        private void PlaceHellDecor((int X, int Y) anchor, (int Type, int Style, int Direction) decor, bool caveHouse = false)
        {
            (int x, int y) = anchor;
            (int type, int style, int direction) = decor;
            bool direct = type is 79 or 90;
            bool picture = type is 240 or 242 or 245 or 246;
            bool hanging = type is 34 or 42 or 91;
            ref TileSnapshot center = ref Cell(x, y);
            // 地狱堡火把可以挂在堡砖外侧已有背景墙的一格。
            if ((!caveHouse && type != 4 && !InHellFort(x, y)) || (type == 4 && (center.LiquidAmount > 0 || center.CheckingLiquid))) return;
            if (!direct && TileID.Sets.ResetsHalfBrickPlacementAttempt[type] &&
                (!center.HasTile || !_settings.StructureRules.IsFrameImportant(center.TileType)) &&
                (center.HalfBlock || center.FrameX != 0 || center.FrameY != 0))
            {
                Cell(x, y, true);
                center.HalfBlock = false;
                center.FrameX = center.FrameY = 0;
            }

            (int left, int top, int width, int height, int frameX, int frameY) = type switch
            {
                4 => (x, y, 1, 1, 0, 22 * style),
                14 or 469 or 86 or 87 or 88 or 89 or 186 or 377 => (x - 1, y - 1, 3, 2, 54 * style, 0),
                15 => (x, y - 1, 1, 2, 0, 40 * style),
                16 or 18 => (x, y, 2, 1, 36 * style, 0),
                33 => (x, y, 1, 1, 0, 22 * style),
                34 => (x - 1, y, 3, 3, 0, 54 * style),
                42 => (x, y, 1, 2, 0, 36 * style),
                79 or 90 => (x - 1, y - 1, 4, 2, direction == 1 ? 72 : 0, 36 * style),
                91 => (x, y, 1, 3, 18 * style, 0),
                93 => (x, y - 2, 1, 3, 0, 54 * style),
                94 or 100 => (x - 1, y - 1, 2, 2, 0, 36 * style),
                101 => (x - 1, y - 3, 3, 4, 54 * style, 0),
                104 => (x, y - 4, 2, 5, 36 * style, 0),
                506 => (x, y - 2, 2, 3, 0, 0),
                219 => (x - 1, y - 2, 3, 3, 0, 0),
                105 => (x, y - 2, 2, 3, 36 * style, 0),
                240 => (x - 1, y - 1, 3, 3, 54 * (style % 36), 54 * (style / 36)),
                242 => (x - 2, y - 2, 6, 4, 108 * (style / 27), 72 * (style % 27)),
                245 => (x, y - 1, 2, 3, 36 * style, 0),
                246 => (x - 1, y, 3, 2, 0, 36 * style),
                _ => throw new ArgumentOutOfRangeException(nameof(decor))
            };
            bool valid = true;
            for (int col = left; col < left + width; col++)
            {
                for (int row = top; row < top + height; row++)
                {
                    if (!caveHouse && type != 4 && !InHellFort(col, row)) return;
                    TileSnapshot tile = Cell(col, row);
                    valid &= !tile.HasTile && (!picture || tile.WallType != 0) && (type != 93 || tile.LiquidAmount == 0);
                }
                if (hanging || picture || type == 4) continue;
                TileSnapshot floor = Cell(col, y + 1);
                bool platform = _settings.StructureRules.IsPlatform(floor.TileType);
                bool solid = (!caveHouse || !NonSolidAtCaveStage(floor.TileType)) && (SolidGenerationMaterial(floor.TileType) || platform) && !floor.HalfBlock &&
                    (floor.Slope == 0 || (type != 100 && platform && floor.Slope is 1 or 2));
                // 火烛只在同一布局刚尝试放置的桌面上生成，此前通过了该布局的整块净空检查。
                bool table = floor.TileType is 14 or 18;
                valid &= floor.HasTile && !floor.Inactive && (type == 33 ? table : solid || (type == 100 && table));
            }
            if (hanging)
            {
                TileSnapshot ceiling = Cell(x, y - 1);
                valid &= ceiling.HasTile && !ceiling.Inactive && (!caveHouse || !NonSolidAtCaveStage(ceiling.TileType)) && SolidGenerationMaterial(ceiling.TileType);
            }
            if (type == 88) valid &= ReserveHellDresser(left, top);
            if (valid)
            {
                for (int col = left; col < left + width; col++)
                    for (int row = top; row < top + height; row++)
                    {
                        ref TileSnapshot tile = ref Cell(col, row, true);
                        tile.HasTile = true;
                        tile.TileType = (ushort)type;
                        tile.FrameX = (short)(frameX + 18 * (col - left));
                        tile.FrameY = (short)(frameY + 18 * (row - top));
                    }
            }
            if (!direct && !picture && type != 100 && (type != 4 || valid))
            {
                if (caveHouse) FrameStructureNeighbors(x, y);
                else FrameHellSquare(x, y);
            }
            if (!direct && center.HasTile)
            {
                if (_settings.StructureRules.BlocksWaterDrawing(center.TileType)) SquareWallFrame(x, y);
                if (caveHouse) FrameStructureNeighbors(x, y);
                else FrameHellSquare(x, y);
            }
            if (type == 15 && (direction == 2 || (direction == 1 && center.HasTile)))
            {
                Cell(x, y, true).FrameX += 18;
                Cell(x, y - 1, true).FrameX += 18;
            }
        }

        private bool ReserveHellDresser(int left, int top)
        {
            ChunkCoord owner = _geometry.GetChunkCoord(left, top);
            int count = 0;
            bool exists = false;
            for (int i = 0; i <= _version - ChunkGenerator.RegionalMarbleVersion; i++)
            {
                PassLayer layer = i == _version - ChunkGenerator.RegionalMarbleVersion ? this : _region._batch[i]!;
                if (layer is not BatchField field) continue;
                foreach (List<(int X, int Y, byte[][] Items)> entries in field.StructureChests.Values) count += entries.Count;
                if (field.StructureChests.TryGetValue(owner, out List<(int X, int Y, byte[][] Items)>? entriesAtOwner))
                    exists |= entriesAtOwner.Exists(entry => entry.X == left && entry.Y == top);
            }
            bool reserved = !exists && count < 8000;
            if (reserved)
            {
                if (!StructureChests.TryGetValue(owner, out List<(int X, int Y, byte[][] Items)>? chests))
                    StructureChests.Add(owner, chests = new());
                chests.Add((left, top, _settings.StructureRules.CreateChestInventory(_random).CaptureItems()));
                StructureChestOrder.Add(chests[^1]);
            }
            return reserved;
        }

        internal static bool HellTorchSolid(ushort type) => SolidGenerationMaterial(type) && type is not (10 or 232 or 387 or 388);
        internal static bool HellPlatformSolid(ushort type) => SolidGenerationMaterial(type) || TileID.Sets.Platforms[type];

        private void FrameHellSquare(int x, int y)
        {
            for (int col = x - 1; col <= x + 1; col++)
                for (int row = y - 1; row <= y + 1; row++)
                    FrameHellNeighbor(col, row, 0, col == x && row == y, underworld: true);
        }
    }

    private abstract partial class RegionalTileField
    {
        // FrameMaterial 会递归访问相邻装饰。每一层都重新分派，避免将家具的图集帧当作地形帧重算。
        protected void FrameHellNeighbor(int x, int y, int depth, bool reset = false, bool underworld = false)
        {
            if (x <= 5 || y <= 5 || x >= _settings.Width - 5 || y >= _settings.Height - 5) return;
            TileSnapshot tile = Cell(x, y);
            if (!tile.HasTile || !_settings.StructureRules.IsFrameImportant(tile.TileType))
            {
                int previousDepth = _reframeDepth;
                _reframeDepth = depth;
                Edge merged = tile.HasTile && tile.TileType is 57 or 58 or 633 or 75 or 76 ? FrameHellBrick(x, y, reset) : Frame(x, y, reset, frameLiquidReaction: underworld, callerReframes: true);
                _reframeDepth = previousDepth;
                TileSnapshot framed = Cell(x, y);
                if (tile.HasTile && depth + 1 < FrameDepthLimit && tile.FrameX >= 0 && tile.FrameY >= 0 &&
                    tile.FrameX != framed.FrameX && tile.FrameY != framed.FrameY)
                {
                    FrameHellNeighbor(x - 1, y, depth + 1, underworld: underworld);
                    FrameHellNeighbor(x + 1, y, depth + 1, underworld: underworld);
                    FrameHellNeighbor(x, y - 1, depth + 1, underworld: underworld);
                    FrameHellNeighbor(x, y + 1, depth + 1, underworld: underworld);
                    _mergeEdges = merged;
                }
            }
            else if (FramingStructureObjects && tile.TileType is TileID.Stalactite or TileID.LargePiles2 or TileID.RollingCactus or TileID.AntlionLarva)
            {
                int previousDepth = _reframeDepth;
                _reframeDepth = depth;
                Frame(x, y, reset);
                _reframeDepth = previousDepth;
            }
            else if (tile.TileType == 4)
            {
                TileSnapshot below = Cell(x, y + 1), left = Cell(x - 1, y), right = Cell(x + 1, y);
                int variant = below.FrameX / 18;
                bool platform = _settings.StructureRules.IsPlatform(below.TileType);
                bool platformTop = platform && !below.Inactive && (below.Slope is not (1 or 2) || variant is (>= 0 and <= 7) or (>= 12 and <= 16) or 25 or 26);
                bool floor = below.HasTile && !below.HalfBlock && ((below.Slope is not (1 or 2) && BatchField.HellTorchSolid(below.TileType)) ||
                    (platform && (platformTop || below.Slope is not (1 or 2))));
                bool onLeft = left.HasTile && (left.Slope & 1) == 0 && SideSupports(left, x - 1);
                bool onRight = right.HasTile && (right.Slope == 0 || (right.Slope & 1) == 1) && SideSupports(right, x + 1);
                short frame = (short)((tile.FrameX >= 66 ? 66 : 0) + (floor ? 0 : onLeft ? 22 : onRight ? 44 : 0));
                if (tile.FrameX != frame) Cell(x, y, true).FrameX = frame;

                bool SideSupports(TileSnapshot side, int col) => BatchField.HellTorchSolid(side.TileType) || TileID.Sets.IsBeam[side.TileType] ||
                    (TileID.Sets.IsATreeTrunk[side.TileType] && TileID.Sets.IsATreeTrunk[Cell(col, y - 1).TileType] && TileID.Sets.IsATreeTrunk[Cell(col, y + 1).TileType]);
            }
            else if (_settings.StructureRules.IsPlatform(tile.TileType)) FrameHellPlatform(x, y);
        }

        private void FrameHellPlatform(int x, int y)
        {
            TileSnapshot tile = Cell(x, y), left = Cell(x - 1, y), right = Cell(x + 1, y);
            TileSnapshot upperLeft = Cell(x - 1, y - 1), upperRight = Cell(x + 1, y - 1);
            TileSnapshot lowerLeft = Cell(x - 1, y + 1), lowerRight = Cell(x + 1, y + 1);
            int l = Neighbor(left), r = Neighbor(right);
            if (l < 0 && upperLeft.HasTile && upperLeft.TileType == tile.TileType && upperLeft.Slope == 1) l = 1;
            if (r < 0 && upperRight.HasTile && upperRight.TileType == tile.TileType && upperRight.Slope == 2) r = 1;
            if (l == 1 && left.Slope == 2 && r != 1) r = -1;
            if (r == 1 && right.Slope == 1 && l != 1) l = -1;
            int fx;
            if (tile.Slope == 1)
            {
                bool belowOpen = !lowerRight.HasTile && (!TileID.Sets.Platforms[lowerRight.TileType] || lowerRight.Slope == 2);
                bool leftOpen = !left.HasTile && (!TileID.Sets.Platforms[upperLeft.TileType] || upperLeft.Slope != 1);
                fx = TileID.Sets.Platforms[right.TileType] && right.Slope == 0 && !right.HalfBlock ? 468 :
                    belowOpen ? (leftOpen ? 432 : 360) : (leftOpen ? 396 : 180);
            }
            else if (tile.Slope == 2)
            {
                bool belowOpen = !lowerLeft.HasTile && (!TileID.Sets.Platforms[lowerLeft.TileType] || lowerLeft.Slope == 1);
                bool rightOpen = !right.HasTile && (!TileID.Sets.Platforms[upperRight.TileType] || upperRight.Slope != 2);
                fx = TileID.Sets.Platforms[left.TileType] && left.Slope == 0 && !left.HalfBlock ? 450 :
                    belowOpen ? (rightOpen ? 414 : 342) : (rightOpen ? 378 : 144);
            }
            else fx = (l, r) switch
            {
                (1, 1) => left.Slope == 2 ? (right.Slope == 1 ? 252 : 216) : (right.Slope == 1 ? 234 : 0),
                (1, -1) => left.Slope == 2 ? 270 : 18, (-1, 1) => right.Slope == 1 ? 288 : 36,
                (0, 1) => 54, (1, 0) => 72, (0, -1) => 108, (-1, 0) => 126, _ => 90
            };
            if (tile.FrameX != fx) Cell(x, y, true).FrameX = (short)fx;

            int Neighbor(TileSnapshot other) => !other.HasTile || !BatchField.HellPlatformSolid(other.TileType) ||
                this is BatchField { FramingCaveHouses: true } field && field.NonSolidAtCaveStage(other.TileType) ? -1 :
                TileID.Sets.Platforms[other.TileType] ? (tile.HalfBlock == other.HalfBlock ? 1 : -1) : tile.HalfBlock ? -1 : 0;
        }

        private Edge FrameHellBrick(int x, int y, bool reset)
        {
            TileSnapshot tile = Cell(x, y);
            int material = tile.TileType;
            Span<int> neighbors = stackalloc int[8];
            for (int i = 0; i < neighbors.Length; i++)
            {
                Point step = Neighbors[i];
                TileSnapshot other = Cell(x + step.X, y + step.Y);
                int id = other.TileType is >= 63 and <= 68 ? 1 : other.TileType;
                bool cut = i switch
                {
                    0 => other.Slope is 3 or 4 || tile.Slope is 1 or 2,
                    1 => other.Slope is 1 or 2 || tile.Slope is 3 or 4,
                    2 => other.Slope is 1 or 3 || tile.Slope is 2 or 4,
                    3 => other.Slope is 2 or 4 || tile.Slope is 1 or 3,
                    _ => false
                };
                int merged = !other.HasTile || cut ? -1 : material != TileID.Hellstone && Brick(id) && (material != TileID.AshGrass || id != TileID.Ash) ? material : id;
                if (merged >= 0 && !TileID.Sets.Platforms[merged] && (i == 0 && (other.HalfBlock || other.Slope is 1 or 2 || tile.Slope is 3 or 4) ||
                                                                      i == 1 && (other.Slope is 3 or 4 || tile.Slope is 1 or 2))) merged = material;
                if (merged >= 0 && i is 2 or 3 && other.HalfBlock) merged = tile.HalfBlock ? material : other.TileType == material ? merged : -1;
                if ((i == 1 && other.HalfBlock) || tile.HalfBlock && (i == 0 || i is 2 or 3 && merged != material)) merged = -1;
                if (merged >= 0 && TileID.Sets.HellSpecial[material] && TileID.Sets.Ash[merged]) merged = -2;
                if (material == TileID.AshGrass)
                {
                    // SelectFrame 的草皮图集使用草和底土两种邻接身份。
                    merged = merged == material ? TileID.Grass : merged == TileID.Ash ? TileID.Dirt :
                        merged >= 0 && BatchField.IsJunglePassBlock((ushort)merged) ? int.MaxValue : -1;
                }
                neighbors[i] = merged;
            }
            if (material == TileID.Ash)
            {
                neighbors.Replace(TileID.Stone, -2);
                neighbors.Replace(TileID.AshGrass, TileID.Ash);
                for (int i = 0; i < neighbors.Length; i++)
                {
                    if (neighbors[i] < 0 || !TileID.Sets.HellSpecial[neighbors[i]]) continue;
                    if (i < 4)
                    {
                        Point step = Neighbors[i];
                        // 合并探测仍是完整 TileFrame；邻块变帧会继续传播并登记沿途液体。
                        FrameHellNeighbor(x + step.X, y + step.Y, _reframeDepth, underworld: true);
                        if ((_mergeEdges & Opposite[i]) == 0) continue;
                    }
                    neighbors[i] = material;
                }
            }
            byte variant = tile.TileFrameNumber;
            if (reset) Cell(x, y, true).TileFrameNumber = variant = (byte)_random.Next(0, 3);
            (int fx, int fy, Edge edges) = SelectFrame(neighbors, material == TileID.AshGrass ? TileID.Grass : material, variant, ((x + y) & 1) != 0);
            if (fx != tile.FrameX || fy != tile.FrameY)
            {
                ref TileSnapshot framed = ref Cell(x, y, true);
                framed.FrameX = (short)fx;
                framed.FrameY = (short)fy;
            }
            return _mergeEdges = edges;

            // Initialize_TileAndNPCData 的 tileBrick 成员，母本先将这些邻块折成当前砖种再选帧。
            static bool Brick(int id) => id is 1 or 2 or 23 or 25 or 30 or (>= 37 and <= 39) or 41 or (>= 43 and <= 47) or
                53 or 54 or 57 or 59 or 60 or 70 or 75 or 76 or 109 or 112 or (>= 116 and <= 122) or 140 or 147 or 148 or
                (>= 150 and <= 164) or (>= 175 and <= 177) or (>= 179 and <= 183) or 188 or 190 or 191 or (>= 193 and <= 195) or
                (>= 198 and <= 200) or 202 or 203 or 206 or 208 or 225 or 226 or 229 or 234 or (>= 248 and <= 250) or 252 or 253 or
                (>= 255 and <= 268) or 273 or 274 or 311 or 315 or 321 or 322 or (>= 326 and <= 329) or (>= 345 and <= 348) or
                350 or 357 or 369 or 370 or 381 or 383 or 385 or 408 or 409 or (>= 415 and <= 418) or 458 or 459 or
                (>= 472 and <= 474) or (>= 477 and <= 479) or (>= 481 and <= 483) or 492 or 495 or 496 or 498 or
                (>= 500 and <= 503) or 507 or 508 or (>= 512 and <= 517) or (>= 534 and <= 537) or 539 or 540 or 562 or 563 or
                (>= 625 and <= 628) or 633 or 635 or 641 or 659 or 661 or 662 or 666 or 667 or (>= 669 and <= 692);
        }
    }
}
