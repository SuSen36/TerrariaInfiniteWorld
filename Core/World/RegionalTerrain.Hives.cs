using System;
using System.Collections.Generic;
using System.Drawing;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal readonly List<GlobalTilePosition> HiveLarvae = new();
    internal readonly List<(GlobalTilePosition TopLeft, int Width, int Height)> HiveProtectedAreas = new();

    private sealed partial class BatchField
    {
        internal List<Point> LarvaPositions { get; } = new();
        internal List<(Point Origin, Rectangle Bounds, int FirstLarva, int LarvaCount, int FirstProtected, int ProtectedCount)> HiveOrigins { get; } = new();
        // Modified 是区域暂存块的写入日志，涵盖工具函数间接产生的帧和液体队列标记。
        // 每座蜂巢开启新的去重区间，以便两座结构写过同一格时都能登记该格。
        private Rectangle CollectJungleWriteBounds(int[]? starts)
        {
            int left = _settings.Width, top = _settings.Height, right = 0, bottom = 0;
            for (int slot = 0; slot < _blocks.Length; slot++)
            {
                JungleBlock? block = _blocks[slot];
                int start = starts?[slot] ?? 0;
                if (block == null || start == block.Modified.Count) continue;
                ChunkCoord key = new(slot / _rows, slot % _rows);
                int chunkX = checked((int)_geometry.GetChunkStartX(key));
                int chunkY = _geometry.GetChunkStartY(key);
                for (int i = start; i < block.Modified.Count; i++)
                {
                    int index = block.Modified[i];
                    int x = chunkX + index / _geometry.Height, y = chunkY + index % _geometry.Height;
                    left = Math.Min(left, x);
                    top = Math.Min(top, y);
                    right = Math.Max(right, x + 1);
                    bottom = Math.Max(bottom, y + 1);
                    if (starts != null) block.Dirty[index] = false;
                }
                if (starts != null) starts[slot] = block.Modified.Count;
            }
            return right == 0 ? Rectangle.Empty : Rectangle.FromLTRB(left, top, right, bottom);
        }
        private bool InHiveRegion(int x, int y, int margin = 0) => x >= margin && x < _settings.Width - margin && y >= margin && y < _settings.Height - margin;

        private void GenerateHives()
        {
            int[] writeStarts = new int[_blocks.Length];
            double scale = _settings.Width / 4200.0;
            double remaining = 1 + _random.Next((int)(5 * scale), (int)(8 * scale));
            if (_settings.Drunk) remaining *= 0.667;
            int minY = (_region._worldSurface + _region._rockLayer) >> 1;
            for (int attempt = 0; remaining > 0 && attempt < 10000; attempt++)
            {
                Point origin = new(_random.Next(20, _settings.Width - 20), _random.Next(minY, _settings.Height - 300));
                if (_settings.Drunk)
                {
                    _random.Next(20, _settings.Width - 20);
                    _random.Next(_region._worldSurface, _settings.Height - 300);
                }
                int firstLarva = LarvaPositions.Count;
                int firstProtected = Structures.Count;
                if (!PlaceHive(origin)) continue;
                remaining--;
                int patches = _random.Next(5);
                for (int trial = 0; patches > 0 && trial < 10000; trial++)
                {
                    double radius = _random.NextDouble() * 60.0 + 30.0;
                    double angle = _random.NextDouble() * 6.2831854820251465;
                    Point candidate = new(origin.X + (int)(Math.Cos(angle) * radius), origin.Y + (int)(Math.Sin(angle) * radius));
                    if (candidate.X > 50 && candidate.X < _settings.Width - 50 && PlaceHoneyPatch(candidate)) patches--;
                }
                Rectangle bounds = CollectJungleWriteBounds(writeStarts);
                PlacedStructures.Add((StructureType.Hive, origin.X, origin.Y, bounds));
                HiveOrigins.Add((origin, bounds, firstLarva, LarvaPositions.Count - firstLarva, firstProtected, Structures.Count - firstProtected));
            }
            long regionStart = _geometry.GetChunkStartX(new ChunkCoord(_firstChunk, 0));
            foreach (Point larva in LarvaPositions) _region.HiveLarvae.Add(new(checked(regionStart + larva.X), larva.Y));
            foreach (Rectangle area in Structures)
                _region.HiveProtectedAreas.Add((new(checked(regionStart + area.Left), area.Top), area.Width, area.Height));
            // FinishEdits 接收每个索引一次，保留该格首次写入顺序和最后一次写入的快照。
            foreach (JungleBlock? block in _blocks)
            {
                if (block == null || block.Modified.Count == 0) continue;
                int unique = 0;
                for (int i = 0; i < block.Modified.Count; i++)
                {
                    int index = block.Modified[i];
                    if (block.Dirty[index]) continue;
                    block.Dirty[index] = true;
                    block.Modified[unique++] = index;
                }
                block.Modified.RemoveRange(unique, block.Modified.Count - unique);
            }
        }

        private bool PlaceHive(Point origin)
        {
            Rectangle area = new(origin.X - 50, origin.Y - 50, 100, 100);
            if (area.Left < 0 || area.Top < 0 || area.Right >= _settings.Width || area.Bottom >= _settings.Height) return false;
            const int hiveRadius = 15;
            int solid = 0, jungle = 0, grass = 0;
            for (int dy = -hiveRadius; dy <= hiveRadius; dy++)
            {
                // 剩余行即便全部填满丛林材料也达不到 75% 时，后续检测已无意义。
                int remaining = (hiveRadius - dy + 1) * (2 * hiveRadius + 1);
                if (jungle + remaining < 3 * (solid - jungle)) break;
                int radius = Math.Min(hiveRadius, (int)Math.Sqrt(256 - dy * dy));
                for (int dx = -radius; dx <= radius; dx++)
                {
                    ref readonly TileSnapshot tile = ref Cell(origin.X + dx, origin.Y + dy);
                    if (!tile.HasTile || tile.Inactive || !IsJunglePassBlock(tile.TileType)) continue;
                    solid++;
                    if (tile.TileType is 59 or 60) jungle++;
                    if (tile.TileType == 60) grass++;
                }
            }
            if (grass < 2 || jungle * 4 < solid * 3 || TooCloseToImportantLocations(origin) || !CanPlaceJungleStructure(area, 0)) return false;
            (double X, double Y) end = (origin.X, origin.Y);
            int branches = _random.Next(2, 5);
            if (_settings.Drunk)
            {
                branches += _random.Next(7, 10);
            }
            else if (_settings.Remix)
            {
                branches += _random.Next(2, 5);
            }
            Span<Point> ends = stackalloc Point[branches];
            for (int i = 0; i < branches; i++)
            {
                (double X, double Y) nextEnd = end;
                int tunnels = _random.Next(2, 5);
                for (int j = 0; j < tunnels; j++)
                {
                    nextEnd = CreateHiveTunnel((int)end.X, (int)end.Y, _random);
                }
                end = nextEnd;
                ends[i] = new Point((int)end.X, (int)end.Y);
            }
            FrameOutAllHiveContents(origin, 50);
            foreach (Point endpoint in ends)
            {
                int x = endpoint.X;
                int y = endpoint.Y;
                int direction = 1;
                if (_random.Next(2) == 0)
                {
                    direction = -1;
                }
                bool tooFar = false;
                while (InHiveRegion(x, y, 10) && BadSpotForHoneyFall(x, y))
                {
                    x += direction;
                    if (Math.Abs(x - endpoint.X) > 50)
                    {
                        tooFar = true;
                        break;
                    }
                }
                if (!tooFar)
                {
                    x += direction;
                    if (!SpotActuallyNotInHive(x, y))
                    {
                        CreateBlockedHoneyCube(x, y);
                        CreateDentForHoneyFall(x, y, direction);
                    }
                }
            }
            CreateStandForLarva(end);
            if (_settings.Drunk)
            {
                for (int l = 0; l < 1000; l++)
                {
                    (double X, double Y) candidate = end;
                    candidate.X += _random.Next(-50, 51);
                    candidate.Y += _random.Next(-50, 51);
                    if (InHiveRegion((int)candidate.X, (int)candidate.Y) && (end.X - candidate.X) * (end.X - candidate.X) + (end.Y - candidate.Y) * (end.Y - candidate.Y) > 100.0)
                    {
                        TileSnapshot tile = Cell((int)candidate.X, (int)candidate.Y);
                        if (!tile.HasTile && tile.WallType == 86)
                        {
                            CreateStandForLarva(candidate);
                            break;
                        }
                    }
                }
            }
            Structures.Add(Rectangle.Inflate(area, 5, 5));
            return true;
        }

        private void FrameOutAllHiveContents(Point origin, int squareHalfWidth)
        {

            int num = Math.Max(10, origin.X - squareHalfWidth);
            int num2 = Math.Min(_settings.Width - 10, origin.X + squareHalfWidth);
            int num3 = Math.Max(10, origin.Y - squareHalfWidth);
            int num4 = Math.Min(_settings.Height - 10, origin.Y + squareHalfWidth);
            for (int i = num; i < num2; i++)
            {
                for (int j = num3; j < num4; j++)
                {
                    TileSnapshot tile = Cell(i, j);
                    if (tile.HasTile && tile.TileType == 225)
                    {
                        FrameJungleNeighbors(i, j);
                    }
                    if (tile.WallType == 86)
                    {
                        SquareWallFrame(i, j);
                    }
                }
            }
        }

        private (double X, double Y) CreateHiveTunnel(int i, int j, Random random)
        {

            double radius = random.Next(12, 21);
            double remaining = random.Next(10, 21);
            if (_settings.Drunk)
            {
                radius = random.Next(8, 26);
                remaining = random.Next(10, 41);
                double scale = (double)_settings.Width / 4200.0;
                scale = (scale + 1.0) / 2.0;
                radius *= scale;
                remaining *= scale;
            }
            else if (_settings.Remix)
            {
                radius += (double)random.Next(3);
            }
            double initialRadius = radius;
            (double X, double Y) position = (i, j);
            (double X, double Y) velocity = ((double)random.Next(-10, 11) * 0.2, (double)random.Next(-10, 11) * 0.2);
            while (radius > 0.0 && remaining > 0.0)
            {
                if (position.Y > (double)(_settings.Height - 250))
                {
                    remaining = 0.0;
                }
                radius = initialRadius * (1.0 + (double)random.Next(-20, 20) * 0.01);
                remaining -= 1.0;
                int left = (int)(position.X - radius);
                int right = (int)(position.X + radius);
                int top = (int)(position.Y - radius);
                int bottom = (int)(position.Y + radius);
                if (left < 1)
                {
                    left = 1;
                }
                if (right > _settings.Width - 1)
                {
                    right = _settings.Width - 1;
                }
                if (top < 1)
                {
                    top = 1;
                }
                if (bottom > _settings.Height - 1)
                {
                    bottom = _settings.Height - 1;
                }
                for (int k = left; k < right; k++)
                {
                    double dx = Math.Abs((double)k - position.X);
                    for (int l = top; l < bottom; l++)
                    {
                        // 终止条件只影响下一步。当前截面仍须逐格推进随机流并写入。
                        if (remaining > 0.0 && (!InHiveRegion(k, l, 50) ||
                            Cell(k - 10, l).WallType == 87 || Cell(k + 10, l).WallType == 87 ||
                            Cell(k, l - 10).WallType == 87 || Cell(k, l + 10).WallType == 87 ||
                            l < _region._worldSurface && Cell(k, l - 5).WallType == 0))
                        {
                            remaining = 0.0;
                        }
                        double dy = Math.Abs((double)l - position.Y);
                        double distance = Math.Sqrt(dx * dx + dy * dy);
                        if (distance < initialRadius * 0.4 * (1.0 + (double)random.Next(-10, 11) * 0.005))
                        {
                            bool filled = random.Next(3) == 0 || _settings.Drunk;
                            ref TileSnapshot core = ref Cell(k, l, true);
                            if (filled) core.LiquidAmount = byte.MaxValue;
                            core.LiquidType = (ushort)LiquidID.Honey;
                            core.WallType = 86;
                            core.HasTile = false;
                            core.HalfBlock = false;
                            core.Slope = 0;
                        }
                        else if (distance < initialRadius * 0.75 * (1.0 + (double)random.Next(-10, 11) * 0.005))
                        {
                            ref TileSnapshot editedTile = ref Cell(k, l, true);
                            editedTile.LiquidAmount = 0;
                            if (editedTile.WallType != 86)
                            {
                                editedTile.HasTile = true;
                                editedTile.HalfBlock = false;
                                editedTile.Slope = 0;
                                editedTile.TileType = 225;
                            }
                        }
                        if (distance < initialRadius * 0.6 * (1.0 + (double)random.Next(-10, 11) * 0.005))
                        {
                            ref TileSnapshot editedTile = ref Cell(k, l, true);
                            editedTile.WallType = 86;
                            if (_settings.Drunk && random.Next(2) == 0)
                            {
                                editedTile.LiquidAmount = byte.MaxValue;
                                editedTile.LiquidType = (ushort)LiquidID.Honey;
                            }
                        }
                    }
                }
                position.X += velocity.X;
                position.Y += velocity.Y;
                remaining -= 1.0;
                velocity.Y += (double)random.Next(-10, 11) * 0.05;
                velocity.X += (double)random.Next(-10, 11) * 0.05;
            }
            return position;
        }

        private bool TooCloseToImportantLocations(Point origin)
        {

            int x = origin.X;
            int y = origin.Y;
            int num = 150;
            for (int i = x - num; i < x + num; i += 10)
            {
                if (i <= 0 || i > _settings.Width - 1)
                {
                    continue;
                }
                for (int j = y - num; j < y + num; j += 10)
                {
                    if (j > 0 && j <= _settings.Height - 1)
                    {
                        TileSnapshot tile = Cell(i, j);
                        if (tile.HasTile && tile.TileType == 226)
                        {
                            return true;
                        }
                        if (tile.WallType == 83 || tile.WallType == 3 || tile.WallType == 87)
                        {
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        private void CreateDentForHoneyFall(int x, int y, int dir)
        {
            dir *= -1;
            y++;
            int num = 0;
            while ((num < 4 || SolidJungleCell(x, y)) && x > 10 && x < _settings.Width - 10)
            {
                num++;
                x += dir;
                if (SolidJungleCell(x, y))
                {
                    TileSnapshot above = Cell(x, y - 1);
                    if (Cell(x, y).TileType is not (10 or 48 or 137 or 138 or 232 or 380 or 387 or 388 or 476 or 484 or 664 or 665 or 190 or 30) &&
                        (!above.HasTile || above.TileType is not (21 or 26 or 77 or 88 or 235 or 237 or 441 or 467 or 468 or 470 or 475 or 488 or 597)))
                        Cell(x, y, true).HalfBlock = !Cell(x, y).HalfBlock;
                    if (!Cell(x, y + 1).HasTile)
                    {
                        ref TileSnapshot editedTile = ref Cell(x, y + 1, true);
                        editedTile.HasTile = true;
                        editedTile.TileType = 225;
                    }
                }
            }
        }

        private void CreateBlockedHoneyCube(int x, int y)
        {
            for (int i = x - 1; i <= x + 2; i++)
            {
                for (int j = y - 1; j <= y + 2; j++)
                {
                    if (i >= x && i <= x + 1 && j >= y && j <= y + 1)
                    {
                        ref TileSnapshot editedTile = ref Cell(i, j, true);
                        editedTile.HasTile = false;
                        editedTile.LiquidAmount = byte.MaxValue;
                        editedTile.LiquidType = (ushort)LiquidID.Honey;
                    }
                    else
                    {
                        ref TileSnapshot editedTile = ref Cell(i, j, true);
                        editedTile.HasTile = true;
                        editedTile.TileType = 225;
                    }
                }
            }
        }

        private bool SpotActuallyNotInHive(int x, int y)
        {
            for (int i = x - 1; i <= x + 2; i++)
            {
                for (int j = y - 1; j <= y + 2; j++)
                {
                    if (i < 10 || i > _settings.Width - 10)
                    {
                        return true;
                    }
                    TileSnapshot tile = Cell(i, j);
                    if (tile.HasTile && tile.TileType != 225)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private bool BadSpotForHoneyFall(int x, int y)
        {
            if (Cell(x, y).HasTile && Cell(x, y + 1).HasTile && Cell(x + 1, y).HasTile)
            {
                return !Cell(x + 1, y + 1).HasTile;
            }
            return true;
        }

        private void CreateStandForLarva((double X, double Y) position)
        {

            if (LarvaPositions.Count < 99)
                LarvaPositions.Add(new Point(Math.Clamp((int)position.X, 5, _settings.Width - 5), Math.Clamp((int)position.Y, 5, _settings.Height - 5)));
            int num = (int)position.X;
            int num2 = (int)position.Y;
            for (int i = num - 1; i <= num + 1 && i > 0 && i < _settings.Width; i++)
            {
                for (int j = num2 - 2; j <= num2 + 1 && j > 0 && j < _settings.Height; j++)
                {
                    if (j != num2 + 1)
                    {
                        Cell(i, j, true).HasTile = false;
                        continue;
                    }
                    {
                        ref TileSnapshot editedTile = ref Cell(i, j, true);
                        editedTile.HasTile = true;
                        editedTile.TileType = 225;
                        editedTile.Slope = 0;
                        editedTile.HalfBlock = false;
                    }
                }
            }
        }

        private void PlaceHiveLarvae()
        {
            foreach (GlobalTilePosition position in _region.HiveLarvae)
            {
                int x = ChunkGeometry.FloorMod(position.X, _settings.Width), y = position.Y;
                bool supported = true;
                for (int col = x - 1; col <= x + 1; col++)
                {
                    for (int row = y - 2; row <= y; row++) Cell(col, row, true).HasTile = false;
                    ref TileSnapshot ground = ref Cell(col, y + 1, true);
                    ground.HasTile = true;
                    ground.TileType = TileID.Hive;
                    ground.Slope = 0;
                    ground.HalfBlock = false;
                    supported &= !ground.Inactive;
                }
                if (!PreparePlantPlacement((x, y), TileID.Larva)) continue;
                if (supported)
                {
                    for (int col = x - 1; col <= x + 1; col++)
                    for (int row = y - 2; row <= y; row++)
                    {
                        ref TileSnapshot part = ref Cell(col, row, true);
                        part.HasTile = true;
                        part.TileType = TileID.Larva;
                        part.FrameX = (short)((col - x + 1) * 18);
                        part.FrameY = (short)((row - y + 2) * 18);
                    }
                }
                FrameDecorationSquare(x, y);
                if (Cell(x, y).HasTile) FrameDecorationSquare(x, y);
            }
        }

        private bool PlaceHoneyPatch(Point origin)
        {
            if (!InHiveRegion(origin.X, origin.Y, 10) || SolidJungleCell(origin.X, origin.Y)) return false;
            int y = origin.Y;
            int limit = Math.Min(y + 80, _settings.Height - 10);
            while (y < limit)
            {
                TileSnapshot floor = Cell(origin.X, y);
                if (floor.HasTile && IsJunglePassSolid(floor.TileType)) break;
                y++;
            }
            if (y == limit) return false;
            Point center = new(origin.X, y + 2);
            Rectangle patch = new(center.X - 8, center.Y - 8, 16, 16);
            if (!InHiveRegion(center.X, center.Y, 10)) return false;
            const int requiredSolid = 20;
            int solid = 0;
            for (int dy = -8; dy <= 8 && solid < requiredSolid; dy++)
            {
                int radius = Math.Min(8, (int)Math.Sqrt(81 - dy * dy));
                for (int dx = -radius; dx <= radius; dx++)
                {
                    TileSnapshot tile = Cell(center.X + dx, center.Y + dy);
                    if (tile.HasTile && !tile.Inactive && IsJunglePassBlock(tile.TileType)) solid++;
                }
            }
            if (solid < requiredSolid || !CanPlaceJungleStructure(patch, 0)) return false;
            for (int dy = -8; dy <= 8; dy++)
            {
                int radius = Math.Min(8, (int)Math.Sqrt(81 - dy * dy));
                for (int dx = -radius; dx <= radius; dx++)
                {
                    if (_random.NextDouble() <= Math.Min(1.0, Math.Sqrt(dx * dx + dy * dy) / 10.0)) continue;
                    TileSnapshot tile = Cell(center.X + dx, center.Y + dy);
                    if (tile.HasTile && !tile.Inactive && IsJunglePassBlock(tile.TileType))
                        SetHoneyPatchTile(new Point(center.X + dx, center.Y + dy), 229);
                }
            }
            HashSet<Point> water = new();
            for (int dy = -3; dy <= 3; dy++)
            {
                double scaled = 4.0 / 3.0 * dy;
                int radius = Math.Min(4, (int)Math.Sqrt(25 - scaled * scaled));
                for (int dx = -radius; dx <= radius; dx++)
                {
                    _random.NextDouble();
                    int left = 0, right = 0, top = 0, bottom = 0;
                    if (_random.NextDouble() < 0.3)
                    {
                        left = _random.Next(-1, 1);
                        right = _random.Next(0, 2);
                        top = _random.Next(-1, 1);
                        bottom = _random.Next(0, 2);
                    }
                    for (int col = dx + left; col <= dx + right; col++)
                        for (int row = dy + top; row <= dy + bottom; row++)
                        {
                            int x = center.X + col, tileY = center.Y + row;
                            ref TileSnapshot tile = ref Cell(x, tileY);
                            if (!tile.HasTile || tile.Inactive || !IsJunglePassBlock(tile.TileType)) continue;
                            Cell(x, tileY, true);
                            tile.Slope = 0;
                            tile.HalfBlock = tile.HasTile = tile.Inactive = false;
                            FrameJungleTile(x + 1, tileY);
                            FrameJungleTile(x - 1, tileY);
                            FrameJungleTile(x, tileY + 1);
                            FrameJungleTile(x, tileY - 1);
                            if (row < 0 || row > 3 || col < -6 || col > 6) continue;
                            water.Add(new Point(col, row));
                            tile.LiquidAmount = byte.MaxValue;
                            tile.LiquidType = (ushort)LiquidID.Honey;
                        }
                }
            }
            foreach (Point cell in water)
            {
                if (cell.Y < 1 || cell.Y > 3 || Cell(center.X + cell.X, center.Y + cell.Y + 1).HasTile) continue;
                bool edge = false;
                for (int dx = -1; dx <= 1 && !edge; dx++)
                    for (int dy = -1; dy <= 1 && !edge; dy++)
                        edge = !water.Contains(new Point(cell.X + dx, cell.Y + dy));
                if (edge) SetHoneyPatchTile(new Point(center.X + cell.X, center.Y + cell.Y + 1), 59);
            }
            Structures.Add(patch);
            return true;
        }

        private void SetHoneyPatchTile(Point position, ushort type)
        {
            int x = position.X, y = position.Y;
            ref TileSnapshot tile = ref Cell(x, y, true);
            tile.HasTile = true;
            tile.TileType = type;
            tile.WallType = 0;
            tile.WallFrameBits &= 3;
            tile.FrameX = tile.FrameY = 0;
            tile.TileColor = tile.WallColor = tile.LiquidAmount = tile.Slope = 0;
            tile.LiquidType = (ushort)LiquidID.Water;
            tile.HalfBlock = tile.InvisibleBlock = tile.InvisibleWall = tile.FullbrightBlock = tile.FullbrightWall = tile.CheckingLiquid = false;
            FrameJungleTile(x, y, true);
            FrameJungleTile(x + 1, y, true);
            FrameJungleTile(x - 1, y, true);
            FrameJungleTile(x, y + 1, true);
            FrameJungleTile(x, y - 1, true);
        }
    }
}
