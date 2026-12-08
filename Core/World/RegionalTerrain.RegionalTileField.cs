using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    // 完整前态按 owner 首次读取时压缩保存。后续阶段各自取得可写副本；_desertLock 串行化生成。
    private readonly Dictionary<(ChunkCoord Owner, bool BeeMudGrass), byte[]> _mudGrassInputs = new();

    private abstract partial class RegionalTileField
    {
        protected static ulong FastSeed(ulong seed) => unchecked(seed * 25214903917UL + 11) & 0xffffffffffffUL;
        protected readonly RegionalTerrain _region;
        protected readonly TerrainRegionSettings _settings;
        protected readonly Random _random;
        protected readonly ChunkGeometry _geometry;
        protected readonly int _rows;
        protected readonly (int Slot,int Cell)[] _columnIndex, _rowIndex;
        protected JungleBlock?[] _blocks;
        protected readonly long _firstChunk;
        protected RegionalTileField? _previous;
        private readonly RegionalTileField? _fullInput;
        private readonly bool _beeMudGrass;
        protected readonly int _fileSeed;
        internal Dictionary<ChunkCoord, JungleBlock> Edits { get; } = new();

        protected RegionalTileField(RegionalTerrain region, ChunkGenContext ctx, RegionalTileField? batchInput = null, Random? preparedRandom = null)
        {
            _region = region;
            _settings = region.Settings;
            _random = preparedRandom ?? new Random(region._regionSeed);
            _fileSeed = ctx.Seed ^ _settings.Seed ^ region._regionSeed;
            _geometry = ctx.Geometry;
            _rows = (_settings.Height + _geometry.Height - 1) / _geometry.Height;
            _fullInput = batchInput?._fullInput ?? batchInput;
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
            _beeMudGrass = _settings.NotTheBees && ctx.Chunk.GeneratorVersion >= ChunkGenerator.RegionalBeeMudGrassVersion;
            _firstChunk = ctx.Coord.X - ChunkGeometry.FloorMod(ctx.ChunkStartX, _settings.Width) / _geometry.Width;
        }

        protected void FinishEdits(Action<ChunkCoord, (int Index, TileSnapshot Tile)[]>? changes = null)
        {
            // 密集阶段的稀疏数组可能超过原图块大小，先释放所有只读块，再逐块打包。
            if (changes != null)
            {
                for (int slot = 0; slot < _blocks.Length; slot++)
                    if (_blocks[slot]?.Modified.Count == 0) _blocks[slot] = null;
            }
            for (int slot = 0; slot < _blocks.Length; slot++)
            {
                JungleBlock? block = _blocks[slot];
                _blocks[slot] = null;
                if (block == null || block.Modified.Count == 0) continue;
                ChunkCoord key = new(slot / _rows, slot % _rows);
                if (changes == null)
                {
                    Edits.Add(key, block);
                    continue;
                }
                (int, TileSnapshot)[] entries = new (int, TileSnapshot)[block.Modified.Count];
                for (int i = 0; i < entries.Length; i++)
                {
                    int index = block.Modified[i];
                    entries[i] = (index, block.Tiles[index]);
                }
                changes(key, entries);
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

        protected ref TileSnapshot Cell(int x, int y, bool write = false)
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
            // Batch 的稀疏改动由其 LoadInput 重放，完整块从批次入口的上一层查起。
            for (RegionalTileField? prior = _fullInput ?? _previous; prior != null; prior = prior._previous)
            {
                if (!prior.Edits.TryGetValue(key, out JungleBlock? previousBlock)) continue;
                JungleBlock copy = new();
                previousBlock.Tiles.CopyTo(copy.Tiles, 0);
                return copy;
            }
            bool beeMudGrass = _beeMudGrass;
            JungleBlock block = new();
            Span<byte> bytes = MemoryMarshal.AsBytes(block.Tiles.AsSpan());
            if (_region._mudGrassInputs.TryGetValue((key, beeMudGrass), out byte[]? packed) && packed.Length != 0)
            {
                if (packed[0] == MudGrassInputCodec.PaletteRuns)
                    MudGrassInputCodec.Decode(packed.AsSpan(1), bytes);
                else if (packed[0] != MudGrassInputCodec.Brotli || !BrotliDecoder.TryDecompress(packed.AsSpan(1), bytes, out int written) || written != bytes.Length)
                    throw new InvalidDataException("Invalid regional mud grass input.");
                return block;
            }
            ReadOnlySpan<TileSnapshot> input = _region._jungle.Value.DesertInput(key);
            ChunkCoord global = new(_firstChunk + key.X, key.Y);
            input.CopyTo(block.Tiles);
            _region.ApplyMudCavesToGrass((_geometry, global, beeMudGrass), (block.Tiles, _geometry.Height, 1));
            // 空数组记录压缩失败；保留重建路径，避免每次读取都重复试压。
            if (packed == null)
            {
                int limit = bytes.Length / 8;
                byte[] buffer = ArrayPool<byte>.Shared.Rent(limit);
                int length = MudGrassInputCodec.Encode(bytes, buffer.AsSpan(1, limit - 1));
                byte format = MudGrassInputCodec.PaletteRuns;
                if (length < 0)
                {
                    format = MudGrassInputCodec.Brotli;
                    if (!BrotliEncoder.TryCompress(bytes, buffer.AsSpan(1, limit - 1), out length, quality: 1, window: 18)) length = -1;
                }
                buffer[0] = format;
                _region._mudGrassInputs.Add((key, beeMudGrass), length < 0 ? Array.Empty<byte>() : buffer.AsSpan(0, length + 1).ToArray());
                ArrayPool<byte>.Shared.Return(buffer);
            }
            return block;
        }

        protected void SquareWallFrame(int x, int y)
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
