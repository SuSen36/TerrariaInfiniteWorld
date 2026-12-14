using System;
using System.Collections.Generic;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal const int SandDrainTop = 100;

    internal IReadOnlyCollection<int> SandDrainColumns => RequireBatch(ChunkGenerator.RegionalSettleLiquidsVersion).SandDrainColumns
        ?? throw new InvalidOperationException("Remove Water From Sand requires the preceding liquid stage's wet-cell candidates.");

    private sealed partial class BatchField
    {
        // null 表示上游尚未交接，空集合表示没有候选列。
        internal SortedSet<int>? SandDrainColumns { get; private set; }

        private void CaptureSandDrainCandidates(IEnumerable<(int X, int Y)> wetCells)
        {
            const int edge = 400;
            int lastFloorExclusive = _region._worldSurface - 1;
            SortedSet<int> columns = SandDrainColumns ?? new SortedSet<int>();
            foreach ((int x, int y) in wetCells)
            {
                // 湿格下方至少还要有一行可以成为首个活动格。
                if (x >= edge && x < _settings.Width - edge && y >= SandDrainTop && y + 1L < lastFloorExclusive)
                    columns.Add(x);
            }
            SandDrainColumns = columns;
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
