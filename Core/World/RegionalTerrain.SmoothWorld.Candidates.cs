using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private ulong[][] CollectSmoothCandidates()
        {
            int width = _settings.Width, height = _settings.Height;
            int words = (height + 63) / 64;
            ulong[][] active = new ulong[width][], unresolved = new ulong[width][];
            ulong[][] special = new ulong[width][], candidates = new ulong[width][];
            for (int x = 0; x < width; x++)
            {
                int surface = (int)_region.Surface[x];
                active[x] = new ulong[words];
                unresolved[x] = new ulong[words];
                special[x] = new ulong[words];
                candidates[x] = new ulong[words];
                for (int word = surface / 64; word < words; word++)
                    active[x][word] = word == surface / 64 ? ulong.MaxValue << (surface & 63) : ulong.MaxValue;
            }

            // 仅这些足迹能改变第 20 项以前的活动位。其余基础材料保持整列的地表阶跃。
            foreach (IGrouping<ChunkCoord, KeyValuePair<(int X, int Y), TileSnapshot>> group in _region._dunes.Value)
                foreach (KeyValuePair<(int X, int Y), TileSnapshot> edit in group) Mark(edit.Key);
            foreach (IGrouping<ChunkCoord, (int X, int Y)> group in _region._tunnels.Value.Concat(_region._mountains.Value).Concat(_region._grass.Value))
                foreach ((int x, int y) in group) Mark((x, y));
            foreach (IGrouping<ChunkCoord, KeyValuePair<(int X, int Y), SurfaceCut>> group in _region._surfaceCaves.Value)
                foreach (KeyValuePair<(int X, int Y), SurfaceCut> edit in group) Mark(edit.Key);
            foreach (byte[][] mask in new[] { _region._smallHoles.Value, _region._dirtLayerCaves.Value, _region._rockLayerCaves.Value })
            {
                for (int x = 0; x < width; x++)
                {
                    if (mask[x] is not byte[] column) continue;
                    for (int i = 0; i < column.Length; i++)
                        for (int hit = column[i], y = i * 4; hit != 0; hit >>= 2, y++)
                            if ((hit & 3) != 0) Mark((x, y));
                }
            }
            foreach (WaveSlice slice in _region._waveSlices.Value)
                for (int y = slice.Top; y < slice.End; y++) Mark((slice.X, y));
            if (_settings.DontStarve)
                foreach (IGrouping<ChunkCoord, WaveEdit> group in _region._waveEffects.Value.Tiles)
                    foreach (WaveEdit edit in group) Mark((edit.X, edit.Y));
            foreach ((ChunkCoord owner, JungleBlock block) in _region._jungle.Value.Edits)
                foreach (int index in block.Modified) Mark(Position(owner, index));

            // 第 20 项删除的连通分量少于 20 格，任一成员向左、向右各 19 格内必有空气。
            // 用可能的空气作上界，只对这种不确定位置查询最终输入，保留完整岩层的跳过能力。
            for (int x = SmoothMargin - 2; x < width - SmoothMargin + 2; x++)
            {
                for (int word = 0; word < words; word++)
                {
                    ulong left = 0, right = 0;
                    for (int offset = 1; offset < ClumpLimit; offset++)
                    {
                        int a = Math.Max(0, x - offset), b = Math.Min(width - 1, x + offset);
                        left |= ~active[a][word] | unresolved[a][word];
                        right |= ~active[b][word] | unresolved[b][word];
                    }
                    candidates[x][word] = left & right & active[x][word];
                }
            }
            for (int x = 0; x < width; x++)
            {
                for (int word = 0; word < words; word++) unresolved[x][word] |= candidates[x][word];
                Array.Clear(candidates[x]);
            }
            foreach (Dictionary<ChunkCoord, JungleBlock> edits in new[] { _region._desert!.Edits, _region._islands!.Edits, _region._mushrooms!.Edits })
                foreach ((ChunkCoord owner, JungleBlock block) in edits)
                    foreach (int i in block.Modified) Record(Position(owner, i), block.Tiles[i]);
            foreach (BatchField? prior in _region._batch)
            {
                if (prior == null || prior._version >= _version) break;
                foreach ((ChunkCoord owner, (int Index, TileSnapshot Tile)[] layer) in prior.OrderedChanges)
                    foreach ((int i, TileSnapshot tile) in layer) Record(Position(owner, i), tile);
                if (prior._version == ChunkGenerator.RegionalCorruptionVersion)
                    foreach ((ChunkCoord owner, (int Index, TileSnapshot Tile)[] layer) in _region._evilSurface)
                        foreach ((int i, TileSnapshot tile) in layer) Record(Position(owner, i), tile);
            }
            for (int x = SmoothMargin - 2; x < width - SmoothMargin + 2; x++)
            {
                for (int word = 0; word < words; word++)
                    for (ulong bits = unresolved[x][word]; bits != 0; bits &= bits - 1)
                    {
                        int y = word * 64 + BitOperations.TrailingZeroCount(bits);
                        if (y >= SmoothMargin - 2 && y < height - SmoothMargin + 2) Record((x, y), Cell(x, y));
                    }
                if (x % _geometry.Width == _geometry.Width - 1 || x == width - SmoothMargin + 1)
                    Array.Clear(_blocks, _columnIndex[x].Slot, _rows);
            }
            for (int x = SmoothMargin - 2; x < width - SmoothMargin + 2; x++)
            {
                for (int word = 0; word < words; word++)
                {
                    ulong current = active[x][word];
                    ulong above = current << 1 | (word == 0 ? 0UL : active[x][word - 1] >> 63);
                    ulong edges = (current ^ above) | (current ^ active[x - 1][word]) | special[x][word];
                    for (; edges != 0; edges &= edges - 1)
                    {
                        int y = word * 64 + BitOperations.TrailingZeroCount(edges);
                        for (int col = x - 2; col <= x + 2; col++)
                            for (int row = Math.Max(SmoothMargin, y - 2); row <= Math.Min(height - SmoothMargin - 1, y + 2); row++)
                                candidates[col][row / 64] |= 1UL << (row & 63);
                    }
                }
            }
            return candidates;

            void Mark((int X, int Y) at) => unresolved[at.X][at.Y / 64] |= 1UL << (at.Y & 63);
            (int X, int Y) Position(ChunkCoord owner, int index) =>
                (checked((int)_geometry.GetChunkStartX(owner)) + index / _geometry.Height, _geometry.GetChunkStartY(owner) + index % _geometry.Height);
            void Record((int X, int Y) at, TileSnapshot tile)
            {
                (int x, int y) = at;
                int word = y / 64;
                ulong bit = 1UL << (y & 63);
                unresolved[x][word] &= ~bit;
                if (tile.HasTile) active[x][word] |= bit;
                else active[x][word] &= ~bit;
                bool unusual = tile.HalfBlock || tile.Slope != 0 || tile.TileType == 136 ||
                    tile.HasTile && (tile.Inactive || tile.TileType == 137 || !SolidGenerationMaterial(tile.TileType));
                if (unusual) special[x][word] |= bit;
                else special[x][word] &= ~bit;
            }
        }
    }
}
