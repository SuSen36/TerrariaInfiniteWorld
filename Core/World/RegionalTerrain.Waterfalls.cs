using System;
using System.Collections.Generic;
using System.Numerics;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private ulong[][]? _settledWetColumns;

    private sealed partial class BatchField
    {
        private IEnumerable<(int X, int Y)> CurrentWetCells()
        {
            // 第51项已枚举全部湿格。之后只按已发布的改动更新液量，保留母本列、行升序。
            ulong[][] columns = _region._settledWetColumns ?? throw new InvalidOperationException("Missing settled liquid columns.");
            for (int version = ChunkGenerator.RegionalRemoveWaterFromSandVersion; version < _version; version++)
            {
                BatchField previous = _region._batch[version - ChunkGenerator.RegionalMarbleVersion]!;
                foreach ((ChunkCoord owner, (int Index, TileSnapshot Tile)[] changes) in previous.OrderedChanges)
                {
                    int left = checked((int)_geometry.GetChunkStartX(owner)), top = _geometry.GetChunkStartY(owner);
                    foreach ((int index, TileSnapshot tile) in changes)
                    {
                        int x = left + index / _geometry.Height, y = top + index % _geometry.Height;
                        ulong mask = 1UL << (y & 63);
                        if (tile.LiquidAmount != 0)
                        {
                            ulong[] words = columns[x] ??= new ulong[(_settings.Height + 63) / 64];
                            words[y / 64] |= mask;
                        }
                        else if (columns[x] is ulong[] dry) dry[y / 64] &= ~mask;
                    }
                }
            }
            for (int x = 0; x < columns.Length; x++)
            {
                if (columns[x] is not ulong[] words) continue;
                for (int word = 0; word < words.Length; word++)
                    for (ulong bits = words[word]; bits != 0; bits &= bits - 1)
                        yield return (x, word * 64 + BitOperations.TrailingZeroCount(bits));
            }
            if (_version == ChunkGenerator.RegionalIceVersion) _region._settledWetColumns = null;
        }

        private void GenerateWaterfalls(IEnumerable<(int X, int Y)> wetCells, ushort crackedType)
        {
            const int margin = 20;
            SortedSet<(int X, int Y)> ledges = new(), lips = new();
            foreach ((int x, int y) in wetCells)
            {
                if (y < margin || y >= _settings.Height - margin) continue;
                for (int offset = -2; offset <= 2; offset++)
                {
                    int col = x + offset;
                    if (offset == 0 || col < margin || col >= _settings.Width - margin || !SolidCell(col, y)) continue;
                    if (offset is -1 or 1) ledges.Add((col, y));
                    else lips.Add((col, y));
                }
            }
            foreach ((int x, int y) in ledges)
            {
                if (!WaterfallSolid(x, y) || Cell(x - 1, y).HasTile || !WaterfallSolid(x, y + 1) || Cell(x + 1, y).HasTile) continue;
                int top = y - _random.Next(8, 20), bottom = y + _random.Next(8, 20);
                bool clear = true;
                for (int row = top; row <= bottom; row++) clear &= !Cell(x, row).HalfBlock;
                if (Cell(x, y).TileType is 75 or 76 && _random.Next(10) != 0) clear = false;
                if (clear) PoundWaterfall(x, y);
            }
            foreach ((int x, int y) in lips)
            {
                if (Cell(x, y).TileType is 48 or 232 || !WaterfallSolid(x, y) || !WaterfallSolid(x, y + 1)) continue;
                if (!WaterfallSolid(x + 1, y) && Cell(x - 1, y).HalfBlock && Cell(x - 2, y).LiquidAmount > 0) PoundWaterfall(x, y);
                if (!WaterfallSolid(x - 1, y) && Cell(x + 1, y).HalfBlock && Cell(x + 2, y).LiquidAmount > 0) PoundWaterfall(x, y);
            }

            bool WaterfallSolid(int x, int y) => SolidCell(x, y) && Cell(x, y).TileType is not (190 or 191 or 192) && Cell(x, y).TileType != crackedType;
        }

        private void PoundWaterfall(int x, int y)
        {
            TileSnapshot tile = Cell(x, y), above = Cell(x, y - 1);
            bool allowed = tile.TileType is not (10 or 30 or 48 or 137 or 138 or 190 or 232 or 380 or 387 or 388 or 476 or 484 or 664 or 665);
            if (above.HasTile)
            {
                ushort type = above.TileType;
                if (type is 21 or 26 or 77 or 88 or 235 or 237 or 441 or 467 or 468 or 470 or 475 or 488 or 597) allowed = false;
                else if (tile.TileType != type && type is 5 or 72 or 583 or 584 or 585 or 586 or 587 or 588 or 589 or 596 or 616 or 634)
                    allowed &= type != 72 && (above.FrameY >= 198 || above.FrameX == 66 && above.FrameY is >= 0 and <= 44 || above.FrameX == 88 && above.FrameY is >= 66 and <= 110);
                else if (type == 323 && tile.TileType != type && above.FrameX is 66 or 220) allowed = false;
                else if (type == 80 && tile.TileType != type && above.FrameX / 18 is 0 or 1 or 4 or 5) allowed = false;
            }
            if (allowed && tile.TileType == 235)
            {
                int left = x - tile.FrameX % 54 / 18;
                for (int col = left; col < left + 3; col++)
                    if (Cell(col, y - 1).HasTile && Cell(col, y - 1).TileType is 21 or 88 or 441 or 467 or 468 or 470 or 475) allowed = false;
            }
            if (allowed) Cell(x, y, true).HalfBlock = !tile.HalfBlock;
        }
    }
}
