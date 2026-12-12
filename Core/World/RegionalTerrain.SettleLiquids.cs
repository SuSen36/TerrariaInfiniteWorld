using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Numerics;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal bool SettleQuickFall { get; private set; }
    internal (int Cycle, int StuckCount, int StuckAmount) SettleUpdateState { get; private set; }

    // 第51项的 WaterCheck 重建两个队列。ApplyBatch 只追加本块拥有的结果。
    internal void ApplySettleLiquids(ChunkGenContext ctx, int version)
    {
        int oldActive = ctx.Chunk.Liquids.Count;
        int oldBuffer = ctx.Chunk.LiquidBuffers.Count;
        ApplyBatch(ctx, version);
        ctx.Chunk.Liquids.RemoveRange(0, oldActive);
        ctx.Chunk.LiquidBuffers.RemoveRange(0, oldBuffer);
    }

    private sealed partial class BatchField
    {
        private ulong[][] _settleColumns = [];
        private List<(int X, int Y, int Kill)>? _settleActive;
        private List<(int X, int Y)>? _settleBuffer;
        private ushort _settleCrackedType;
        private const int SettleCycles = 10;
        private int _settleCapacity;

        private void GenerateSettleLiquids(bool reducedMaxLiquids = false, bool generatingWorld = true)
        {
            Point? center = generatingWorld
                ? _region._batch[ChunkGenerator.RegionalShimmerVersion - ChunkGenerator.RegionalMarbleVersion]?.ShimmerCenter ?? throw new InvalidOperationException("Settle Liquids requires the generated Shimmer center.")
                : null;
            _settleCrackedType = _region.DungeonState?.CrackedType ?? throw new InvalidOperationException("Settle Liquids requires the generated Dungeon state.");
            _settleCapacity = reducedMaxLiquids ? 5000 : ActiveLiquidLimit + 1;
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
                if (tile.LiquidAmount == 0 && tile.LiquidKind == LiquidKind.Water) Cell(x, y, true).LiquidKind = LiquidKind.None;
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
            (int cycle, int stuckCount, int stuckAmount) = _version == ChunkGenerator.RegionalSettleLiquidsAgainVersion ? _region.SettleUpdateState : default;
            int removalThreshold = _settings.LiquidServerMode ? SettleCycles : 8;
            for (int round = 0; round <= 10; round++)
            {
                if (round == 10 && _version == ChunkGenerator.RegionalSettleLiquidsAgainVersion &&
                    _settings.ColumnMode == TerrainColumnMode.Continuous) ApplyUnderworldSeamPools();
                RebuildSettleQueue();
                if (round == 10) break;
                int budget = (_settleActive.Count + _settleBuffer.Count) * 5;
                while (_settleActive.Count != 0 && budget-- > 0)
                {
                    _region.SettleQuickFall = true;
                    int slice = _settleCapacity / SettleCycles;
                    int start = cycle * slice;
                    cycle++;
                    int end = cycle == SettleCycles ? _settleActive.Count : cycle * slice;
                    if (end > _settleActive.Count) { end = _settleActive.Count; cycle = SettleCycles; }
                    for (int i = start; i < end; i++) UpdateSettleCell(i);
                    if (cycle != SettleCycles) continue;
                    cycle = 0;
                    for (int i = _settleActive.Count - 1; i >= 0; i--)
                    {
                        (int x, int y, int kill) = _settleActive[i];
                        if (kill < removalThreshold) continue;
                        if (Cell(x, y).LiquidAmount == 254) Cell(x, y, true).LiquidAmount = byte.MaxValue;
                        DeleteSettleCell(i, false);
                    }
                    int refill = Math.Min(_settleActive.Count, _settleBuffer.Count);
                    for (int i = 0; i < refill; i++)
                    {
                        (int x, int y) = _settleBuffer[0];
                        Cell(x, y, true).CheckingLiquid = false;
                        EnqueueSettleCell(x, y);
                        _settleBuffer[0] = _settleBuffer[^1];
                        _settleBuffer.RemoveAt(_settleBuffer.Count - 1);
                    }
                    if (_settleActive.Count > 0 && Math.Abs(_settleActive.Count - stuckAmount) < 50) stuckCount++;
                    else { stuckCount = 0; stuckAmount = _settleActive.Count; }
                    if (stuckCount < 10000) continue;
                    for (int i = _settleActive.Count - 1; i >= 0; i--) DeleteSettleCell(i, true);
                    stuckCount = 0;
                }
            }
            for (int i = 0; i < _settleActive.Count + _settleBuffer.Count; i++)
            {
                (int x, int y) = i < _settleActive.Count ? (_settleActive[i].X, _settleActive[i].Y) : _settleBuffer[i - _settleActive.Count];
                ChunkCoord key = _geometry.GetChunkCoord(x, y);
                if (!Water.TryGetValue(key, out List<(int X, int Y, int Order)>? queue)) Water.Add(key, queue = new());
                int order = i < _settleActive.Count ? i : ActiveLiquidLimit + i - _settleActive.Count;
                queue.Add((x, y, order));
            }
            LiquidCount = _settleActive.Count + _settleBuffer.Count;
            _region.SettleUpdateState = (cycle, stuckCount, stuckAmount);
            if (_version == ChunkGenerator.RegionalSettleLiquidsVersion)
            {
                CaptureSandDrainCandidates(FinalSettleWetCells());
                _region._settledWetColumns = _settleColumns;
            }
            _settleColumns = [];
            _settleActive = null;
            _settleBuffer = null;
        }

        private IEnumerable<(int X, int Y)> IndexedSettleRows((int Top, int Bottom) rows, (int Left, int Right) cols)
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

        private void ClearSettleShimmerWater(Point center)
        {
            const int radius = 150;
            (int, int) rows = (Math.Max(0, center.Y - radius), Math.Min(_settings.Height - 1, center.Y + radius / 2));
            (int, int) cols = (Math.Max(0, center.X - radius), Math.Min(_settings.Width - 1, center.X + radius));
            foreach ((int x, int y) in IndexedSettleRows(rows, cols))
            {
                int dx = x - center.X, dy = y - center.Y;
                TileSnapshot tile = Cell(x, y);
                if (dx * dx + dy * dy >= radius * radius || tile.LiquidAmount == 0 || tile.LiquidKind == LiquidKind.Shimmer) continue;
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
            foreach ((int x, int y) in IndexedSettleColumns())
            {
                TileSnapshot tile = Cell(x, y);
                if (tile.LiquidAmount != 0) yield return (x, y);
                else
                {
                    _settleColumns[x][y / 64] &= ~(1UL << (y & 63));
                    if (tile.LiquidKind == LiquidKind.Water) Cell(x, y, true).LiquidKind = LiquidKind.None;
                }
            }
        }

        private IEnumerable<(int X, int Y)> IndexedSettleColumns()
        {
            for (int x = 0; x < _settleColumns.Length; x++)
            {
                if (_settleColumns[x] is not ulong[] words) continue;
                for (int word = words.Length - 1; word >= 0; word--)
                {
                    for (ulong bits = words[word]; bits != 0;)
                    {
                        int bit = 63 - BitOperations.LeadingZeroCount(bits);
                        bits &= ~(1UL << bit);
                        yield return (x, word * 64 + bit);
                    }
                }
            }
        }
    }

    private abstract partial class RegionalTileField
    {
        internal RegionalTileField? PreviousLiquidInput => _previous;
    }
}
