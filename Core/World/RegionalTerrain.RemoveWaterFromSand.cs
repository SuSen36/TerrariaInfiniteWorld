using System;
using System.Collections.Generic;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        // null 表示上游尚未交接；空集合表示已覆盖全部湿格来源且没有候选。
        private SortedSet<int>? _sandDrainColumns;

        // 第51项可分批交接区域内的潜在湿格，包括重复、已干和已被覆盖的格。
        // 范围须覆盖继承的积液和新落点。仅提交液量本轮发生变化的格会漏掉静水。
        private void CaptureSandDrainCandidates(IEnumerable<(int X, int Y)> wetCells)
        {
            const int edge = 400;
            const int firstRow = 100;
            int lastFloorExclusive = _region._worldSurface - 1;
            SortedSet<int> columns = _sandDrainColumns ?? new SortedSet<int>();
            foreach ((int x, int y) in wetCells)
            {
                // 湿格下方至少还要有一行可以成为首个活动格。
                if (x >= edge && x < _settings.Width - edge && y >= firstRow && y + 1L < lastFloorExclusive)
                    columns.Add(x);
            }
            _sandDrainColumns = columns;
        }

        private void GenerateRemoveWaterFromSand()
        {
            if (_previous is not BatchField settled || settled._sandDrainColumns is null)
                throw new InvalidOperationException("Remove Water From Sand requires the preceding liquid stage's wet-cell candidates.");

            // Cell 从第51项已发布的图格取值；第52项的写入归本层 Changes。
            foreach (int x in settled._sandDrainColumns)
            {
                DrainSurfaceSandColumn(x);
            }
        }
    }
}
