using System.Collections.Generic;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        // 输入按列、行升序。落冰后仍读取当前状态，同一水面可由更深或相邻列的入口触发。
        private void GenerateIce(IEnumerable<(int X, int Y)> wetCells)
        {
            foreach ((int x, int y) in wetCells)
            {
                if (x < 10 || x >= _settings.Width - 10 || y < _region._worldSurface || y >= _settings.Height - 100) continue;
                TileSnapshot start = Cell(x, y);
                if (start.HasTile || start.LiquidAmount == 0 || start.LiquidType == LiquidID.Lava && !_settings.Remix) continue;
                int floor = y;
                while (floor <= _settings.Height - 50 && !Cell(x, floor).HasTile && Cell(x, floor).LiquidAmount > 0) floor++;
                if (floor > _settings.Height - 50 || Cell(x, floor).TileType is not (147 or 161)) continue;
                int above = floor - 1;
                while (above >= 10 && Cell(x, above).LiquidAmount > 0) above--;
                if (above < 10 || Cell(x, above).HasTile || Cell(x, above + 1).HasTile) continue;
                for (int direction = -1; direction <= 1; direction += 2)
                {
                    int col = direction < 0 ? x : x + 1;
                    int row = above + 1;
                    while (col + direction >= 0 && col + direction < _settings.Width)
                    {
                        TileSnapshot wet = Cell(col, row), air = Cell(col, above);
                        if (wet.HasTile || wet.LiquidAmount == 0 || air.LiquidAmount > 0 || air.HasTile || Cell(col + direction, row).HalfBlock) break;
                        ref TileSnapshot ice = ref Cell(col, row, true);
                        ice.HalfBlock = false;
                        ice.FrameX = ice.FrameY = 0;
                        ice.HasTile = true;
                        ice.TileType = 162;
                        FrameJungleNeighbors(col, row);
                        col += direction;
                    }
                }
            }
        }
    }
}
