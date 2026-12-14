using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Numerics;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal bool SettleQuickFall { get; set; }
    internal (int Cycle, int StuckCount, int StuckAmount) SettleUpdateState { get; set; }

    private ulong[][]? _settledWetColumns;
    private int _nextWetVersion;

    internal partial class PassLayer
    {
        public IEnumerable<(int X, int Y)> CurrentWetCells(int distance = 0)
        {
            // 同一区域只前进一次。瀑布的两遍候选共享快照，结冰只补其间发布的改动。
            ulong[][] columns = _region._settledWetColumns ?? throw new InvalidOperationException("Missing settled liquid columns.");
            for (int version = _region._nextWetVersion; version < _version; version++)
            {
                PassLayer previous = _region._batch[version - ChunkGenerator.RegionalMarbleVersion]!;
                foreach ((ChunkCoord owner, (int Index, TileSnapshot Tile)[] changes) in previous.Changes)
                {
                    int left = checked((int)_geometry.GetChunkStartX(owner));
                    int top = _geometry.GetChunkStartY(owner);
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
            _region._nextWetVersion = _version;

            // 相邻两列按位合并，同一候选只出现一次。这里按行升序，液体队列的 SettleColumnCells 则按行降序。
            for (int x = distance; x < columns.Length - distance; x++)
            {
                ulong[]? left = columns[x - distance];
                ulong[]? right = distance == 0 ? null : columns[x + distance];
                int count = left?.Length ?? right?.Length ?? 0;
                for (int word = 0; word < count; word++)
                {
                    ulong candidates = (left?[word] ?? 0) | (right?[word] ?? 0);
                    for (ulong bits = candidates; bits != 0; bits &= bits - 1)
                        yield return (x, word * 64 + BitOperations.TrailingZeroCount(bits));
                }
            }
        }
    }

    internal sealed partial class BatchField
    {
        private ulong[][] _settleColumns = [];
        private List<(int X, int Y, int Kill)>? _settleActive;
        private List<(int X, int Y)>? _settleBuffer;
        private ushort _settleCrackedType;
        private int _settleCapacity;

        public (List<(int X, int Y, int Kill)> Active, List<(int X, int Y)> Buffer, int Capacity) BeginSettlement()
        {
            bool generatingWorld = _settings.WorldGenActive && _settings.GeneratingWorld;
            Point? center = generatingWorld
                ? (_region._batch[ChunkGenerator.RegionalShimmerVersion - ChunkGenerator.RegionalMarbleVersion] as BatchField)?.ShimmerCenter ?? throw new InvalidOperationException("Settle Liquids requires the generated Shimmer center.")
                : null;
            _settleCrackedType = _region.DungeonState?.CrackedType ?? throw new InvalidOperationException("Settle Liquids requires the generated Dungeon state.");
            _settleCapacity = _settings.ReducedMaxLiquids ? 5000 : ActiveLiquidLimit + 1;
            if (_version == ChunkGenerator.RegionalSettleLiquidsAgainVersion)
            {
                _latePassSolid![10] = _latePassSolid[138] = _latePassSolid[190] = _latePassSolid[191] = _latePassSolid[192] = _latePassSolid[484] = _latePassSolid[546] = false;
                _latePassSolid[379] = true;
                LatePassIndex latePass = _region._latePassIndex!;
                _underworldWetRows = latePass.LiquidRows ?? throw new InvalidOperationException("Missing post-Larva liquid index.");
            }
            else
            {
                IndexUnderworldLiquidSources();
                // WaterCheck 也清理已经干涸的旧队列格。旧顺序在第一次 WaterCheck 时被丢弃。
                if (_settings.DontStarve)
                    foreach (IGrouping<ChunkCoord, (int X, int Y, bool Buffered, int Order)> group in _region._waveEffects.Value.Water)
                        foreach ((int x, int y, _, _) in group) MarkUnderworldLiquid(x, y);
                foreach (IGrouping<ChunkCoord, (int X, int Y, int Order)> group in _region._jungle.Value.Queues)
                    foreach ((int x, int y, _) in group) MarkUnderworldLiquid(x, y);
                for (RegionalTileField? stage = _previous; stage != null; stage = stage.PreviousLiquidInput)
                    foreach (List<(int X, int Y, int Order)> queue in stage.Water.Values)
                        foreach ((int x, int y, _) in queue) MarkUnderworldLiquid(x, y);
            }

            if (center.HasValue) ClearSettleShimmerWater(center.Value);
            foreach ((int x, int y) in IndexedSettleRows((3, _settings.Height - 3), (4, _settings.Width - 5)))
                SettleWaterAt(x, y);
            if (center.HasValue) ClearSettleShimmerWater(center.Value);

            _settleColumns = new ulong[_settings.Width][];
            foreach ((int x, int y) in IndexedSettleRows((0, _settings.Height - 1), (0, _settings.Width - 1)))
            {
                ref TileSnapshot tile = ref Cell(x, y);
                if (tile.LiquidAmount > 0 || tile.CheckingLiquid) IndexSettleColumn(x, y);
            }
            // QuickWater 的帧更新已发出 AddWater；只有进入活动队列的格在入队时清除 SkipLiquid。
            foreach (List<(int X, int Y, int Order)> queue in Water.Values)
            {
                foreach ((int x, int y, int order) in queue)
                {
                    if (order < _settleCapacity - 1 && Cell(x, y).SkipLiquid) Cell(x, y, true).SkipLiquid = false;
                    IndexSettleColumn(x, y);
                }
            }
            if (_version == ChunkGenerator.RegionalSettleLiquidsAgainVersion) _region._latePassIndex!.LiquidRows = null;
            _underworldWetRows = [];
            _settleActive = new();
            _settleBuffer = new();
            return (_settleActive, _settleBuffer, _settleCapacity);
        }

        public void FinishSettlement()
        {
            for (int i = 0; i < _settleActive.Count + _settleBuffer.Count; i++)
            {
                (int x, int y) = i < _settleActive.Count ? (_settleActive[i].X, _settleActive[i].Y) : _settleBuffer[i - _settleActive.Count];
                ChunkCoord key = _geometry.GetChunkCoord(x, y);
                if (!Water.TryGetValue(key, out List<(int X, int Y, int Order)>? queue)) Water.Add(key, queue = new());
                int order = i < _settleActive.Count ? i : ActiveLiquidLimit + i - _settleActive.Count;
                queue.Add((x, y, order));
            }
            LiquidCount = _settleActive.Count + _settleBuffer.Count;
            if (_version == ChunkGenerator.RegionalSettleLiquidsVersion)
            {
                CaptureSandDrainCandidates(FinalSettleWetCells());
                _region._settledWetColumns = _settleColumns;
                _region._nextWetVersion = _version + 1;
            }
            _settleColumns = [];
            _settleActive = null;
            _settleBuffer = null;
        }

        internal IEnumerable<(int X, int Y)> IndexedSettleRows((int Top, int Bottom) rows, (int Left, int Right) cols)
        {
            for (int y = rows.Bottom; y >= rows.Top; y--)
            {
                if (_underworldWetRows[y] is not ulong[] row) continue;
                for (int word = cols.Left / 64; word <= cols.Right / 64; word++)
                {
                    ulong remaining = ulong.MaxValue;
                    ulong pending = row[word];
                    while (pending != 0)
                    {
                        int bit = BitOperations.TrailingZeroCount(pending);
                        int x = word * 64 + bit;
                        remaining = (ulong.MaxValue - 1) << bit;
                        // 下一次 MoveNext 重新读本字，可见刚落在同一行右侧的新液格。
                        if (x >= cols.Left && x <= cols.Right) yield return (x, y);
                        pending = row[word] & remaining;
                    }
                }
            }
        }

        internal void ClearSettleShimmerWater(Point center)
        {
            const int radius = 150;
            (int, int) rows = (Math.Max(0, center.Y - radius), Math.Min(_settings.Height - 1, center.Y + radius / 2));
            (int, int) cols = (Math.Max(0, center.X - radius), Math.Min(_settings.Width - 1, center.X + radius));
            foreach ((int x, int y) in IndexedSettleRows(rows, cols))
            {
                int dx = x - center.X, dy = y - center.Y;
                TileSnapshot tile = Cell(x, y);
                if (dx * dx + dy * dy >= radius * radius || tile.LiquidAmount == 0 || tile.LiquidType == LiquidID.Shimmer) continue;
                Cell(x, y, true).LiquidAmount = 0;
            }
        }

        private void IndexSettleColumn(int x, int y)
        {
            ulong[] words = _settleColumns[x] ??= new ulong[(_settings.Height + 63) / 64];
            words[y / 64] |= 1UL << (y & 63);
        }

        private IEnumerable<(int X, int Y)> FinalSettleWetCells()
        {
            foreach ((int x, int y) in new SettleColumnCells(_settleColumns))
            {
                TileSnapshot tile = Cell(x, y);
                if (tile.LiquidAmount != 0) yield return (x, y);
                else
                {
                    _settleColumns[x][y / 64] &= ~(1UL << (y & 63));
                }
            }
        }

        private struct SettleColumnCells(ulong[][] columns)
        {
            private ulong[]? _words;
            private ulong _bits;
            private int _x = -1;
            private int _word;
            private int _y;

            public readonly (int X, int Y) Current => (_x, _y);
            public readonly SettleColumnCells GetEnumerator() => this;

            public bool MoveNext()
            {
                while (_bits == 0 && _x < columns.Length)
                {
                    // 队列重建会修改索引，当前字仍按进入这一字时的快照遍历。
                    if (_word > 0) _bits = _words![--_word];
                    else if (++_x < columns.Length)
                    {
                        _words = columns[_x];
                        _word = _words?.Length ?? 0;
                    }
                }
                bool found = _bits != 0;
                if (found)
                {
                    int bit = 63 - BitOperations.LeadingZeroCount(_bits);
                    _bits &= ~(1UL << bit);
                    _y = _word * 64 + bit;
                }
                return found;
            }
        }
    }

    internal abstract partial class RegionalTileField
    {
        internal RegionalTileField? PreviousLiquidInput => _previous;
    }
}
