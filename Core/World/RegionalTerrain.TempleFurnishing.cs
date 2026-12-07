using System;
using System.Collections.Generic;
using System.Drawing;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void FurnishTemple(Rectangle bounds, int tRooms)
        {
            _caveTempleSolid = _caveWoodSolid = true;
            int tLeft = bounds.Left;
            int tRight = bounds.Right;
            int tTop = bounds.Top;
            int tBottom = bounds.Bottom;
            
            double num = (double)tRooms * 1.9;
            num *= 1.0 + (double)_random.Next(-15, 16) * 0.01;
            int num2 = 0;
            while (num > 0.0)
            {
                int num3 = _random.Next(tLeft, tRight);
                int num4 = _random.Next(tTop, tBottom);
                if (Cell(num3, num4).WallType == 87 && !Cell(num3, num4).HasTile)
                {
                    if (PlaceTempleTrap(num3, num4))
                    {
                        num -= 1.0;
                        num2 = 0;
                    }
                    else
                    {
                        num2++;
                    }
                }
                else
                {
                    num2++;
                }
                if (num2 > 100)
                {
                    num2 = 0;
                    num -= 1.0;
                }
            }
            _caveWoodSolid = false;
            double num5 = (double)tRooms * 0.35;
            num5 *= 1.0 + (double)_random.Next(-15, 16) * 0.01;
            int contain = 1293;
            num2 = 0;
            while (num5 > 0.0)
            {
                int num6 = _random.Next(tLeft, tRight);
                int num7 = _random.Next(tTop, tBottom);
                if (Cell(num6, num7).WallType == 87 && !Cell(num6, num7).HasTile && PlaceStructureChest(num6, num7, contain, 16, nearCheck: true))
                {
                    num5 -= 1.0;
                    num2 = 0;
                }
                num2++;
                if (num2 > 10000)
                {
                    break;
                }
            }
            double num8 = (double)tRooms * 1.25;
            num8 *= 1.0 + (double)_random.Next(-25, 36) * 0.01;
            num2 = 0;
            while (num8 > 0.0)
            {
                num2++;
                int num9 = _random.Next(tLeft, tRight);
                int num10 = _random.Next(tTop, tBottom);
                if (Cell(num9, num10).WallType != 87 || Cell(num9, num10).HasTile)
                {
                    continue;
                }
                int num11 = num9;
                int num12 = num10;
                while (!Cell(num11, num12).HasTile)
                {
                    num12++;
                    if (num12 > tBottom)
                    {
                        break;
                    }
                }
                num12--;
                if (num12 <= tBottom)
                {
                    PlaceRegionalStatue(new Point(num11, num12), new Point(105, _random.Next(43, 46)));
                    if (Cell(num11, num12).TileType == 105)
                    {
                        num8 -= 1.0;
                    }
                }
            }
            double num13 = (double)tRooms * 1.35;
            num13 *= 1.0 + (double)_random.Next(-15, 26) * 0.01;
            num2 = 0;
            while (num13 > 0.0)
            {
                num2++;
                int num14 = _random.Next(tLeft, tRight);
                int num15 = _random.Next(tTop, tBottom);
                if (Cell(num14, num15).WallType == 87 && !Cell(num14, num15).HasTile)
                {
                    int num16 = num14;
                    int num17 = num15;
                    while (!Cell(num16, num17).HasTile)
                    {
                        num17++;
                        if (num17 > tBottom)
                        {
                            break;
                        }
                    }
                    num17--;
                    if (num17 <= tBottom)
                    {
                        switch (_random.Next(3))
                        {
                        case 0:
                            PlaceTempleFurniture(new Point(num16, num17), new Point(18, 10));
                            if (Cell(num16, num17).TileType == 18)
                            {
                                num13 -= 1.0;
                            }
                            break;
                        case 1:
                            PlaceTempleFurniture(new Point(num16, num17), new Point(14, 9));
                            if (Cell(num16, num17).TileType == 14)
                            {
                                num13 -= 1.0;
                            }
                            break;
                        case 2:
                            PlaceTempleFurniture(new Point(num16, num17), new Point(15, 12));
                            if (Cell(num16, num17).TileType == 15)
                            {
                                num13 -= 1.0;
                            }
                            break;
                        }
                    }
                }
                if (num2 > 10000)
                {
                    break;
                }
            }
            int num18 = 1;
            if (_settings.Width > 4200)
            {
                num18++;
            }
            if (_settings.Width > 6400)
            {
                num18 += _random.Next(2);
            }
            num2 = 0;
            while (num18 > 0)
            {
                num2++;
                int num19 = _random.Next(tLeft, tRight);
                int num20 = _random.Next(tTop, tBottom);
                if (Cell(num19, num20).WallType == 87 && !Cell(num19, num20).HasTile)
                {
                    bool flag = false;
                    for (int i = -70; i <= 70; i++)
                    {
                        for (int j = -70; j <= 70; j++)
                        {
                            int x = i + num19;
                            int y = j + num20;
                            if (x < 5 || y < 5 || x >= _settings.Width - 5 || y >= _settings.Height - 5)
                            {
                                continue;
                            }
                            TileSnapshot tile = Cell(x, y);
                            if (tile.HasTile)
                            {
                                if (tile.TileType == 240)
                                {
                                    flag = true;
                                    break;
                                }
                                if (i >= -4 && i <= 4 && j >= -4 && j <= 4 && tile.TileType == 226)
                                {
                                    flag = true;
                                    break;
                                }
                            }
                        }
                        if (flag)
                        {
                            break;
                        }
                    }
                    if (flag)
                    {
                        continue;
                    }
                    if (PlaceTempleFurniture(new Point(num19, num20), new Point(240, 88)))
                    {
                        num18--;
                    }
                }
                if (num2 > 10000)
                {
                    break;
                }
            }
            _caveWoodSolid = true;
        }

        private bool PlaceTempleFurniture(Point at, Point item)
        {
            int x = at.X, y = at.Y;
            ushort type = (ushort)item.X;
            int style = item.Y;
           
            {
                ref TileSnapshot anchor = ref Cell(x, y, true);
                anchor.HalfBlock = false;
                anchor.FrameX = anchor.FrameY = 0;
                int width = type == 15 ? 1 : type == 18 ? 2 : 3, height = type == 18 ? 1 : type == 240 ? 3 : 2;
                int left = type is 15 or 18 ? x : x - 1, top = type == 18 ? y : y - 1;
                bool valid = true;
                for (int col = left; col < left + width; col++)
                {
                    if (type != 240 && (!StructureSupport(col, y + 1) || Cell(col, y + 1).TileType == 232)) valid = false;
                    for (int row = top; row < top + height; row++) valid &= !Cell(col, row).HasTile && (type != 240 || Cell(col, row).WallType != 0);
                }
                if (valid)
                    for (int col = 0; col < width; col++)
                        for (int row = 0; row < height; row++)
                        {
                            ref TileSnapshot tile = ref Cell(left + col, top + row, true);
                            tile.HasTile = true;
                            tile.TileType = type;
                            tile.FrameX = type == 15 ? (short)0 : (short)((type == 240 ? style % 36 : style) * width * 18 + col * 18);
                            tile.FrameY = (short)((type == 240 ? style / 36 * 54 : type == 15 ? style * 40 : 0) + row * 18);
                        }
                if (type != 240) FrameStructureNeighbors(x, y);
                if (anchor.HasTile) FrameStructureNeighbors(x, y);
            }
            return Cell(x, y).HasTile;
        }

        private bool PlaceTempleTrap(int x, int y)
        {
            bool ceiling = _random.Next(3) != 0;
            while (!TempleBlock(x, y)) { y++; if (y >= _settings.Height - 300) return false; }
            if (Cell(x, y).TileType is 10 or 48 or 232) return false;
            y--;
            if (Cell(x, y).LiquidAmount > 0 && Cell(x, y).LiquidKind == LiquidKind.Lava) return false;
            for (int col = x - 1; col <= x + 1; col++)
                for (int row = y - 2; row <= y; row++)
                    if (Cell(col, row).HasTile && !Cell(col, row).Inactive) return false;
            int trapX = x, trapY = y, facing = 0, style, wire;
            if (ceiling)
            {
                while (!TempleBlock(x, trapY)) { trapY--; if (trapY < _region._worldSurface) return false; }
                int gap = y - trapY;
                if (gap < 3) return false;
                wire = WireColor();
                style = gap < 16 && _random.Next(3) != 0 ? 4 : 3;
                if (Cell(x, trapY).TileType is 135 or 137 or 232 or 237 or 10 || Cell(x, trapY).WallType != 87) return false;
                PlacePart(x, y, 135, 6);
                PlacePart(x, trapY, 137, style);
                for (int side = -1; side <= 1; side += 2)
                {
                    int length = _random.Next(1, 5);
                    for (int i = 1; i <= length; i++)
                    {
                        int col = x + side * i;
                        if (!CaveSolid(col, trapY - 1) || TempleBlock(col, trapY + 1)) break;
                        PlacePart(col, trapY, 137, style);
                        Wire(col, trapY);
                    }
                }
            }
            else
            {
                trapY -= _random.Next(3);
                int left = x, right = x;
                while (left >= 5 && !TempleBlock(left, trapY)) left--;
                while (right < _settings.Width - 5 && !TempleBlock(right, trapY)) right++;
                bool leftOk = x - left is > 5 and < 50 && TempleBlock(left, trapY + 1) && Cell(left, trapY).TileType is not (10 or 48) && Cell(left, trapY + 1).TileType is not (10 or 48);
                bool rightOk = right - x is > 5 and < 50 && TempleBlock(right, trapY + 1) && Cell(right, trapY).TileType is not (10 or 48) && Cell(right, trapY + 1).TileType is not (10 or 48);
                if (!leftOk && !rightOk) return false;
                facing = leftOk && (!rightOk || _random.Next(2) != 0) ? 1 : -1;
                trapX = facing == 1 ? left : right;
                if (Cell(trapX, trapY).WallType != 87 || Cell(trapX, trapY).TileType is 190 or 135 or 137 or 232 or 237 or 10) return false;
                PlacePart(x, y, 135, 6);
                ClearChestTile(trapX, trapY);
                wire = WireColor();
                style = Math.Abs(trapX - x) < 10 && _random.Next(3) != 0 ? 2 : 1;
                PlacePart(trapX, trapY, 137, style);
                if (facing == 1) Cell(trapX, trapY, true).FrameX += 18;
                int length = _random.Next(5);
                for (int i = 1; i <= length; i++)
                {
                    int row = trapY - i;
                    if (!CaveSolid(trapX, row) || !CaveSolid(trapX - facing, row) || TempleBlock(trapX + facing, row)) break;
                    PlacePart(trapX, row, 137, style);
                    if (facing == 1) Cell(trapX, row, true).FrameX += 18;
                    Wire(trapX, row);
                }
            }
            while (x != trapX || y != trapY)
            {
                Wire(x, y);
                x += Math.Sign(trapX - x);
                Wire(x, y);
                y += Math.Sign(trapY - y);
                Wire(x, y);
            }
            return true;

            bool TempleBlock(int col, int row) => Cell(col, row).HasTile && !Cell(col, row).Inactive && (SolidGenerationMaterial(Cell(col, row).TileType) && Cell(col, row).TileType is not (162 or 190 or 192 or 225));
            int WireColor()
            {
                int color = _random.Next(3);
                TileSnapshot tile = Cell(x, y);
                return tile.WireGreen ? 2 : tile.WireBlue ? 1 : tile.WireRed ? 0 : color;
            }
            void Wire(int col, int row)
            {
                ref TileSnapshot tile = ref Cell(col, row, true);
                if (wire == 0) tile.WireRed = true;
                else if (wire == 1) tile.WireBlue = true;
                else tile.WireGreen = true;
            }
            void PlacePart(int col, int row, ushort type, int frame)
            {
                ref TileSnapshot tile = ref Cell(col, row, true);
                if (!tile.HasTile || !_settings.StructureRules.IsFrameImportant(tile.TileType)) { tile.HalfBlock = false; tile.FrameX = tile.FrameY = 0; }
                if (type == 137 || !tile.HasTile && StructureSupport(col, row + 1))
                {
                    tile.HasTile = true;
                    tile.TileType = type;
                    tile.FrameY = (short)(18 * frame);
                }
                if (type == 135) FrameStructureNeighbors(col, row);
                if (tile.HasTile) FrameStructureNeighbors(col, row);
            }
        }
    }
}
