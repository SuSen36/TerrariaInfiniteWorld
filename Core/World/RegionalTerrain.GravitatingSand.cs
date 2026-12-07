using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void GenerateGravitatingSand()
        {
            (int Top, int Bottom)[] rows = FindFallingRows(sandOnly: false);
            for (int x = 0; x < rows.Length; x++)
            {
                int bottom = Math.Min(rows[x].Bottom, _region._worldSurface - 1);
                int top = Math.Max(1, rows[x].Top);
                for (int y = bottom; y >= top; y--)
                {
                    TileSnapshot source = Cell(x, y);
                    if (!source.HasTile || source.Inactive || !TileID.Sets.Falling[source.TileType] || !SolidGenerationMaterial(source.TileType)) continue;
                    int support = y + 1;
                    while (support < _settings.Height)
                    {
                        TileSnapshot tile = Cell(x, support);
                        if (tile.HasTile && !tile.Inactive && SolidGenerationMaterial(tile.TileType)) break;
                        support++;
                    }
                    if (support == _settings.Height || support == y + 1) continue;
                    // ResetToType 包括源格，清空帧、墙帧、线、液体等元数据，只保留墙类型。
                    for (int row = y; row < support; row++)
                    {
                        ref TileSnapshot tile = ref Cell(x, row, true);
                        tile = new TileSnapshot { TileType = source.TileType, HasTile = true, WallType = tile.WallType };
                    }
                }
            }
        }
    }
}
