using System.Collections.Generic;
using System.Drawing;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private bool PlaceMicroEnchantedSword(Point origin)
        {
            Dictionary<ushort, int> dictionary = new();
            ScanMicroMaterials(new Point(origin.X - 25, origin.Y - 25), dictionary, [0, 1]);
            if (dictionary[0] + dictionary[1] < 1250)
            {
                return false;
            }
            Point result;
            bool flag = FindMicro(origin, 0, -1, 1000, MicroSearch.AirColumn, out result);
            if (FindMicro(origin, 0, -1, origin.Y - result.Y, MicroSearch.Sand, out _))
            {
                return false;
            }
            if (!flag)
            {
                return false;
            }
            result.Y += 50;
            HashSet<Point> shapeData = new();
            HashSet<Point> shapeData2 = new();
            Point val = default;
            val = new Point(origin.X, origin.Y + 20);
            Point val2 = default;
            val2 = new Point(origin.X, origin.Y + 30);
            double num = 0.8 + _random.NextDouble() * 0.5;
            if (!CanPlaceMicro(new Rectangle(val.X - (int)(20.0 * num), val.Y - 20, (int)(40.0 * num), 40), chestOverride: false))
            {
                return false;
            }
            if (!CanPlaceMicro(new Rectangle(origin.X, result.Y + 10, 1, origin.Y - result.Y - 9), 2, false))
            {
                return false;
            }
            _structureBounds = new Rectangle(origin.X, origin.Y, 1, 1);
            MicroDisk(val, 20, (x, y) =>
            {
                MicroBlotches(x, y, 2, 2, 2, 2, 0.4, (col, row) =>
                {
                    MicroClearTile(col, row, true);
                    shapeData.Add(new Point(col, row));
                });
            }, true, num);
            MicroMound(val2, 14, 14, (x, y) =>
            {
                MicroBlotches(x, y, 2, 1, 2, 1, 0.8, (col, row) =>
                {
                    MicroSetTile(col, row, 0, false);
                    MicroFrames(col, row, true);
                    shapeData2.Add(new Point(col, row));
                });
            });
            shapeData.ExceptWith(shapeData2);
            VisitMicroCells(shapeData, (x, y) =>
            {
                MicroSetTile(x, y, 2, false);
                MicroFrames(x, y, true);
            }, true);
            VisitMicroCells(shapeData, (x, y) =>
            {
                if (x < val.X - 40 || x > val.X + 40 || y < val.Y || y > val.Y + 40) return;
                if (Cell(x, y).HasTile) return;
                Cell(x, y, true).LiquidType = (ushort)LiquidID.Water;
                Cell(x, y, true).LiquidAmount = byte.MaxValue;
            });
            VisitMicroCells(shapeData, (x, y) =>
            {
                MicroWall(x, y, 68);
                if (!Cell(x, y).HasTile || Cell(x, y).TileType is not (2)) return;
                y += 1;
                int length = _random.Next(3, 6);
                for (int i = 0; i < length && !Cell(x, y + i).HasTile; i++)
                {
                    ref TileSnapshot vine = ref Cell(x, y + i, true);
                    vine.TileType = 382;
                    vine.HasTile = true;
                }
            });
            if (_random.NextDouble() <= _settings.MicroBiomes.ChanceOfEntrance || _settings.Anniversary)
            {
                HashSet<Point> data = new();
                MicroRectangle(new Point(origin.X, result.Y + 10), 1, origin.Y - result.Y - 9, (x, y) =>
                {
                    MicroBlotches(x, y, 2, 2, 2, 2, 0.2, (col, row) =>
                    {
                        if (Cell(col, row).HasTile && Cell(col, row).TileType is (191 or 192)) return;
                        MicroClearTile(col, row, false);
                        data.Add(new Point(col, row));
                        for (int dx = -1; dx <= 1; dx++)
                            for (int dy = -1; dy <= 1; dy++)
                                if (Cell(col + dx, row + dy).HasTile && Cell(col + dx, row + dy).TileType == 53)
                                {
                                    MicroSetTile(col + dx, row + dy, 397, false);
                                    data.Add(new Point(col + dx, row + dy));
                                }
                    });
                });
                VisitMicroCells(data, (x, y) =>
                {
                    MicroFrames(x, y, true);
                });
            }
            if (_random.NextDouble() <= _settings.MicroBiomes.ChanceOfRealSword)
            {
                PlaceMicroObject(val2.X, val2.Y - 15, 187, 17);
            }
            else
            {
                PlaceMicroObject(val2.X, val2.Y - 15, 186, 15);
            }
            VisitMicroCells(shapeData2, (x, y) =>
            {
                y += -1;
                if (!Cell(x, y).HasTile || Cell(x, y).TileType is not (2)) return;
                y += -1;
                if (!Cell(x, y).HasTile && !Cell(x, y - 1).HasTile)
                {
                    if (_random.Next(2) == 0) PlaceGroundPlant((x, y), 3);
                    else PlaceMicroObject(x, y, 73);
                }
            });
            RegisterMicroArea(origin, new Rectangle(val.X - (int)(20.0 * num), val.Y - 20, (int)(40.0 * num), 40), 10, true);
            return true;
        }
    }
}
