using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal abstract partial class RegionalTileField
    {
        protected internal static ulong FastSeed(ulong seed) => unchecked(seed * 25214903917UL + 11) & 0xffffffffffffUL;
        protected internal readonly RegionalTerrain _region;
        protected internal readonly TerrainRegionSettings _settings;
        protected internal readonly Random _random;
        protected internal readonly ChunkGeometry _geometry;
        protected internal readonly int _rows;
        protected readonly (int Slot,int Cell)[] _columnIndex, _rowIndex;
        protected internal JungleBlock?[] _blocks;
        protected internal readonly long _firstChunk;
        protected internal RegionalTileField? _previous;
        protected internal readonly int _fileSeed;
        internal readonly Dictionary<ChunkCoord, (int Index, TileSnapshot Tile)[]> Changes = new();

        protected RegionalTileField(RegionalTerrain region, ChunkGenContext ctx, RegionalTileField? batchInput = null, Random? preparedRandom = null)
        {
            _region = region;
            _settings = region.Settings;
            _random = preparedRandom ?? new Random(region._regionSeed);
            _fileSeed = ctx.Seed ^ _settings.Seed ^ region._regionSeed;
            _geometry = ctx.Geometry;
            _rows = (_settings.Height + _geometry.Height - 1) / _geometry.Height;
            if (batchInput != null && batchInput._geometry.Width == _geometry.Width && batchInput._geometry.Height == _geometry.Height)
            {
                _columnIndex = batchInput._columnIndex;
                _rowIndex = batchInput._rowIndex;
            }
            else
            {
                _columnIndex = new (int,int)[_settings.Width];
                _rowIndex = new (int,int)[_settings.Height];
                for (int x=0; x<_columnIndex.Length; x++)
                    _columnIndex[x] = ((int)_geometry.GetChunkCoord(x,0).X * _rows,_geometry.GetLocalX(x)*_geometry.Height);
                for (int y=0; y<_rowIndex.Length; y++)
                    _rowIndex[y] = (_geometry.GetChunkCoord(0,y).Y,_geometry.GetLocalY(y));
            }
            _blocks = new JungleBlock?[_settings.Width / _geometry.Width * _rows];
            _firstChunk = ctx.Coord.X - ChunkGeometry.FloorMod(ctx.ChunkStartX, _settings.Width) / _geometry.Width;
        }

        // 前三层与后续 Pass 共用同一份可写前态。发布的历史快照只保留本层写过的格子。
        protected void FinishEdits(int version = ChunkGenerator.RegionalMarbleVersion - 1)
        {
            for (int slot = 0; slot < _blocks.Length; slot++)
            {
                if (_blocks[slot] is not JungleBlock block) continue;
                ChunkCoord key = new(slot / _rows, slot % _rows);
                if (FinishOwnerEdits(key) is { } edits) Changes.Add(key, edits);
                _region._batchInputs[key] = (version, block);
            }
            _blocks = Array.Empty<JungleBlock?>();
        }

        protected (int Index, TileSnapshot Tile)[]? FinishOwnerEdits(ChunkCoord key)
        {
            long rawSlot = key.X * _rows + key.Y;
            if (rawSlot < 0 || rawSlot >= _blocks.Length)
                throw new ArgumentOutOfRangeException(nameof(key));
            int slot = (int)rawSlot;
            JungleBlock? block = _blocks[slot];
            _blocks[slot] = null;
            (int, TileSnapshot)[]? entries = null;
            if (block != null && block.Modified.Count != 0)
            {
                entries = new (int, TileSnapshot)[block.Modified.Count];
                for (int i = 0; i < entries.Length; i++)
                {
                    int index = block.Modified[i];
                    entries[i] = (index, block.Tiles[index]);
                }
            }
            return entries;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ref TileSnapshot Cell(int x, int y, bool write = false)
        {
            (int colSlot, int colCell) = _columnIndex[x];
            (int rowSlot, int rowCell) = _rowIndex[y];
            int slot = colSlot + rowSlot;
            JungleBlock block = _blocks[slot] ??= LoadInput(_geometry.GetChunkCoord(x,y));
            int index = colCell + rowCell;
            if (write) _cleanupTouched?.Add((x, y));
            if (write && !block.Dirty[index])
            {
                block.Dirty[index] = true;
                block.Modified.Add(index);
            }
            return ref block.Tiles[index];
        }

        protected virtual JungleBlock LoadInput(ChunkCoord key)
        {
            JungleBlock block;
            if (this is not PassLayer && _region._batchInputs.Remove(key, out (int Version, JungleBlock Block) cached))
            {
                block = cached.Block;
                if (block.Modified.Count > 0)
                {
                    block.Dirty.SetAll(false);
                    block.Modified.Clear();
                }
            }
            else
            {
                block = _region._jungle.Value.TakeDesertInput(key);
                MudCavesToGrassPass.Apply((_region, _geometry, key), (block.Tiles, _geometry.Height, 1));
                // 回读早期版本不能借用更晚的可写块。按发布顺序还原批次入口。
                if (this is PassLayer)
                {
                    ApplyChanges(_region._desert!);
                    ApplyChanges(_region._islands!);
                    ApplyChanges(_region._mushrooms!);
                }
            }
            return block;

            void ApplyChanges(RegionalTileField field)
            {
                if (field.Changes.TryGetValue(key, out (int Index, TileSnapshot Tile)[]? edits))
                    foreach ((int index, TileSnapshot tile) in edits) block.Tiles[index] = tile;
            }
        }

        protected internal void SquareWallFrame(int x, int y)
        {
            for (int col = x - 1; col <= x + 1; col++)
            {
                for (int row = y - 1; row <= y + 1; row++)
                {
                    ref TileSnapshot tile = ref Cell(col, row);
                    if (tile.WallType == 0) continue;
                    int mask = (Cell(col, row - 1).WallType != 0 ? 1 : 0) | (Cell(col - 1, row).WallType != 0 ? 2 : 0) |
                        (Cell(col + 1, row).WallType != 0 ? 4 : 0) | (Cell(col, row + 1).WallType != 0 ? 8 : 0);
                    int variant = col == x && row == y ? _random.Next(3) : tile.WallFrameBits & 3;
                    ushort frame = JungleField.DesertWallFrame(mask, col, row, variant);
                    if (tile.WallFrameBits != frame) Cell(col, row, true).WallFrameBits = frame;
                }
            }
        }
    }
}
