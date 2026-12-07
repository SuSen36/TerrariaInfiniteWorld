using System;
using System.Collections.Generic;
using System.Drawing;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private bool PlaceMicroThinIce(Point origin)
        {
            Dictionary<ushort, int> dictionary = new();
            ScanMicroMaterials(new Point(origin.X - 25, origin.Y - 25), dictionary, [0, 59, 147, 1, 225]);
            int num = dictionary[0] + dictionary[1];
            int num2 = dictionary[59];
            int num3 = dictionary[147];
            if (dictionary[225] > 0)
            {
                return false;
            }
            if (num3 <= num2 || num3 <= num)
            {
                return false;
            }
            _structureBounds = new Rectangle(origin.X, origin.Y, 1, 1);
            int num4 = 0;
            for (int num5 = _random.Next(10, 15); num5 > 5; num5--)
            {
                int num6 = _random.Next(-5, 5);
                MicroDisk(new Point(origin.X + num6, origin.Y + num4), num5, (x, y) =>
                {
                    MicroBlotches(x, y, 4, 4, 4, 4, 0.3, (col, row) =>
                    {
                        if (!Cell(col, row).HasTile || Cell(col, row).TileType is not (147 or 161 or 224 or 0 or 1)) return;
                        MicroSetTile(col, row, 162, true);
                    });
                });
                MicroDisk(new Point(origin.X + num6, origin.Y + num4), num5, (x, y) =>
                {
                    MicroBlotches(x, y, 4, 4, 4, 4, 0.3, (col, row) =>
                    {
                        if (Cell(col, row).LiquidAmount == 0) return;
                        if (Cell(col, row).HasTile && Cell(col, row).TileType is (21 or 467 or 226 or 237)) return;
                        MicroSetTile(col, row, 162, true);
                        Cell(col, row, true).LiquidKind = LiquidKind.Water;
                        Cell(col, row, true).LiquidAmount = 0;
                    });
                });
                num4 += num5 - 2;
            }
            RegisterMicroArea(origin, new Rectangle(origin.X - 25, origin.Y - 25, 50, 50), 8, false);
            return true;
        }
    }
}
