using System;
using System.Collections.Generic;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Features;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;
using TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;
using TerrariaInfiniteWorld.Core.Persistence;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    // 只有雪区边缘的泥格需要借邻块。读取的是 Dungeon 结束时的植被，不依赖邻块的生成顺序。
    internal ushort ReadSlushBorder(ChunkGenContext ctx, (int X, int Y) point)
    {
        lock (_desertLock)
        {
            PassLayer layer = AdvanceLayers(ctx, (ChunkGenerator.RegionalSlushVersion, default));
            ChunkCoord key = ctx.Geometry.GetChunkCoord(point.X, point.Y);
            if (!_slushBorders.TryGetValue(key, out ushort[]? border))
            {
                JungleBlock block = layer.ReadOwnerInputBefore(key, ChunkGenerator.RegionalSlushVersion);
                border = SlushPass.CaptureBorder(block.Tiles, ctx.Geometry);
                _slushBorders.Add(key, border);
                if (_publishedLayers < _batch.Length) _batchInputs.TryAdd(key, (ChunkGenerator.RegionalDungeonVersion, block));
            }
            return border[ctx.Geometry.GetLocalX(point.X) * ctx.Geometry.Height + ctx.Geometry.GetLocalY(point.Y)];
        }
    }

    private readonly Dictionary<ChunkCoord, ushort[]> _slushBorders = new();

    // 只保存当层的稀疏改动。跨层交接的是同一块前态，不能在已发布的层继续写入。
    internal partial class PassLayer : RegionalTileField, IRegionalPassContext
    {
        RegionalTerrain IRegionalPassContext.Region => _region;
        Random IRegionalPassContext.Random => _random;
        long IRegionalPassContext.RegionOriginX => _geometry.GetChunkStartX(new ChunkCoord(_firstChunk, 0));
        ChunkGeometry IRegionalPassContext.Geometry => _geometry;

        internal readonly int _version;
        protected readonly bool _isFinalLayer;

        internal PassLayer(RegionalTerrain region, ChunkGenContext ctx, RegionalTileField previous, int version,
            Random? preparedRandom = null) : base(region, ctx, previous,
            version >= ChunkGenerator.RegionalVinesVersion && version == ctx.Chunk.GeneratorVersion
                ? new FinalGenerationRandom(region._regionSeed) : preparedRandom)
        {
            _previous = previous;
            LiquidCount = previous.LiquidCount;
            _version = version;
            _isFinalLayer = version == ctx.Chunk.GeneratorVersion;
            if (_random is FinalGenerationRandom exitRandom) region._exitRandom = exitRandom;
            if (version <= ChunkGenerator.RegionalSpreadingGrassVersion)
                _region._decorationCandidates ??= new LateDecorationCandidates(_settings, _region._worldSurface, _region._holeSurfaceHigh);
        }

        public bool TryGetEdit((int X, int Y) point, out TileSnapshot tile)
        {
            (int colSlot, int colCell) = _columnIndex[point.X];
            (int rowSlot, int rowCell) = _rowIndex[point.Y];
            JungleBlock? block = _blocks[colSlot + rowSlot];
            int index = colCell + rowCell;
            bool edited = block != null && block.Dirty[index];
            tile = edited ? block!.Tiles[index] : default;
            return edited;
        }

        public ReadOnlySpan<TileSnapshot> ReadStoneColumn(int x, int y, int count)
        {
            (int colSlot, int colCell) = _columnIndex[x];
            (int rowSlot, int rowCell) = _rowIndex[y];
            JungleBlock block = _blocks[colSlot + rowSlot] ??= LoadInput(_geometry.GetChunkCoord(x, y));
            return block.Tiles.AsSpan(colCell + rowCell, Math.Min(count, _geometry.Height - rowCell));
        }

        internal void Project(ChunkGenContext ctx)
        {
            if (_version == ChunkGenerator.RegionalCleanUpDirtVersion)
                CleanUpDirtPass.ApplyDirtWallCleanup((BatchField)this, ctx, ctx.RegionOwner);
            else foreach ((int index, TileSnapshot tile) in ChangesFor(ctx.RegionOwner))
            {
                int x = index / ctx.Geometry.Height, y = index % ctx.Geometry.Height;
                ctx.Chunk.SetTileWithoutDirty(x, y, tile);
                if (_version > ChunkGenerator.RegionalGraniteVersion) continue;
                if (tile.TileType == 367 || tile.WallType == 178) ctx.BiomeMap[x, y] = BiomeType.Marble;
                else if (tile.TileType == 368 || tile.WallType == 180) ctx.BiomeMap[x, y] = BiomeType.Granite;
            }
            ProjectWater(ctx);
        }

        public void ProjectWater(ChunkGenContext ctx)
        {
            if (Water.TryGetValue(ctx.RegionOwner, out List<(int X, int Y, int Order)>? queue))
            {
                int left = ctx.RegionStartX;
                foreach ((int x, int y, int order) in queue)
                {
                    long global = ctx.GlobalX(x - left);
                    if (order < ActiveLiquidLimit) ctx.Chunk.Liquids.Add(new StoredLiquid { GlobalX = global, Y = y, InitialWaveOrder = order });
                    else ctx.Chunk.LiquidBuffers.Add(new StoredLiquidBuffer { GlobalX = global, Y = y, InitialWaveOrder = order });
                }
            }
        }

        private HashSet<ChunkCoord>? _pendingOwners;

        internal void DeferOwners()
        {
            _pendingOwners = new HashSet<ChunkCoord>();
            if (_version == ChunkGenerator.RegionalShiniesVersion) _pendingOwners.UnionWith(_region.Ores.Value.Owners);
            else
            {
                RegionalSnow snow = _region.Snow;
                for (int y = snow.Top; y < snow.Bottom; y++)
                {
                    (int first, int end) = snow.Row(y);
                    for (int x = Math.Max(0, first); x < Math.Min(end, _settings.Width); x += _geometry.Width - _geometry.GetLocalX(x))
                        _pendingOwners.Add(_geometry.GetChunkCoord(x, y));
                }
            }
            _region._batch[_region._publishedLayers] = this;
            _region._publishedLayers++;
            Published = true;
        }

        internal void CompleteOwners()
        {
            if (_pendingOwners is { Count: > 0 })
            {
                ChunkCoord[] remaining = new ChunkCoord[_pendingOwners.Count];
                _pendingOwners.CopyTo(remaining);
                foreach (ChunkCoord key in remaining) MaterializeOwner(key, null);
            }
        }

        internal void MaterializeOwner(ChunkCoord owner, JungleBlock? input)
        {
            if (_pendingOwners != null && _pendingOwners.Remove(owner))
            {
                if (input != null)
                {
                    _region.BatchInputRead?.Invoke(_version, new ChunkCoord(checked(_firstChunk + owner.X), owner.Y));
                    ObserveOwnerInput(owner, input);
                    _blocks[checked((int)(owner.X * _rows + owner.Y))] = input;
                }
                if (_version == ChunkGenerator.RegionalShiniesVersion) ShiniesPass.ApplyOwner(this, owner);
                else SlushPass.ApplyOwner(this, owner);
                if (FinishOwnerEdits(owner) is { } edits)
                {
                    Changes.Add(owner, edits);
                    int left = checked((int)_geometry.GetChunkStartX(owner)), top = _geometry.GetChunkStartY(owner);
                    foreach ((int index, TileSnapshot tile) in edits)
                        _region._decorationCandidates!.Observe(left + index / _geometry.Height, top + index % _geometry.Height, tile);
                }
                if (input != null)
                {
                    input.Dirty.SetAll(false);
                    input.Modified.Clear();
                }
                if (_pendingOwners.Count == 0) _blocks = Array.Empty<JungleBlock?>();
            }
        }

        public bool Published { get; private set; }
        public ReadOnlySpan<(int Index, TileSnapshot Tile)> ChangesFor(ChunkCoord owner) => Changes.GetValueOrDefault(owner);

        public void Publish()
        {
            int indexInRegion = _version - ChunkGenerator.RegionalMarbleVersion;
            if (Published || _region._publishedLayers != indexInRegion)
                throw new InvalidOperationException($"Cannot publish terrain layer {_version} out of order.");
            if ((_version is >= ChunkGenerator.RegionalBuriedChestsVersion and <= ChunkGenerator.RegionalPilesVersion || _version >= ChunkGenerator.RegionalVinesVersion) && LastMaterialMerge is Edge merged)
                _region.InitialMerge = ((merged & Edge.Up) != 0, (merged & Edge.Down) != 0, (merged & Edge.Left) != 0, (merged & Edge.Right) != 0);
            if (this is BatchField cave && _version >= ChunkGenerator.RegionalSpiderCavesVersion && _version <= ChunkGenerator.RegionalCaveWallsVersion)
                _region.CaveCounts = (cave._caveCount, cave._caveLimit, cave._caveRock, cave._caveIce, cave._caveSand, cave._caveLava, cave._caveShroom);
            if (this is BatchField moss && _version == ChunkGenerator.RegionalMossVersion && (!_settings.NotTheBees || _settings.Remix))
                _region.MossState = (moss._mossPalette, moss._neonMoss, moss._mossTile, moss._mossWall);
            FinishEdits(_version);
            if (_version == ChunkGenerator.RegionalIceVersion) _region._settledWetColumns = null;
            if (_isFinalLayer)
            {
                _region._batchInputs.Clear();
                _region._preUnderworldLiquidRows = null;
            }
            if (_region._latePassIndex is { } latePass)
                foreach ((ChunkCoord owner, (int Index, TileSnapshot Tile)[] edits) in Changes)
                {
                    long left = _geometry.GetChunkStartX(new ChunkCoord(checked(_firstChunk + owner.X), owner.Y));
                    int top = _geometry.GetChunkStartY(owner);
                    foreach ((int index, TileSnapshot tile) in edits) ObserveLatePass(latePass, checked(left + index / _geometry.Height), top + index % _geometry.Height, tile);
                }
            LivingTreesPass.WallCandidates? treeWalls = _version is ChunkGenerator.RegionalDungeonVersion or ChunkGenerator.RegionalLivingTreesVersion
                ? _region.TreeWalls : null;
            if (_version == ChunkGenerator.RegionalWoodTreeWallsVersion) _region._treeWalls = null;
            if (_region._decorationCandidates is { } candidatesAfter && _version < ChunkGenerator.RegionalSpreadingGrassVersion)
                foreach ((ChunkCoord owner, (int Index, TileSnapshot Tile)[] edits) in Changes)
                {
                    int left = checked((int)_geometry.GetChunkStartX(owner));
                    int top = _geometry.GetChunkStartY(owner);
                    foreach ((int index, TileSnapshot tile) in edits)
                    {
                        int x = left + index / _geometry.Height, y = top + index % _geometry.Height;
                        candidatesAfter.Observe(x, y, tile);
                        if (treeWalls != null && tile.TileType == TileID.LivingWood) treeWalls.Observe(x, y);
                    }
                }
            _region._batch[indexInRegion] = this;
            _region._publishedLayers++;
            Published = true;
        }

        protected override JungleBlock LoadInput(ChunkCoord key)
        {
            JungleBlock block = ReadOwnerInputBefore(key, _version);
            ObserveOwnerInput(key, block);
            return block;
        }

        private void ObserveOwnerInput(ChunkCoord key, JungleBlock block)
        {
            if (_region._decorationCandidates is { } candidates && _version <= ChunkGenerator.RegionalSpreadingGrassVersion && _region._indexedDecorationOwners.Add(key))
            {
                int left = checked((int)_geometry.GetChunkStartX(key));
                int top = _geometry.GetChunkStartY(key);
                int index = 0;
                for (int x = left; x < left + _geometry.Width; x++)
                    for (int y = top; y < top + _geometry.Height; y++)
                        candidates.Observe(x, y, block.Tiles[index++]);
            }
            // Weeds 已按母本读取每列，各 owner 首次物化时建立后续候选，无需再读一次前缀。
            if (_region._latePassIndex is { } latePass && latePass.Owners.Add(key))
            {
                long left = _geometry.GetChunkStartX(new ChunkCoord(checked(_firstChunk + key.X), key.Y));
                int top = _geometry.GetChunkStartY(key);
                int index = 0;
                for (int dx = 0; dx < _geometry.Width; dx++)
                {
                    long globalX = checked(left + dx);
                    for (int y = top; y < top + _geometry.Height; y++)
                        ObserveLatePass(latePass, globalX, y, block.Tiles[index++]);
                }
            }
        }

        // 回读旧版本时保持较新的缓存不变，避免重新登记候选。
        internal JungleBlock ReadOwnerInputBefore(ChunkCoord key, int version)
        {
            if (version < ChunkGenerator.RegionalMarbleVersion || version > _version)
                throw new ArgumentOutOfRangeException(nameof(version));
            _region.BatchInputRead?.Invoke(version, new ChunkCoord(checked(_firstChunk + key.X), key.Y));
            JungleBlock block;
            int next = ChunkGenerator.RegionalMarbleVersion;
            if (_region._batchInputs.TryGetValue(key, out (int Version, JungleBlock Block) cached) && cached.Version < version)
            {
                // 独占借出已完成的块。上一层已写入其中，不能再次重放它的 Changes。
                _region._batchInputs.Remove(key);
                block = cached.Block;
                next = cached.Version + 1;
                if (block.Modified.Count != 0)
                {
                    block.Dirty.SetAll(false);
                    block.Modified.Clear();
                }
            }
            else
            {
                _region.BatchInputRebuilt?.Invoke(version, new ChunkCoord(checked(_firstChunk + key.X), key.Y));
                block = base.LoadInput(key);
            }
            // 首读、跳层和回读只补缺失的版本。
            for (int priorVersion = next; priorVersion < version; priorVersion++)
            {
                PassLayer prior = _region._batch[priorVersion - ChunkGenerator.RegionalMarbleVersion]!;
                if (prior._pendingOwners?.Contains(key) == true)
                {
                    prior.MaterializeOwner(key, block);
                    continue;
                }
                if (prior.Changes.TryGetValue(key, out (int Index, TileSnapshot Tile)[]? edits))
                    foreach ((int index, TileSnapshot tile) in edits) block.Tiles[index] = tile;
                if (priorVersion != ChunkGenerator.RegionalCorruptionVersion || !_region._evilSurface.TryGetValue(key, out (int Index, TileSnapshot Tile)[]? surface)) continue;
                foreach ((int index, TileSnapshot tile) in surface) block.Tiles[index] = tile;
            }
            return block;
        }
    }
}
