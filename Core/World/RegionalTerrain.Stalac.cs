using System;
using System.Collections.Generic;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private bool StalacHas(FinalMask mask, int x, int y)
        {
            (int colSlot, int colCell) = _columnIndex[x];
            (int rowSlot, int rowCell) = _rowIndex[y];
            JungleBlock? block = _blocks[colSlot + rowSlot];
            if (block != null && block.Dirty[colCell + rowCell])
            {
                TileSnapshot tile = block.Tiles[colCell + rowCell];
                return mask switch
                {
                    FinalMask.GemGround => tile.HasTile && _settings.StructureRules.IsGemTreeGround(tile.TileType),
                    FinalMask.Active => tile.HasTile,
                    FinalMask.Water => tile.LiquidAmount != 0,
                    FinalMask.Typed => tile.TileType != 0,
                    FinalMask.Shimmer => tile.LiquidType == LiquidID.Shimmer,
                    FinalMask.Sapling => tile.TileType == 590,
                    _ => throw new ArgumentOutOfRangeException(nameof(mask))
                };
            }
            return _region._finalPassIndex!.Has(mask, x, y);
        }

        private void GenerateStalac()
        {
            PrepareCoastalFraming();
            FramingStructureObjects = true;
            FinalPassIndex index = _region._finalPassIndex!;
            int surface = _region._worldSurface;
            for (int x = 20; x < _settings.Width - 20; x++)
            {
                // 母本对空格也抽取尝试数。空段只推进随机流，实际读取限于支撑、树和局部编辑。
                for (int y = surface; y < _settings.Height - 20; y++)
                {
                    if ((_settings.Anniversary || _settings.Drunk || _random.Next(5) == 0) && !StalacHas(FinalMask.Water, x, y - 1))
                    {
                        ushort tree = (ushort)(583 + _random.Next(7));
                        if (StalacHas(FinalMask.Sapling, x, y) || StalacHas(FinalMask.GemGround, x, y))
                            GrowShimmerTree(tree, x, y);
                    }
                    if (OceanDepths(x, y) || StalacHas(FinalMask.Active, x, y) || _random.Next(5) != 0) continue;
                    if (StalacHas(FinalMask.Typed, x, y - 1) || StalacHas(FinalMask.Typed, x, y + 1) || StalacHas(FinalMask.Typed, x, y))
                    {
                        TileSnapshot above = Cell(x, y - 1), below = Cell(x, y + 1);
                        if (CanLevel(above.TileType) && !below.HasTile) Cell(x, y - 1, true).Slope = 0;
                        if (CanLevel(below.TileType) && !above.HasTile) Cell(x, y + 1, true).Slope = 0;
                        PlaceTight(x, y);
                    }
                    else if (!StalacHas(FinalMask.Shimmer, x, y))
                    {
                        _random.Next(2);
                        _random.Next(3);
                    }
                }
                SortedSet<int> surfaceRows = new();
                foreach (int y in index.Rows(FinalMask.Ice, x, 4, surface - 1)) surfaceRows.Add(y + 1);
                foreach (int y in index.Rows(FinalMask.Evil, x, 4, surface + 1))
                {
                    if (y + 1 < surface) surfaceRows.Add(y + 1);
                    if (y - 1 >= 5) surfaceRows.Add(y - 1);
                }
                foreach (int y in surfaceRows)
                {
                    if (Cell(x, y - 1).TileType is 147 or 161 && _random.Next(5) == 0)
                    {
                        if (!Cell(x, y).HasTile && !Cell(x, y + 1).HasTile) Cell(x, y - 1, true).Slope = 0;
                        PlaceTight(x, y);
                    }
                    if (Cell(x, y - 1).TileType is 25 or 203 && _random.Next(5) == 0)
                    {
                        if (!Cell(x, y).HasTile && !Cell(x, y + 1).HasTile) Cell(x, y - 1, true).Slope = 0;
                        PlaceTight(x, y);
                    }
                    if (Cell(x, y + 1).TileType is 25 or 203 && _random.Next(5) == 0)
                    {
                        if (!Cell(x, y).HasTile && !Cell(x, y - 1).HasTile) Cell(x, y + 1, true).Slope = 0;
                        PlaceTight(x, y);
                    }
                }
            }

            bool CanLevel(ushort type) => type is 1 or 147 or 161 or 25 or 203 or 130 or 131 or >= 63 and <= 68 or 566 || _settings.DecorationRules.Moss[type];
        }
    }
}
