using System;
using System.Collections.Generic;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal const int SandDrainTop = 100;

    internal IReadOnlyCollection<int> SandDrainColumns => RequireBatch(ChunkGenerator.RegionalSettleLiquidsVersion).SandDrainColumns
        ?? throw new InvalidOperationException("Remove Water From Sand requires the preceding liquid stage's wet-cell candidates.");

    internal sealed partial class BatchField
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
    }
}
