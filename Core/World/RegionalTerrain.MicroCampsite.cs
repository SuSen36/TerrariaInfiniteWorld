using System.Collections.Generic;
using System.Drawing;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private bool PlaceMicroCampsite(Point origin)
        {
            int obj = 0;
            int obj2 = 0;
            MicroDisk(origin, 10, (x, y) =>
            {
                obj2++;
                if (!MicroSolidOrSloped(x, y)) return;
                obj++;
            });
            if (obj < obj2 - 5)
            {
                return false;
            }
            int num = _random.Next(6, 10);
            int num2 = _random.Next(1, 5);
            if (!CanPlaceMicro(new Rectangle(origin.X - num, origin.Y - num, num * 2, num * 2)))
            {
                return false;
            }
            ushort type = (byte)(196 + _random.Next(4));
            TileSnapshot tile;
            for (int i = origin.X - num; i <= origin.X + num; i++)
            {
                for (int j = origin.Y - num; j <= origin.Y + num; j++)
                {
                    tile = Cell(i, j);
                    if (tile.HasTile)
                    {
                        tile = Cell(i, j);
                        int type2 = tile.TileType;
                        if (type2 == 53 || type2 == 396 || type2 == 397 || type2 == 404)
                        {
                            type = 171;
                        }
                        if (type2 == 161 || type2 == 147)
                        {
                            type = 40;
                        }
                        if (type2 == 60)
                        {
                            type = (byte)(204 + _random.Next(4));
                        }
                        if (type2 == 367)
                        {
                            type = 178;
                        }
                        if (type2 == 368)
                        {
                            type = 180;
                        }
                    }
                }
            }
            _structureBounds = new Rectangle(origin.X, origin.Y, 1, 1);
            HashSet<Point> data = new();
            MicroDisk(origin, num, (x, y) =>
            {
                MicroBlotches(x, y, num2, num2, num2, 1, 1.0, (col, row) =>
                {
                    data.Add(new Point(col, row));
                    row += -2;
                    if (!Cell(col, row).HasTile || Cell(col, row).TileType is not (53)) return;
                    MicroSetTile(col, row, 397, true);
                    if (Cell(col, row).WallType != 0) return;
                    MicroWall(col, row, type);
                });
            }, true, 1.0);
            VisitMicroCells(data, (x, y) =>
            {
                MicroClearTile(x, y, false);
                Cell(x, y, true).LiquidType = (ushort)LiquidID.Water;
                Cell(x, y, true).LiquidAmount = 0;
                MicroFrames(x, y, true);
                if (Cell(x, y).WallType != 0) return;
                MicroWall(x, y, type);
            });
            if (!FindMicro(origin, 0, 1, 10, MicroSearch.Solid, out Point result))
            {
                return false;
            }
            int num3 = result.Y - 1;
            bool flag = _random.Next() % 2 == 0;
            if (_random.Next() % 10 != 0)
            {
                int num4 = _random.Next(1, 4);
                int num5 = (flag ? 4 : (-(num >> 1)));
                for (int k = 0; k < num4; k++)
                {
                    int num6 = _random.Next(1, 3);
                    for (int l = 0; l < num6; l++)
                    {
                        PlaceMicroObject(origin.X + num5 - k, num3 - l, 332);
                    }
                }
            }
            int num7 = (num - 3) * ((!flag) ? 1 : (-1));
            if (_random.Next() % 10 != 0)
            {
                PlaceMicroObject(origin.X + num7, num3, 186);
            }
            if (_random.Next() % 10 != 0)
            {
                PlaceMicroObject(origin.X, num3, 215);
                tile = Cell(origin.X, num3);
                if (tile.HasTile)
                {
                    tile = Cell(origin.X, num3);
                    if (tile.TileType == 215)
                    {
                        Cell(origin.X, num3, true).FrameY += 36;
                        Cell(origin.X - 1, num3, true).FrameY += 36;
                        Cell(origin.X + 1, num3, true).FrameY += 36;
                        Cell(origin.X, num3 - 1, true).FrameY += 36;
                        Cell(origin.X - 1, num3 - 1, true).FrameY += 36;
                        Cell(origin.X + 1, num3 - 1, true).FrameY += 36;
                    }
                }
            }
            RegisterMicroArea(origin, new Rectangle(origin.X - num, origin.Y - num, num * 2, num * 2), 4, true);
            return true;
        }
    }
}
