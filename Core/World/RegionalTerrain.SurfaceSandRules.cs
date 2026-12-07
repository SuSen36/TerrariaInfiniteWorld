using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        // 调用方在本列最后一个可能改变表层或积液的生成源完成后调用，每个候选列只处理一次。
        private void DrainSurfaceSandColumn(int x)
        {
            const int edge = 400;
            const int top = 100;
            if (x >= edge && x < _settings.Width - edge)
            {
                int floor = top;
                while (floor < _region._worldSurface - 1 && !Cell(x, floor).HasTile) floor++;
                if (floor < _region._worldSurface - 1 && Cell(x, floor).TileType is 53 or 396 or 397 or 404 or 407 or 151)
                {
                    for (int y = floor - 1; y >= top; y--)
                    {
                        TileSnapshot tile = Cell(x, y);
                        if (tile.LiquidAmount == 0) continue;
                        tile.LiquidAmount = 0;
                        if (tile.LiquidKind == LiquidKind.Water) tile.LiquidKind = LiquidKind.None;
                        Cell(x, y, true) = tile;
                    }
                }
            }
        }

        // 生成源传入 CanPoundTile 的结果，在最终邻格已知时只处理变化轮廓及其一格边界。
        private void SmoothSurfaceSand((int X, int Y) at, bool canPound)
        {
            (int x, int y) = at;
            if (canPound && x >= 20 && x < _settings.Width - 20 && y >= 20 && y < _settings.Height - 20)
            {
                TileSnapshot tile = Cell(x, y);
                if (tile.HasTile && !tile.Inactive && tile.TileType is 53 or 112 or 116 or 234)
                {
                    TileSnapshot above = Cell(x, y - 1), below = Cell(x, y + 1);
                    TileSnapshot left = Cell(x - 1, y), right = Cell(x + 1, y);
                    int mask = (above.HasTile && !above.Inactive ? 8 : 0) |
                        (below.HasTile && !below.Inactive && (below.TileType != 137 && SolidGenerationMaterial(below.TileType)) ? 4 : 0) |
                        (left.HasTile && !left.Inactive && (left.TileType != 137 && SolidGenerationMaterial(left.TileType)) ? 2 : 0) |
                        (right.HasTile && !right.Inactive && (right.TileType != 137 && SolidGenerationMaterial(right.TileType)) ? 1 : 0);
                    bool unchanged = mask is 9 or 10 && !(above.TileType != 137 && SolidGenerationMaterial(above.TileType));
                    byte slope = mask switch { 10 => 3, 9 => 4, 6 => 1, 5 => 2, _ => 0 };
                    if (!unchanged && (tile.Slope != slope || tile.HalfBlock != (mask == 4)))
                    {
                        tile.Slope = slope;
                        tile.HalfBlock = mask == 4;
                        Cell(x, y, true) = tile;
                    }
                }
            }
        }
    }
}
