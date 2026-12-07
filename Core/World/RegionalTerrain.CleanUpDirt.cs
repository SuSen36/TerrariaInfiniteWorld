using System;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void GenerateCleanUpDirt()
        {
            int[] offsets = [-1, -2, -3, 1, 2, 3];
            for (int sweep = 0; sweep < 2; sweep++)
            {
                bool forward = sweep == 0;
                int start = forward ? 3 : _settings.Width - 5;
                int end = forward ? _settings.Width - 3 : 4;
                for (int x = start; x != end; x += forward ? 1 : -1)
                {
                    bool exposed = true;
                    for (int y = 0; y < _region._worldSurface; y++)
                    {
                        ref TileSnapshot center = ref Cell(x, y);
                        if (!exposed)
                        {
                            exposed = center.WallType == 0 && Cell(x, y + 1).WallType == 0 && Cell(x, y + 2).WallType == 0
                                && Cell(x, y + 3).WallType == 0 && Cell(x, y + 4).WallType == 0
                                && Cell(x - 1, y).WallType == 0 && Cell(x + 1, y).WallType == 0
                                && Cell(x - 2, y).WallType == 0 && Cell(x + 2, y).WallType == 0
                                && !center.HasTile && !Cell(x, y + 1).HasTile && !Cell(x, y + 2).HasTile && !Cell(x, y + 3).HasTile;
                            continue;
                        }
                        if (center.WallType is 2 or 40 or 64 || (forward && center.WallType == 86)) Cell(x, y, true).WallType = 0;
                        if (center.TileType == 53 || (forward && center.TileType is 112 or 234)) continue;
                        foreach (int offset in offsets)
                        {
                            if (Cell(x + offset, y).WallType is not (2 or 40)) continue;
                            if (Math.Abs(offset) == 1 || _random.Next(2) == 0) Cell(x + offset, y, true).WallType = 0;
                        }
                        exposed = !center.HasTile;
                    }
                }
            }
        }
    }
}
