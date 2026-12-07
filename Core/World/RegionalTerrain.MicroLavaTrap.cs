using System;
using System.Collections.Generic;
using System.Drawing;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private bool PlaceMicroLavaTrap(int x, int y)
        {
            int num = 5;
            int num2 = 50;
            int num3 = 40;
            int num4 = 20;
            int num5 = 4;
            if (Cell(x, y).HasTile || Cell(x, y).LiquidAmount < byte.MaxValue || (Cell(x, y).LiquidKind != LiquidKind.Lava))
            {
                return false;
            }
            int num6 = 0;
            for (int i = x - num; i <= x + num; i++)
            {
                for (int j = y - num; j <= y + num; j++)
                {
                    if ((Cell(i, j).LiquidKind == LiquidKind.Lava) && !Cell(i, j).HasTile && Cell(i, j).LiquidAmount == byte.MaxValue)
                    {
                        num6++;
                    }
                }
            }
            if (num6 < num2)
            {
                return false;
            }
            int num7 = y;
            while (!Cell(x, num7).HasTile)
            {
                num7++;
                if (num7 > _settings.Height - 200)
                {
                    return false;
                }
            }
            if (!LateSolid(Cell(x, num7).TileType) || _settings.StructureRules.IsSolidTop(Cell(x, num7).TileType))
            {
                return false;
            }
            int num8 = num7;
            for (int k = x - num4; k <= x + num4; k++)
            {
                for (int l = num7 - num4; l <= num7 + num4; l++)
                {
                    if (Cell(k, l).WireRed)
                    {
                        return false;
                    }
                }
            }
            while (Cell(x, num7).HasTile && LateSolid(Cell(x, num7).TileType) && !_settings.StructureRules.IsSolidTop(Cell(x, num7).TileType))
            {
                num7++;
                if (num7 > _settings.Height - 200)
                {
                    return false;
                }
            }
            TileSnapshot tile = Cell(x, num7 - 1);
            if (_microTiles.DungeonTiles[tile.TileType] || tile.TileType == 225 || tile.TileType == 226)
            {
                return false;
            }
            int num9 = num7;
            while (!Cell(x, num7).HasTile)
            {
                num7++;
                if (num7 > _settings.Height - 200 || Cell(x, num7).LiquidAmount > 0)
                {
                    return false;
                }
            }
            if (!LateSolid(Cell(x, num7).TileType) || _settings.StructureRules.IsSolidTop(Cell(x, num7).TileType) || Cell(x, num7).TileType == 162)
            {
                return false;
            }
            int num10 = num7 - 1;
            if (num10 - num8 > num3)
            {
                return false;
            }
            if (num10 - num9 < num5)
            {
                return false;
            }
            Cell(x, num7, true).Slope = 0;
            Cell(x, num7, true).HalfBlock = false;
            PlaceMicroObject(x, num10, 135, 7);
            for (int m = num8; m <= num10; m++)
            {
                Cell(x, m, true).WireRed = true;
                if (m < num9)
                {
                    Cell(x, m, true).Slope = 0;
                    Cell(x, m, true).HalfBlock = false;
                    Cell(x, m, true).Actuator = true;
                }
            }
            return true;
        }
    }
}
