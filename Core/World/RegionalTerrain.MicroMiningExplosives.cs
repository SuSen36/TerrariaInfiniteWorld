using System;
using System.Collections.Generic;
using System.Drawing;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private bool PlaceMicroMiningExplosives(Point origin)
        {
            Point candidate = origin;
            if (MicroSolidTile(origin.X, origin.Y))
            {
                return false;
            }
            if (Cell(origin.X, origin.Y).WallType == 216 || Cell(origin.X, origin.Y).WallType == 187)
            {
                return false;
            }
            ushort type = (ushort)(_random.Next(4) switch { 0 => _settings.Gold, 1 => _settings.Silver, 2 => _settings.Iron, _ => _settings.Copper });
            double num = _random.NextDouble() * 2.0 - 1.0;
            if (!FindMicro(origin, num > 0.0 ? 1 : -1, 0, 40, MicroSearch.Solid, out origin))
            {
                return false;
            }
            if (!FindMicro(origin, 0, 1, 80, MicroSearch.Solid, out origin))
            {
                return false;
            }
            HashSet<Point> shapeData = new();
            int obj = 0;
            int obj2 = 0;
            MicroOreRunner(origin, num, shapeData, (x, y) =>
            {
                MicroBlotches(x, y, 2, 2, 2, 2, 0.3, (col, row) =>
                {
                    obj++;
                    if (!MicroSolidOrSloped(col, row)) return;
                    obj2++;
                });
            });
            if (obj2 < obj / 2)
            {
                return false;
            }
            Rectangle area = default;
            area = new Rectangle(origin.X - 15, origin.Y - 10, 30, 20);
            if (!CanPlaceMicro(area))
            {
                return false;
            }
            _structureBounds = new Rectangle(candidate.X, candidate.Y, 1, 1);
            VisitMicroCells(shapeData, (x, y) =>
            {
                MicroSetTile(x, y, type, true);
            });
            MicroDisk(new Point(origin.X - (int)(num * -5.0), origin.Y - 5), 5, (x, y) =>
            {
                MicroBlotches(x, y, 2, 2, 2, 2, 0.3, (col, row) =>
                {
                    MicroClearTile(col, row, true);
                });
            });
            Point result;
            int num2 = 1 & (FindMicro(new Point(origin.X - ((num > 0.0) ? 3 : (-3)), origin.Y - 3), 0, 1, 10, MicroSearch.Solid, out result) ? 1 : 0);
            int num3 = ((_random.Next(4) == 0) ? 3 : 7);
            if (((uint)num2 & (FindMicro(new Point(origin.X - ((num > 0.0) ? (-num3) : num3), origin.Y - 3), 0, 1, 10, MicroSearch.Solid, out Point result2) ? 1u : 0u)) == 0)
            {
                return false;
            }
            result.Y--;
            result2.Y--;
            ref TileSnapshot tile = ref Cell(result.X, result.Y + 1, true);
            tile.Slope = 0;
            tile.HalfBlock = false;
            for (int i = -1; i <= 1; i++)
            {
                MicroClearTile(result2.X + i, result2.Y);
                ref TileSnapshot tile2 = ref Cell(result2.X + i, result2.Y + 1, true);
                if (!MicroSolidOrSloped(result2.X + i, result2.Y + 1))
                {
                    tile2 = new TileSnapshot { HasTile = true, TileType = 1, WallType = tile2.WallType };
                }
                tile2.Slope = 0;
                tile2.HalfBlock = false;
                MicroFrames(result2.X + i, result2.Y + 1, true);
            }
            PlaceMicroObject(result.X, result.Y, 141);
            PlaceMicroObject(result2.X, result2.Y, 411);
            for (int x = Math.Min(result.X, result2.X); x <= Math.Max(result.X, result2.X); x++) Cell(x, result.Y, true).WireRed = true;
            for (int y = Math.Min(result.Y, result2.Y); y <= Math.Max(result.Y, result2.Y); y++) Cell(result2.X, y, true).WireRed = true;
            RegisterMicroArea(candidate, area, 5, true);
            return true;
        }
    }
}
