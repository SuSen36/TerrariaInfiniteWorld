using System.Collections.Generic;
using System.Numerics;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private SuffixCandidates? _suffixCandidates;
    private FinalPassIndex? _finalPassIndex;
    internal (long Min, long Max)? InitialLateJungleBounds { get; private set; }

    private sealed class SuffixCandidates(TerrainRegionSettings settings, int surface, int target)
    {
        internal readonly int Target = target;
        internal ulong[][]? LiquidRows = target >= ChunkGenerator.RegionalSettleLiquidsAgainVersion ? new ulong[settings.Height][] : null;
        internal readonly HashSet<ChunkCoord> Owners = new();
        internal readonly SortedDictionary<long, ulong[]?[]> Columns = new();

        private long _lastColumnX;
        private ulong[]?[]? _lastGroups;

        internal void Observe(long globalX, int y, TileSnapshot tile)
        {
            int kind = tile.HasTile ? tile.TileType switch { 2 or 192 => 0, 60 => 1, 70 => 2, 23 => 3, 199 => 4, 633 => 5,
                _ when settings.DecorationRules.Moss[tile.TileType] => 6, _ => -1 } : -1;
            bool mud = y < surface + 20 && tile.WallType is 2 or 59;
            if (globalX != _lastColumnX)
            {
                Columns.TryGetValue(globalX, out _lastGroups);
                _lastColumnX = globalX;
            }
            ulong[]?[]? groups = _lastGroups;
            if (groups == null)
            {
                if (kind < 0 && !mud) return;
                groups = new ulong[8][];
                Columns.Add(globalX, groups);
                _lastGroups = groups;
            }
            for (int group = 0; group < groups.Length; group++)
            {
                bool set = group == kind || group == 7 && mud;
                if (!set && groups[group] == null) continue;
                ulong[] words = groups[group] ??= new ulong[(settings.Height + 63) / 64];
                ulong bit = 1UL << (y & 63);
                if (set) words[y / 64] |= bit;
                else words[y / 64] &= ~bit;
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
        internal bool[]? _suffixSolid;

        private void ObserveSuffix(SuffixCandidates index, long globalX, int y, TileSnapshot tile)
        {
            if (_version < ChunkGenerator.RegionalSettleLiquidsAgainVersion && index.LiquidRows is { } rows)
            {
                int x = ChunkGeometry.FloorMod(globalX, _settings.Width);
                ulong bit = 1UL << (x & 63);
                if (tile.LiquidAmount != 0 || tile.CheckingLiquid || tile.LiquidKind == LiquidKind.Water)
                {
                    ulong[] row = rows[y] ??= new ulong[(_settings.Width + 63) / 64];
                    row[x >> 6] |= bit;
                }
                else if (rows[y] is { } row) row[x >> 6] &= ~bit;
            }
            if (_version < ChunkGenerator.RegionalJungleMudWallsVersion) index.Observe(globalX, y, tile);
            if (index.Target >= ChunkGenerator.RegionalCactusPalmCoralVersion && _version < ChunkGenerator.RegionalTileCleanupVersion)
                _region._decorationCandidates!.ObserveCoastalCleanup(globalX, y, in tile);
            _region._finalPassIndex?.Observe(globalX, y, tile);
        }
    }
}
