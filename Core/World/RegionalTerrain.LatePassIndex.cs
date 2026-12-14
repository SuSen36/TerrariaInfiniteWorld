using System;
using System.Collections.Generic;
using System.Numerics;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private LatePassIndex? _latePassIndex;
    private FinalPassIndex? _finalPassIndex;
    internal (long Min, long Max)? InitialLateJungleBounds { get; set; }
    internal LatePassIndex LateIndex => _latePassIndex ?? throw new InvalidOperationException("Missing late pass index.");

    internal sealed class LatePassIndex(TerrainRegionSettings settings, int surface, int target)
    {
        internal readonly int Target = target;
        internal ulong[][]? LiquidRows = target >= ChunkGenerator.RegionalSettleLiquidsAgainVersion ? new ulong[settings.Height][] : null;
        internal readonly HashSet<ChunkCoord> Owners = new();
        internal readonly SortedDictionary<long, ulong[]?[]> Columns = new();

        internal const int JungleWallSurfaceDepth = 20;
        internal const int JungleGrassGroup = 1;
        internal const int MossGroup = 6;
        internal const int MudGroup = 7;
        private const int GroupCount = 8;

        private readonly int _stride = (settings.Height + 63) / 64;
        private readonly Dictionary<long, ulong[]> _occupied = new();
        private long _lastColumnX;
        private ulong[]?[]? _lastGroups;
        private ulong[]? _lastOccupied;

        internal void Observe(long globalX, int y, TileSnapshot tile)
        {
            int kind = tile.HasTile ? tile.TileType switch { 2 or 192 => 0, 60 => JungleGrassGroup, 70 => 2, 23 => 3, 199 => 4, 633 => 5,
                _ when settings.DecorationRules.Moss[tile.TileType] => MossGroup, _ => -1 } : -1;
            bool mud = y < surface + JungleWallSurfaceDepth && tile.WallType is 2 or 59;
            if (globalX != _lastColumnX)
            {
                Columns.TryGetValue(globalX, out _lastGroups);
                _occupied.TryGetValue(globalX, out _lastOccupied);
                _lastColumnX = globalX;
            }
            ulong[]?[]? groups = _lastGroups;
            bool present = kind >= 0 || mud;
            if (groups == null && present)
            {
                groups = new ulong[GroupCount][];
                _lastOccupied = new ulong[_stride];
                _occupied.Add(globalX, _lastOccupied);
                Columns.Add(globalX, groups);
                _lastGroups = groups;
            }
            if (groups != null)
            {
                int word = y >> 6;
                ulong bit = 1UL << (y & 63);
                ref ulong occupied = ref _lastOccupied![word];
                // 竖向 owner 可能乱序到达，只有该行已有候选时才需要清位。
                if ((occupied & bit) != 0)
                {
                    for (int group = 0; group < GroupCount; group++)
                    {
                        if (group == kind || group == MudGroup && mud || groups[group] is not { } words) continue;
                        words[word] &= ~bit;
                    }
                    if (!present) occupied &= ~bit;
                }
                else if (present) occupied |= bit;

                if (kind >= 0) (groups[kind] ??= new ulong[_stride])[word] |= bit;
                if (mud) (groups[MudGroup] ??= new ulong[_stride])[word] |= bit;
            }
        }

        internal static IEnumerable<int> Rows(ulong[]? words)
        {
            if (words != null)
                for (int i = 0; i < words.Length; i++)
                    for (ulong bits = words[i]; bits != 0; bits &= bits - 1)
                        yield return i * 64 + BitOperations.TrailingZeroCount(bits);
        }
    }

    private sealed partial class BatchField
    {
        internal bool[]? _latePassSolid;
    }

    private partial class PassLayer
    {
        private long _lateLiquidColumnX;
        private int _lateLiquidColumn;

        private void ObserveLatePass(LatePassIndex index, long globalX, int y, TileSnapshot tile)
        {
            ulong[][]? rows = _version < ChunkGenerator.RegionalSettleLiquidsAgainVersion ? index.LiquidRows : null;
            bool wet = rows != null && (tile.LiquidAmount != 0 || tile.CheckingLiquid);
            ulong[]? row = rows?[y];
            if (wet || row != null)
            {
                if (globalX != _lateLiquidColumnX)
                {
                    _lateLiquidColumn = ChunkGeometry.FloorMod(globalX, _settings.Width);
                    _lateLiquidColumnX = globalX;
                }
                int word = _lateLiquidColumn >> 6;
                ulong bit = 1UL << (_lateLiquidColumn & 63);
                if (wet)
                {
                    row ??= rows![y] = new ulong[(_settings.Width + 63) / 64];
                    row[word] |= bit;
                }
                else if ((row![word] & bit) != 0) row[word] &= ~bit;
            }
            if (_version < ChunkGenerator.RegionalJungleMudWallsVersion) index.Observe(globalX, y, tile);
            if (index.Target >= ChunkGenerator.RegionalCactusPalmCoralVersion && _version < ChunkGenerator.RegionalTileCleanupVersion)
                _region._decorationCandidates!.ObserveCoastalCleanup(globalX, y, in tile);
            _region._finalPassIndex?.Observe(globalX, y, tile);
        }
    }
}
