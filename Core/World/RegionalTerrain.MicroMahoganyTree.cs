using System;
using System.Collections.Generic;
using System.Drawing;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private bool PlaceMicroMahoganyTree(Point origin)
        {
            if (!FindMicro(new Point(origin.X - 3, origin.Y), 0, 1, 200, MicroSearch.SolidFloor, out Point result))
            {
                return false;
            }
            if (!FindMicro(new Point(result.X, result.Y - 5), 0, -1, 120, MicroSearch.Ceiling, out Point result2) || result.Y - 5 - result2.Y > 60)
            {
                return false;
            }
            if (result.Y - result2.Y < 30)
            {
                return false;
            }
            if (!CanPlaceMicro(new Rectangle(result.X - 30, result.Y - 60, 60, 90)))
            {
                return false;
            }
            if (!_settings.Drunk || _random.Next(50) > 0)
            {
                Dictionary<ushort, int> dictionary = new();
                ScanMicroMaterials(new Point(result.X - 25, result.Y - 25), dictionary, [0, 59, 60, 147, 1]);
                int num = dictionary[0] + dictionary[1];
                int num2 = dictionary[59] + dictionary[60];
                if (dictionary[147] > num2 || num > num2 || num2 < 50)
                {
                    return false;
                }
            }
            _structureBounds = new Rectangle(origin.X, origin.Y, 1, 1);
            int num3 = (result.Y - result2.Y - 9) / 5;
            int num4 = num3 * 5;
            int num5 = 0;
            double num6 = _random.NextDouble() + 1.0;
            double num7 = _random.NextDouble() + 2.0;
            if (_random.Next(2) == 0)
            {
                num7 = 0.0 - num7;
            }
            for (int i = 0; i < num3; i++)
            {
                int num8 = (int)(Math.Sin((double)(i + 1) / 12.0 * num6 * 3.1415927410125732) * num7);
                int num9 = ((num8 < num5) ? (num8 - num5) : 0);
                MicroRectangle(new Point(result.X + num5 + num9, result.Y - (i + 1) * 5), 6 + Math.Abs(num8 - num5), 7, (x, y) =>
                {
                    if (Cell(x, y).HasTile && Cell(x, y).TileType is (21 or 467 or 226 or 237)) return;
                    if (Cell(x, y).WallType is 87) return;
                    Cell(x, y, true).WallType = 0;
                    MicroSetTile(x, y, 383, false);
                    MicroFrames(x, y, false);
                });
                MicroRectangle(new Point(result.X + num5 + num9 + 2, result.Y - (i + 1) * 5), 2 + Math.Abs(num8 - num5), 5, (x, y) =>
                {
                    if (Cell(x, y).HasTile && Cell(x, y).TileType is (21 or 467 or 226 or 237)) return;
                    if (Cell(x, y).WallType is 87) return;
                    MicroClearTile(x, y, true);
                    MicroWall(x, y, 78);
                });
                MicroRectangle(new Point(result.X + num5 + 2, result.Y - i * 5), 2, 2, (x, y) =>
                {
                    if (Cell(x, y).HasTile && Cell(x, y).TileType is (21 or 467 or 226 or 237)) return;
                    if (Cell(x, y).WallType is 87) return;
                    MicroClearTile(x, y, true);
                    MicroWall(x, y, 78);
                });
                num5 = num8;
            }
            int num10 = 6;
            if (num7 < 0.0)
            {
                num10 = 0;
            }
            List<Point> list = new List<Point>();
            for (int j = 0; j < 2; j++)
            {
                double num11 = ((double)j + 1.0) / 3.0;
                int num12 = num10 + (int)(Math.Sin((double)num3 * num11 / 12.0 * num6 * 3.1415927410125732) * num7);
                double num13 = _random.NextDouble() * 0.7853981852531433 - 0.7853981852531433 - 0.2;
                if (num10 == 0)
                {
                    num13 -= 1.5707963705062866;
                }
                MicroBranch(new Point(result.X + num12, result.Y - (int)((double)(num3 * 5) * num11)), num13, _random.Next(12, 16), list, (x, y) =>
                {
                    if (Cell(x, y).HasTile && Cell(x, y).TileType is (21 or 467 or 226 or 237)) return;
                    if (Cell(x, y).WallType is 87) return;
                    MicroSetTile(x, y, 383, false);
                    MicroFrames(x, y, true);
                });
                num10 = 6 - num10;
            }
            int num14 = (int)(Math.Sin((double)num3 / 12.0 * num6 * 3.1415927410125732) * num7);
            MicroBranch(new Point(result.X + 6 + num14, result.Y - num4), -0.6853981852531433, _random.Next(16, 22), list, (x, y) =>
            {
                if (Cell(x, y).HasTile && Cell(x, y).TileType is (21 or 467 or 226 or 237)) return;
                if (Cell(x, y).WallType is 87) return;
                MicroSetTile(x, y, 383, false);
                MicroFrames(x, y, true);
            });
            MicroBranch(new Point(result.X + num14, result.Y - num4), -2.45619455575943, _random.Next(16, 22), list, (x, y) =>
            {
                if (Cell(x, y).HasTile && Cell(x, y).TileType is (21 or 467 or 226 or 237)) return;
                if (Cell(x, y).WallType is 87) return;
                MicroSetTile(x, y, 383, false);
                MicroFrames(x, y, true);
            });
            foreach (Point item in list)
            {
                MicroDisk(item, 4, (x, y) =>
                {
                    MicroBlotches(x, y, 4, 2, 4, 2, 0.3, (col, row) =>
                    {
                        if (Cell(col, row).HasTile && Cell(col, row).TileType is (383 or 21 or 467 or 226 or 237)) return;
                        if (Cell(col, row).WallType is 78 or 87) return;
                        MicroSetTile(col, row, 384, false);
                        MicroFrames(col, row, true);
                    });
                });
            }
            for (int k = 0; k < 4; k++)
            {
                double angle = (double)k / 3.0 * 2.0 + 0.57075;
                MicroRoot(result, angle, _random.Next(40, 60), (x, y) =>
                {
                    if (Cell(x, y).HasTile && Cell(x, y).TileType is (21 or 467 or 226 or 237)) return;
                    if (Cell(x, y).WallType is 87) return;
                    MicroSetTile(x, y, 383, true);
                });
            }
            PlaceStructureChest(result.X + 3, result.Y - 1, _random.Next(4) != 0 ? MicroJungleItem() : 0, 10);
            RegisterMicroArea(origin, new Rectangle(result.X - 30, result.Y - 30, 60, 60), 0, true);
            return true;
        }
    }
}
