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
        private void GenerateStoneBiomes(bool marble)
        {
            int width = _settings.Width, height = _settings.Height;
            double scale = marble ? (double)width * height / 5040000.0 : width / 4200.0;
            int minimum = marble ? _settings.MarbleMin : _settings.GraniteMin;
            int maximum = marble ? _settings.MarbleMax : _settings.GraniteMax;
            int count = _random.Next(minimum < 0 ? (int)(4 * scale) : minimum, (maximum < 0 ? (int)(8 * scale) : maximum) + 1);
            int margin = marble ? 80 : 100;
            double band = (double)(width - 2 * margin) / count;
            List<Point> granite = new(count);
            int attempts = 0;
            for (int slot = 0; slot < count;)
            {
                int start = (int)((double)slot / count * (width - 2 * margin)) + margin;
                int x = _random.Next(start, start + (int)band);
                int y = _random.Next(_region._lastRock + 20, height - 220);
                if (_settings.Remix)
                {
                    x = _random.Next(start, start + (int)band);
                    y = _random.Next(_region._lastSurface + 100, _region._lastRock);
                }
                while (x > width * 0.45 && x < width * 0.55) x = _random.Next(380, width - 380);
                attempts++;
                bool allowed = true;
                int endX = Math.Min(width - 1, x + 50), endY = Math.Min(height - 1, y + 50);
                for (int col = Math.Max(0, x - 50); allowed && col <= endX; col++)
                {
                    for (int row = Math.Max(0, y - 50); allowed && row <= endY;)
                    {
                        ReadOnlySpan<TileSnapshot> run = ReadStoneColumn(col, row, endY - row + 1);
                        foreach (ref readonly TileSnapshot tile in run)
                        {
                            if (!(tile.HasTile && tile.TileType is 368 or 367 or 147 or 161 or 162 or 70 or 72 or 396 or 397) && tile.WallType is not (187 or 216)) continue;
                            allowed = false;
                            break;
                        }
                        row += run.Length;
                    }
                }
                if (allowed && (marble || !Cell(x, y).HasTile))
                {
                    if (marble)
                    {
                        PlaceMarble(new Point(x,y));
                        attempts = 0;
                    }
                    else granite.Add(new Point(x,y));
                    slot++;
                }
                else if (attempts > width * 10) break;
            }
            foreach (Point center in granite)
                if (!Cell(center.X, center.Y).HasTile) PlaceGranite(center);
        }

        private void PlaceMarble(Point origin)
        {
            const int scale = 3;
            int width = _random.Next(80, 150) / scale, height = _random.Next(40, 60) / scale;
            int hollow = (height * scale - _random.Next(20, 30)) / scale;
            origin.Offset(-width * scale / 2, -height * scale / 2);
            (int Shape, bool Wall)[,] slabs = new (int, bool)[width + 2, height + 2];
            for (int x = -1; x <= width; x++)
            {
                double position = (double)(x - width / 2) / width + 0.5;
                int taper = (int)((0.5 - Math.Abs(position - 0.5)) * 5.0) - 2;
                for (int y = -1; y <= height; y++)
                {
                    bool ground = false;
                    for (int i = 0; !ground && i < scale; i++)
                        for (int j = 0; j < scale; j++)
                            if (StoneSolidOrSloped(origin.X + x * scale + i, origin.Y + y * scale + j)) { ground = true; break; }
                    int distance = Math.Abs(y - height / 2) - hollow / 4 + taper;
                    bool wall = true, solid = false;
                    if (distance > 3) { solid = ground; wall = false; }
                    else if (distance > 0) { solid = y > height / 2 || ground; wall = y < height / 2 || distance <= 2; }
                    else if (distance == 0) solid = _random.Next(2) == 0 && (y > height / 2 || ground);
                    if (Math.Abs(position - 0.5) > 0.35 + _random.NextDouble() * 0.1 && !ground) wall = solid = false;
                    slabs[x + 1, y + 1] = (solid ? 15 : 0, wall);
                }
            }
            for (int x = 1; x <= width; x++)
                for (int y = 1; y <= height; y++)
                {
                    if (slabs[x, y].Shape == 0) continue;
                    int mask = (slabs[x,y-1].Shape != 0 ? 8 : 0) | (slabs[x,y+1].Shape != 0 ? 4 : 0) |
                        (slabs[x-1,y].Shape != 0 ? 2 : 0) | (slabs[x+1,y].Shape != 0 ? 1 : 0);
                    slabs[x,y].Shape = mask is 10 or 9 or 6 or 5 or 4 ? mask : 15;
                }
            int rx = width / 2, ry = height / 2;
            double left = _random.NextDouble() * 2 - 1, center = _random.NextDouble() * 2 - 1, right = _random.NextDouble() * 2 - 1;
            double offset = 0;
            for (int x = 0; x <= width; x++)
            {
                double dx = (double)ry / rx * (x - rx);
                int radius = Math.Min(ry, (int)Math.Sqrt(Math.Max(0.0, (ry + 1) * (ry + 1) - dx * dx)));
                offset += x >= rx ? center + (right - center) * ((double)x / rx - 1) : left + (center - left) * ((double)x / rx);
                for (int y = ry - radius; y <= ry + radius; y++)
                {
                    (int shape, bool wall) = slabs[x+1,y+1];
                    int low = 0, high = scale;
                    for (int i = -1; i <= scale; i++)
                    {
                        if ((i == -1 || i == scale) && _random.Next(2) == 0) continue;
                        if (_random.Next(2) == 0) low--;
                        if (_random.Next(2) == 0) high++;
                        for (int j = low; j < high; j++)
                        {
                            int col = origin.X + x * scale + i, row = origin.Y + y * scale + (int)offset + j;
                            ref TileSnapshot tile = ref Cell(col,row,true);
                            ResetStone(ref tile, _settings.Drunk ? (ushort)368 : (ushort)367);
                            tile.HasTile = shape switch { 0 => false, 4 => j >= scale / 2, 5 => i >= scale - j, 6 => i < j, 9 => i > j, 10 => i < scale - j, _ => true };
                            if (wall) tile.WallType = _settings.Drunk ? (ushort)180 : (ushort)178;
                            Frame(col,row,true); Frame(col+1,row,true); Frame(col-1,row,true); Frame(col,row+1,true); Frame(col,row-1,true);
                            SquareWallFrame(col,row);
                            SmoothStone(col,row);
                            if (StoneSolid(col,row-1) && _random.Next(4) == 0) PlaceStoneTight(col,row);
                            if (StoneSolid(col,row) && _random.Next(4) == 0) PlaceStoneTight(col,row-1);
                        }
                    }
                }
            }
            Structures.Add(new Rectangle(origin.X, origin.Y, width * scale, height * scale));
        }

        private static void ResetStone(ref TileSnapshot tile, ushort type)
        {
            ushort previous = tile.TileType;
            tile = new TileSnapshot { HasTile = true, WallType = tile.WallType,
                TileType = previous is 7 or 166 or 6 or 167 or 9 or 168 or 8 or 169 or 22 or 204 or 37 or 58 or 107 or 221 or 108 or 222 or 111 or 223 or 211 ? previous : type };
        }

        // owner 内同一列的格子连续。只加载当前段，选址提前失败时不触碰下一 owner。
        private ReadOnlySpan<TileSnapshot> ReadStoneColumn(int x, int y, int count)
        {
            (int colSlot, int colCell) = _columnIndex[x];
            (int rowSlot, int rowCell) = _rowIndex[y];
            JungleBlock block = _blocks[colSlot + rowSlot] ??= LoadInput(_geometry.GetChunkCoord(x, y));
            return block.Tiles.AsSpan(colCell + rowCell, Math.Min(count, _geometry.Height - rowCell));
        }

        private static bool StoneSolidOrSloped(in TileSnapshot tile) =>
            tile.HasTile && !tile.Inactive && tile.TileType is not (165 or 187 or 484 or 485);

        private bool StoneSolidOrSloped(int x, int y) => StoneSolidOrSloped(in Cell(x, y));

        private static bool StoneSolid(in TileSnapshot tile) => StoneSolidOrSloped(in tile) && !tile.HalfBlock && tile.Slope == 0;

        private bool StoneSolid(int x, int y) => StoneSolid(in Cell(x, y));

        private void SmoothStone(int x, int y)
        {
            Smooth(x+1,y); Smooth(x-1,y); Smooth(x,y+1); Smooth(x,y-1); Smooth(x,y);
            void Smooth(int col, int row)
            {
                ref TileSnapshot tile = ref Cell(col,row);
                if (StoneSolidOrSloped(in tile) && tile.TileType is not (190 or 30))
                {
                    ref TileSnapshot upper = ref Cell(col,row-1);
                    bool above = upper.HasTile && !upper.Inactive;
                    int mask = (above ? 8 : 0) | (StoneSolidOrSloped(col,row+1) ? 4 : 0) | (StoneSolidOrSloped(col-1,row) ? 2 : 0) | (StoneSolidOrSloped(col+1,row) ? 1 : 0);
                    if (mask is not (10 or 9) || StoneSolidOrSloped(in upper))
                    {
                        byte slope = mask switch { 10 => 3, 9 => 4, 6 => 1, 5 => 2, _ => 0 };
                        if (tile.Slope != slope || tile.HalfBlock != (mask == 4))
                        {
                            Cell(col,row,true);
                            tile.Slope = slope;
                            tile.HalfBlock = mask == 4;
                        }
                    }
                }
            }
        }

        private void PlaceStoneTight(int x, int y)
        {
            if (Cell(x,y).LiquidType != LiquidID.Shimmer)
            {
                PlaceStoneDecoration(x,y,_random.Next(2) == 0,_random.Next(3));
                if (Cell(x,y).TileType == 165) CheckStoneDecoration(x,y);
            }
        }

        internal void CheckStoneDecoration(int x, int y)
        {
            TileSnapshot part = Cell(x,y);
            bool single = part.FrameY is 72 or 90;
            bool ceiling = part.FrameY is 72 or 18 or 0;
            int top = part.FrameY is 18 or 54 ? y-1 : y;
            int height = single ? 1 : 2;
            int support = ceiling ? top-1 : top+height;
            int style = Cell(x,support).TileType switch { 1 => 1, 147 or 161 => 0, 396 or 397 => 7,
                368 => 8, 367 => 9, 200 => 12, 164 => 10, 163 => 11, 117 or 402 or 403 => 4,
                25 or 398 or 400 => 5, 203 or 399 or 401 => 6, _ => -1 };
            bool valid = StoneSolid(x,support) && style >= 0 && Cell(x,top).FrameX / 54 is not (2 or 3);
            if (!single) valid &= Cell(x,top).TileType == Cell(x,top+1).TileType && Cell(x,top).FrameX == Cell(x,top+1).FrameX;
            if (valid && Cell(x,top).FrameX / 54 != style)
            {
                short frame = (short)(style * 54 + _random.Next(3) * 18);
                for (int row=top; row<top+height; row++) Cell(x,row,true).FrameX = frame;
            }
            else if (!valid)
            {
                for (int row = top; row < top+height; row++)
                {
                    ref TileSnapshot tile = ref Cell(x,row);
                    if (!tile.HasTile || tile.TileType != Cell(x,y).TileType) continue;
                    Cell(x,row,true);
                    tile.HasTile = tile.HalfBlock = tile.Inactive = tile.InvisibleBlock = tile.FullbrightBlock = false;
                    tile.FrameX = tile.FrameY = -1;
                    tile.TileType = tile.TileFrameNumber = tile.TileColor = 0;
                    for (int col=x-1; col<=x+1; col++)
                        for (int j=row-1; j<=row+1; j++) Frame(col,j,col==x && j==row);
                }
            }
        }

        private void PlaceStoneDecoration(int x, int y, bool small, int variation)
        {
            bool ceiling = StoneSolid(x,y-1) && !Cell(x,y).HasTile && !Cell(x,y+1).HasTile;
            bool floor = !ceiling && StoneSolid(x,y+1) && !Cell(x,y).HasTile && !Cell(x,y-1).HasTile;
            if (ceiling || floor)
            {
                ushort support = Cell(x,ceiling ? y-1 : y+1).TileType;
                int style = support switch { 147 or 161 or 163 or 164 or 200 when ceiling => 0, 1 => 54, 225 => 162,
                    396 or 397 => 378, 368 => 432, 367 => 486, _ => -1 };
                if (style >= 0)
                {
                    small |= support == 225;
                    int top = ceiling || small ? y : y-1;
                    int frame = small ? (ceiling ? 72 : 90) : (ceiling ? 0 : 36);
                    for (int part = 0; part < (small ? 1 : 2); part++)
                    {
                        ref TileSnapshot tile = ref Cell(x,top+part,true);
                        tile.HasTile = true;
                        tile.TileType = 165;
                        tile.FrameX = (short)(style + variation * 18);
                        tile.FrameY = (short)(frame + part * 18);
                    }
                }
            }
        }
    }
}
