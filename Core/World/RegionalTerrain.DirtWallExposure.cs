using System;
using System.Collections.Generic;
using System.Linq;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private Random? _preparedDirtRandom;
        private const int DirtWallReach = 3;
        private static readonly int[] DirtWallOffsets = [-1, -2, -3, 1, 2, 3];
        private Dictionary<ChunkCoord, (int Index, TileSnapshot Tile)[]>? _preparedDirtWalls;

        // Shimmer 的所有写入已完成，但仍可读取该阶段的输入和自己的 Modified。
        private void PrepareDirtWallCleanup()
        {
            if (_preparedDirtWalls != null) return;
            int[][] rows = CollectDirtWallCandidates();
            HashSet<(int X, int Y)> removed = new();
            Random random = new(_region._regionSeed);
            for (int sweep = 0; sweep < 2; sweep++)
            {
                bool forward = sweep == 0;
                int first = forward ? 3 : _settings.Width - 5, end = forward ? _settings.Width - 3 : 4;
                for (int x = first; forward ? x < end : x > end; x += forward ? 1 : -1)
                {
                    bool exposed = true;
                    int previous = -1;
                    foreach (int y in rows[x])
                    {
                        // 实心非沙必定封闭，开窗必定恢复。两者之间的行沿用进入时的状态。
                        for (int r = y - 1; r > previous; r--)
                        {
                            ref TileSnapshot above = ref Cell(x, r);
                            if (above.HasTile && !Protected(above.TileType, forward)) { exposed = false; break; }
                            if (Open(x, r)) { exposed = true; break; }
                        }
                        previous = y;
                        if (!exposed) { exposed = Open(x, y); continue; }
                        ushort wall = Wall(x, y);
                        if (wall is 2 or 40 or 64 || forward && wall == 86) removed.Add((x, y));
                        ref TileSnapshot center = ref Cell(x, y);
                        if (Protected(center.TileType, forward)) continue;
                        foreach (int dx in DirtWallOffsets)
                        {
                            if (Wall(x + dx, y) is not (2 or 40)) continue;
                            if (Math.Abs(dx) == 1 || random.Next(2) == 0) removed.Add((x + dx, y));
                        }
                        exposed = !center.HasTile;
                    }
                }
            }

            Dictionary<ChunkCoord, (int Index, TileSnapshot Tile)[]> result = new();
            foreach (IGrouping<ChunkCoord, (int X, int Y)> owner in removed.GroupBy(p => _geometry.GetChunkCoord(p.X, p.Y)))
            {
                result.Add(owner.Key, owner.Select(p =>
                {
                    TileSnapshot tile = Cell(p.X, p.Y);
                    tile.WallType = 0;
                    return (_geometry.GetLocalX(p.X) * _geometry.Height + _geometry.GetLocalY(p.Y), tile);
                }).OrderBy(entry => entry.Item1).ToArray());
            }
            _preparedDirtWalls = result;
            _preparedDirtRandom = random;

            static bool Protected(ushort type, bool forward) => type == 53 || forward && type is (112 or 234);
            ushort Wall(int x, int y) => removed.Contains((x, y)) ? (ushort)0 : Cell(x, y).WallType;
            bool Open(int x, int y) => !Cell(x, y).HasTile && !Cell(x, y + 1).HasTile && !Cell(x, y + 2).HasTile && !Cell(x, y + 3).HasTile
                && Wall(x, y) == 0 && Wall(x, y + 1) == 0 && Wall(x, y + 2) == 0 && Wall(x, y + 3) == 0 && Wall(x, y + 4) == 0
                && Wall(x - 1, y) == 0 && Wall(x + 1, y) == 0 && Wall(x - 2, y) == 0 && Wall(x + 2, y) == 0;
        }

        // 41 只发布按 owner 打包的真实删墙结果。后续 BatchField 仍经同一条 Changes 链取输入。
        private void PublishDirtWallCleanup()
        {
            if (_previous is not BatchField prior || prior._preparedDirtWalls == null)
                throw new InvalidOperationException("Clean Up Dirt requires the completed Shimmer wall edits.");
            foreach ((ChunkCoord owner, (int Index, TileSnapshot Tile)[] entries) in prior._preparedDirtWalls)
                Changes[owner] = entries;
        }

        internal void ApplyDirtWallCleanup(ChunkGenContext ctx, ChunkCoord owner)
        {
            // Changes 为后续区域层保留完整前态；投影时仅写本阶段拥有的墙字段。
            if (Changes.TryGetValue(owner, out (int Index, TileSnapshot Tile)[]? entries))
            {
                foreach ((int index, _) in entries)
                {
                    int x = index / _geometry.Height, y = index % _geometry.Height;
                    TileSnapshot tile = ctx.Chunk[x, y];
                    tile.WallType = 0;
                    ctx.Chunk.SetTileWithoutDirty(x, y, tile);
                }
            }
        }

        private int[] CollectNativeDirtWallStarts()
        {
            int width = _settings.Width, limit = _region._worldSurface;
            bool continuous = _settings.ColumnMode == TerrainColumnMode.Continuous;
            int inputEnd = continuous ? limit + 1 : limit;
            int[] surface = Array.ConvertAll(_region.Surface, s => (int)s);
            Dictionary<(int X, int Y), bool> overrides = new();
            foreach (((int x, int y), TileSnapshot tile) in _region._dunes.Value.SelectMany(group => group))
                if (y < inputEnd && tile.HasTile != (y >= surface[x])) overrides.Add((x, y), tile.HasTile);
            foreach ((int x, int y) in _region._tunnels.Value.Concat(_region._mountains.Value).SelectMany(group => group))
            {
                if (y >= inputEnd) continue;
                if (y < surface[x]) overrides[(x, y)] = true;
                else overrides.Remove((x, y));
            }

            // 纯地表剖面只命中对齐的顶。错位顶必须包含改变 active 的事件，
            // 最远会读取顶下方一行或顶上方两行。
            int[] starts = new int[width];
            Array.Fill(starts, limit);
            Func<int, int, bool> active = Active;
            int earliestOffset = continuous ? -1 : 0;
            for (int x = 1; x < width - 1; x++)
            {
                int y = 1 + Math.Max(0, Math.Max(surface[x], Math.Max(surface[x - 1], surface[x + 1])));
                if (y < limit && _region.HasDirtWallRoof((x, y), active)) starts[x] = y;
            }
            foreach ((int x, int y) in overrides.Keys)
            {
                for (int col = Math.Max(1, x - 1); col <= Math.Min(width - 2, x + 1); col++)
                    for (int row = Math.Max(1, y + earliestOffset); row <= y + 2 && row < starts[col]; row++)
                        if (_region.HasDirtWallRoof((col, row), active)) starts[col] = row;
            }
            return starts;

            bool Active(int x, int y) => overrides.TryGetValue((x, y), out bool active) ? active : y >= surface[x];
        }

        private int[][] CollectDirtWallCandidates()
        {
            int width = _settings.Width, limit = _region._worldSurface;
            HashSet<int>?[] candidates = new HashSet<int>?[width];
            int[] nativeWall = CollectNativeDirtWallStarts();
            int[] nearWall = new int[width];
            Array.Fill(nearWall, limit);
            for (int x = DirtWallReach; x < width - DirtWallReach; x++)
            {
                for (int col = x - DirtWallReach; col <= x + DirtWallReach; col++) nearWall[x] = Math.Min(nearWall[x], nativeWall[col]);
                // 原始天空一直延伸至首块的上一行；首块自身也以 exposed 状态处理。
                for (int y = nearWall[x]; y < limit && y <= (int)_region.Surface[x]; y++) Add(x, y);
            }

            foreach (((int x, int y), TileSnapshot tile) in _region._dunes.Value.SelectMany(group => group)) Input((x, y), tile, true);
            foreach ((int x, int y) in _region._ocean.Value.SelectMany(group => group)) Opening(x, y, false);
            foreach ((int x, int y) in _region._sandPatches.Value.InRange((DirtWallReach, 0, width - DirtWallReach, limit - 1))) Opening(x, y, false);
            foreach (KeyValuePair<(int X, int Y), SurfaceCut> cut in _region._surfaceCaves.Value.SelectMany(group => group)) Opening(cut.Key.X, cut.Key.Y, true);
            if (_settings.DontStarve)
                foreach (WaveEdit edit in _region._waveEffects.Value.Tiles.SelectMany(group => group))
                    if (edit.Killed) Opening(edit.X, edit.Y, true);

            // 三种洞穴保存首次命中的两位事件。仅读候选墙带及小土团的下边缘，跳过全零字节。
            foreach (byte[][] mask in new[] { _region._smallHoles.Value, _region._dirtLayerCaves.Value, _region._rockLayerCaves.Value })
            {
                for (int x = DirtWallReach; x < width - DirtWallReach; x++)
                {
                    if (mask[x] is not byte[] column || nearWall[x] >= limit) continue;
                    int start = Math.Max(0, nearWall[x] - 1) / 4;
                    int end = Math.Min(column.Length, (limit + ClumpLimit + 3) / 4);
                    for (int i = start; i < end; i++)
                    {
                        int hits = column[i];
                        for (int y = 4 * i; hits != 0; hits >>= 2, y++)
                            if ((hits & 3) != 0) Opening(x, y, true);
                    }
                }
            }

            AddBlocks(_region._jungle.Value.Edits, true);
            AddBlocks(_region._desert!.Edits, false);
            AddBlocks(_region._islands!.Edits, false);
            AddBlocks(_region._mushrooms!.Edits, false);
            foreach (BatchField? field in _region._batch)
            {
                if (field == null || field._version >= _version) continue;
                foreach ((ChunkCoord owner, (int Index, TileSnapshot Tile)[] entries) in field.OrderedChanges)
                {
                    int top = _geometry.GetChunkStartY(owner);
                    if (top >= limit) continue;
                    int left = checked((int)_geometry.GetChunkStartX(owner));
                    foreach ((int index, TileSnapshot tile) in entries)
                        Input((left + index / _geometry.Height, top + index % _geometry.Height), tile, false);
                }
            }
            for (int slot = 0; slot < _blocks.Length; slot++)
            {
                if (_blocks[slot] is not JungleBlock block || block.Modified.Count == 0) continue;
                AddBlock(new ChunkCoord(slot / _rows, slot % _rows), block, false);
            }
            return Array.ConvertAll(candidates, set => set == null ? Array.Empty<int>() : set.Order().ToArray());

            void Add(int x, int y) => (candidates[x] ??= new HashSet<int>()).Add(y);
            void Opening(int x, int y, bool beforeClumps)
            {
                // 原生小土团小于 ClumpLimit；同列向下必在此距离内遇到生成前的空气。
                int from = beforeClumps ? y - ClumpLimit + 2 : y + 1;
                for (int row = Math.Max(nearWall[x], from); row <= y + 1 && row < limit; row++) Add(x, row);
            }
            void Input((int X, int Y) point, TileSnapshot tile, bool beforeClumps)
            {
                (int x, int y) = point;
                if (!tile.HasTile) Opening(x, y, beforeClumps);
                else if (tile.TileType is 53 or 112 or 234) Opening(x, y, false);
                if (y >= limit || tile.WallType is not (2 or 40 or 64 or 86)) return;
                int reach = tile.WallType is 2 or 40 ? DirtWallReach : 0;
                for (int col = Math.Max(DirtWallReach, x - reach); col <= Math.Min(width - DirtWallReach - 1, x + reach); col++) Add(col, y);
            }
            void AddBlocks(Dictionary<ChunkCoord, JungleBlock> blocks, bool beforeClumps)
            {
                foreach ((ChunkCoord owner, JungleBlock block) in blocks) AddBlock(owner, block, beforeClumps);
            }
            void AddBlock(ChunkCoord owner, JungleBlock block, bool beforeClumps)
            {
                int top = _geometry.GetChunkStartY(owner);
                if (top < limit + (beforeClumps ? ClumpLimit : 0))
                {
                    int left = checked((int)_geometry.GetChunkStartX(owner));
                    foreach (int index in block.Modified)
                        Input((left + index / _geometry.Height, top + index % _geometry.Height), block.Tiles[index], beforeClumps);
                }
            }
        }
    }
}
