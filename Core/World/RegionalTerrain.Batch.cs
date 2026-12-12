using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.Persistence;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal (int Count, int Limit, int Rock, int Ice, int Sand, int Lava, int Shroom) CaveCounts { get; private set; }
    internal (int[] Colors, ushort Neon, ushort Tile, ushort Wall)? MossState { get; private set; }
    internal (bool Up, bool Down, bool Left, bool Right)? InitialMerge { get; private set; }
    internal int InitialBastCount => _batch[ChunkGenerator.RegionalBuriedChestsVersion - ChunkGenerator.RegionalMarbleVersion]!.HouseBastStatues;
    internal IReadOnlyList<Rectangle> InitialCaveRooms => _batch[ChunkGenerator.RegionalBuriedChestsVersion - ChunkGenerator.RegionalMarbleVersion]!.Structures;
    internal int InitialJungleLootIndex => _batch[ChunkGenerator.RegionalMicroBiomesVersion - ChunkGenerator.RegionalMarbleVersion]?.JungleLootIndex ?? _batch[ChunkGenerator.RegionalJungleChestsPlacementVersion - ChunkGenerator.RegionalMarbleVersion]!.JungleLootIndex;
    internal int InitialFurnishedIslandCount => _batch[ChunkGenerator.RegionalFloatingIslandHousesVersion - ChunkGenerator.RegionalMarbleVersion]!.SkyIslandHouseCount;
    internal IReadOnlyList<int> InitialOrePatches => _batch[ChunkGenerator.RegionalSurfaceOreAndStoneVersion - ChunkGenerator.RegionalMarbleVersion]!.OrePatches;
    internal (int X, int Y) InitialFallenLog => _batch[ChunkGenerator.RegionalFlowersVersion - ChunkGenerator.RegionalMarbleVersion]?.RemainingLog ?? _batch[ChunkGenerator.RegionalPlaceFallenLogVersion - ChunkGenerator.RegionalMarbleVersion]!.LateLog;
    private LateDecorationCandidates? _decorationCandidates;
    private readonly HashSet<ChunkCoord> _indexedDecorationOwners = new();
    private readonly BatchField?[] _batch = new BatchField[ChunkGenerator.GeneratorVersion - ChunkGenerator.RegionalMarbleVersion + 1];

    internal IEnumerable<Rectangle> StoneStructures
    {
        get
        {
            for (int i = 0; i <= ChunkGenerator.RegionalGraniteVersion - ChunkGenerator.RegionalMarbleVersion; i++)
                if (_batch[i] is BatchField field)
                    foreach (Rectangle area in field.Structures) yield return area;
        }
    }

    internal IReadOnlyDictionary<ChunkCoord, (int Index, TileSnapshot Tile)[]> InitialGrassWallChanges =>
        _batch[ChunkGenerator.RegionalGrassWallVersion - ChunkGenerator.RegionalMarbleVersion]?.Changes ?? throw new InvalidOperationException("Missing grass wall layer.");

    internal void ApplyBatch(ChunkGenContext ctx, int version, CancellationToken cancellationToken = default)
    {
        int left = ChunkGeometry.FloorMod(ctx.ChunkStartX, Settings.Width);
        ChunkCoord key = ctx.Geometry.GetChunkCoord(left, ctx.ChunkStartY);
        BatchField field;
        (int Index, TileSnapshot Tile)[]? changes = null;
        List<(int X, int Y, int Order)>? queue = null;
        lock (_desertLock)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _desert ??= new DesertField(this, ctx);
            cancellationToken.ThrowIfCancellationRequested();
            _islands ??= new IslandField(this, ctx, _desert);
            cancellationToken.ThrowIfCancellationRequested();
            _mushrooms ??= new MushroomField(this, ctx, _islands);
            RegionalTileField previous = _mushrooms;
            int target = version - ChunkGenerator.RegionalMarbleVersion;
            for (int index = 0; index <= target; index++)
            {
                if (_batch[index] == null)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    int batchVersion = index + ChunkGenerator.RegionalMarbleVersion;
                    _batch[index] = new BatchField(this, ctx, previous, batchVersion);
                    if (batchVersion == ChunkGenerator.RegionalDungeonVersion && DungeonState is { } dungeon)
                        ctx.TerrainProfile.DungeonEntrances?.Publish(dungeon.Entrance);
                }
                previous = _batch[index]!;
            }
            field = _batch[target]!;
            if (version == ChunkGenerator.RegionalCleanUpDirtVersion) field.ApplyDirtWallCleanup(ctx, key);
            else changes = field.ReadChanges(key);
            field.Water.TryGetValue(key, out queue);
        }
        if (changes != null)
        {
            foreach ((int index, TileSnapshot tile) in changes)
            {
                int x = index / ctx.Geometry.Height, y = index % ctx.Geometry.Height;
                ctx.Chunk.SetTileWithoutDirty(x, y, tile);
                if (version <= ChunkGenerator.RegionalGraniteVersion)
                {
                    if (tile.TileType == 367 || tile.WallType == 178) ctx.BiomeMap[x,y] = BiomeType.Marble;
                    else if (tile.TileType == 368 || tile.WallType == 180) ctx.BiomeMap[x,y] = BiomeType.Granite;
                }
            }
        }
        if (queue != null)
        {
            foreach ((int x, int y, int order) in queue)
            {
                long global = ctx.GlobalX(x - left);
                if (order < ActiveLiquidLimit) ctx.Chunk.Liquids.Add(new StoredLiquid { GlobalX = global, Y = y, InitialWaveOrder = order });
                else ctx.Chunk.LiquidBuffers.Add(new StoredLiquidBuffer { GlobalX = global, Y = y, InitialWaveOrder = order });
            }
        }
    }

    // 仅在 _desertLock 内构建下一阶段时推进；各阶段的 Changes 在发布后保持不变。
    private readonly Dictionary<ChunkCoord, BatchInputHistory> _batchInputs = new();
    internal Action<int, ChunkCoord>? BatchInputRead { get; set; }

    private sealed class BatchInputHistory
    {
        internal int NextVersion = ChunkGenerator.RegionalMarbleVersion;
        internal readonly List<(int Version, (int Index, TileSnapshot Tile)[] Edits)> Layers = new();
    }

    private sealed partial class BatchField : RegionalTileField
    {
        internal readonly Dictionary<ChunkCoord, (int Index, TileSnapshot Tile)[]> Changes = new();

        internal IEnumerable<KeyValuePair<ChunkCoord, (int Index, TileSnapshot Tile)[]>> OrderedChanges
        {
            get
            {
                if (_oreOwners == null) return Changes;
                foreach (ChunkCoord owner in _oreOwners) ReadChanges(owner);
                return _oreOwners.Where(Changes.ContainsKey).Select(owner => KeyValuePair.Create(owner, Changes[owner]));
            }
        }

        internal (int Index, TileSnapshot Tile)[]? ReadChanges(ChunkCoord owner, JungleBlock? input = null)
        {
            bool borrowed = false;
            if (_oreWrites != null && _oreWrites.Remove(owner, out List<(int X, int Y, ushort Material)>? writes))
            {
                if (input != null)
                {
                    // 调用方已重放到本 Pass 的入口；首读观察仍发生在矿石写入之前。
                    _region.BatchInputRead?.Invoke(_version, new ChunkCoord(checked(_firstChunk + owner.X), owner.Y));
                    ObserveOwnerInput(owner, input);
                    _blocks[checked((int)(owner.X * _rows + owner.Y))] = input;
                    borrowed = true;
                }
                foreach ((int x, int y, ushort ore) in writes) WriteOreOrWeb((x, y), ore);
                if (FinishOwnerEdits(owner) is { } edits)
                {
                    Changes.Add(owner, edits);
                    if (_region._decorationCandidates is { } candidates)
                    {
                        long left = _geometry.GetChunkStartX(new ChunkCoord(checked(_firstChunk + owner.X), owner.Y));
                        int top = _geometry.GetChunkStartY(owner);
                        foreach ((int index, TileSnapshot tile) in edits)
                            candidates.Observe(checked(left + index / _geometry.Height), top + index % _geometry.Height, tile);
                    }
                }
                if (_oreWrites.Count == 0)
                {
                    _oreWrites = null;
                    _blocks = Array.Empty<JungleBlock?>();
                }
            }
            (int Index, TileSnapshot Tile)[]? result = Changes.GetValueOrDefault(owner);
            if (borrowed && input != null)
            {
                // 发布已保存本 Pass 的稀疏改动，consumer 只继承图格，不继承写入归属。
                input.Dirty.SetAll(false);
                input.Modified.Clear();
            }
            else if (input != null && result != null)
            {
                foreach ((int index, TileSnapshot tile) in result) input.Tiles[index] = tile;
            }
            return result;
        }

        internal readonly List<Rectangle> Structures = new();
        private readonly int _version;

        internal BatchField(RegionalTerrain region, ChunkGenContext ctx, RegionalTileField previous, int version, bool dungeonEntranceOnly = false) : base(region, ctx, previous,
            version >= ChunkGenerator.RegionalVinesVersion && version == ctx.Chunk.GeneratorVersion ? new FinalGenerationRandom(region._regionSeed) :
            version == ChunkGenerator.RegionalCleanUpDirtVersion && previous is BatchField shimmer ? shimmer._preparedDirtRandom : null)
        {
            _previous = previous;
            LiquidCount = previous.LiquidCount;
            _version = version;
            if (_random is FinalGenerationRandom exitRandom) region._exitRandom = exitRandom;
            if (ctx.Chunk.GeneratorVersion >= ChunkGenerator.RegionalJungleTreesVersion && version <= ChunkGenerator.RegionalSpreadingGrassVersion)
                _region._decorationCandidates ??= new LateDecorationCandidates(_settings, ChunkGeometry.FloorDiv(ctx.ChunkStartX, _settings.Width), _region._worldSurface, _region._holeSurfaceHigh);
            if (version >= ChunkGenerator.RegionalVinesVersion)
            {
                _latePassSolid = (bool[])_settings.ResetSolidity.Clone();
                _latePassSolid[484] = _latePassSolid[659] = false;
                for (int earlier = ChunkGenerator.RegionalJungleChestsVersion; earlier < version; earlier++)
                    foreach ((ushort type, bool solid) in _region.SolidityChanges(earlier)) _latePassSolid[type] = solid;
                if (version == ChunkGenerator.RegionalLarvaVersion) _latePassSolid[229] = true;
                if (version == ChunkGenerator.RegionalSettleLiquidsAgainVersion && _settings.Good) _latePassSolid[56] = true;
            }
            if (_settings.NotTheBees && version is ChunkGenerator.RegionalSettleLiquidsVersion or ChunkGenerator.RegionalIceVersion or ChunkGenerator.RegionalLifeCrystalsVersion or ChunkGenerator.RegionalSettleLiquidsAgainVersion)
                ApplyBeeMaterials();
            if (version >= ChunkGenerator.RegionalGemCavesVersion && version <= ChunkGenerator.RegionalCaveWallsVersion)
                (_caveCount, _caveLimit, _caveRock, _caveIce, _caveSand, _caveLava, _caveShroom) = _region.CaveCounts;
            if (version == ChunkGenerator.RegionalWeedsVersion && ctx.Chunk.GeneratorVersion >= ChunkGenerator.RegionalVinesVersion)
            {
                _region._latePassIndex = new LatePassIndex(_settings, _region._worldSurface, ctx.Chunk.GeneratorVersion);
                if (ctx.Chunk.GeneratorVersion >= ChunkGenerator.RegionalWaterPlantsVersion) _region._finalPassIndex = new FinalPassIndex(_settings.Width, _settings.Height,
                    _settings.NoTraps || _settings.Anniversary || _settings.Drunk || _settings.NotTheBees || _settings.Good || _settings.Remix);
            }
            switch (version)
            {
                case ChunkGenerator.RegionalMarbleVersion: GenerateStoneBiomes(true); break;
                case ChunkGenerator.RegionalGraniteVersion: GenerateStoneBiomes(false); break;
                case ChunkGenerator.RegionalDirtToMudVersion: GenerateDirtToMud(); break;
                case ChunkGenerator.RegionalSiltVersion: GenerateSilt(); break;
                case ChunkGenerator.RegionalShiniesVersion: GenerateShinies(); break;
                case ChunkGenerator.RegionalWebsVersion: GenerateWebs(); break;
                case ChunkGenerator.RegionalUnderworldVersion: GenerateUnderworld(); break;
                case ChunkGenerator.RegionalCorruptionVersion: GenerateCorruption(); break;
                case ChunkGenerator.RegionalLakesVersion: GenerateLakes(); break;
                case ChunkGenerator.RegionalDungeonVersion:
                    GenerateDungeon(dungeonEntranceOnly);
                    if (dungeonEntranceOnly) return;
                    break;
                case ChunkGenerator.RegionalSlushVersion: GenerateSlush(); break;
                case ChunkGenerator.RegionalMountainCavesVersion: GenerateMountainCaves(); break;
                case ChunkGenerator.RegionalBeachesVersion: GenerateBeaches(ctx); break;
                case ChunkGenerator.RegionalGemsVersion: GenerateGems(); break;
                case ChunkGenerator.RegionalGravitatingSandVersion: GenerateGravitatingSand(); break;
                case ChunkGenerator.RegionalOceanCavesVersion: GenerateOceanCaves(); break;
                case ChunkGenerator.RegionalShimmerVersion:
                    GenerateShimmer();
                    if (ctx.Chunk.GeneratorVersion >= ChunkGenerator.RegionalCleanUpDirtVersion) PrepareDirtWallCleanup();
                    break;
                case ChunkGenerator.RegionalCleanUpDirtVersion: PublishDirtWallCleanup(); break;
                case ChunkGenerator.RegionalPyramidsVersion: GeneratePyramids(); break;
                case ChunkGenerator.RegionalDirtRockWallRunnerVersion: GenerateDirtRockWallRunner(); break;
                case ChunkGenerator.RegionalLivingTreesVersion: GenerateLivingTrees(); break;
                case ChunkGenerator.RegionalWoodTreeWallsVersion: GenerateWoodTreeWalls(); break;
                case ChunkGenerator.RegionalAltarsVersion: GenerateAltars(); break;
                case ChunkGenerator.RegionalWetJungleVersion: GenerateWetJungle(); break;
                case ChunkGenerator.RegionalJungleTempleVersion: GenerateJungleTemple(_region.PyramidDungeonX ?? throw new InvalidOperationException("Jungle Temple requires the dungeon routing X.")); break;
                case ChunkGenerator.RegionalHivesVersion: GenerateHives(); break;
                case ChunkGenerator.RegionalJungleChestsVersion: GenerateJungleChests(_settings.JungleHut); break;
                case ChunkGenerator.RegionalSettleLiquidsVersion: GenerateSettleLiquids(_settings.ReducedMaxLiquids, _settings.WorldGenActive && _settings.GeneratingWorld); break;
                case ChunkGenerator.RegionalRemoveWaterFromSandVersion: GenerateRemoveWaterFromSand(); break;
                case ChunkGenerator.RegionalOasisVersion: GenerateOasis(); break;
                case ChunkGenerator.RegionalShellPilesVersion: GenerateShellPiles(_region._batch[ChunkGenerator.RegionalBeachesVersion - ChunkGenerator.RegionalMarbleVersion]!); break;
                case ChunkGenerator.RegionalSmoothWorldVersion: GenerateSmoothWorld(CollectSmoothCandidates()); break;
                case ChunkGenerator.RegionalWaterfallsVersion: GenerateWaterfalls(CurrentWetCells(), _region.DungeonState!.Value.CrackedType); break;
                case ChunkGenerator.RegionalIceVersion: GenerateIce(CurrentWetCells()); break;
                case ChunkGenerator.RegionalWallVarietyVersion: GenerateWallVariety(_region._batch[ChunkGenerator.RegionalShimmerVersion - ChunkGenerator.RegionalMarbleVersion]!.ShimmerCenter!.Value, _region.DungeonState!.Value.CrackedType); break;
                case ChunkGenerator.RegionalLifeCrystalsVersion: GenerateLifeCrystals(_region.DungeonState!.Value.CrackedType, _settings.StarGameMultiplier); break;
                case ChunkGenerator.RegionalStatuesVersion:
                    GenerateStatues(Array.ConvertAll(_settings.StatueTiles, value => new Point(value & 0xffff, value >> 16)), _settings.TrappedStatues.ToHashSet(), _region.DungeonState!.Value.CrackedType, _settings.StarGameMultiplier);
                    break;
                case ChunkGenerator.RegionalBuriedChestsVersion:
                    List<Rectangle> protectedAreas = new();
                    foreach (int source in new[] { ChunkGenerator.RegionalShimmerVersion, ChunkGenerator.RegionalHivesVersion, ChunkGenerator.RegionalJungleChestsVersion })
                        protectedAreas.AddRange(_region._batch[source - ChunkGenerator.RegionalMarbleVersion]!.Structures);
                    ScatterBuriedChests(new CaveHouseInput(protectedAreas, _region.DesertState.Hive,
                        Array.ConvertAll(_settings.StatueTiles, value => new Point(value & 0xffff, value >> 16)),
                        _settings.TrappedStatues.ToHashSet(), _region.DungeonState!.Value.CrackedType, _settings.BastCount, _settings.BastLimit), _settings.StarGameMultiplier);
                    break;
                case ChunkGenerator.RegionalSurfaceChestsVersion: GenerateSurfaceChests(); break;
                case ChunkGenerator.RegionalJungleChestsPlacementVersion:
                    GenerateJungleChestPlacement(_region._batch[ChunkGenerator.RegionalJungleChestsVersion - ChunkGenerator.RegionalMarbleVersion]!.JungleChestCenters, _settings.JungleItemCount);
                    break;
                case ChunkGenerator.RegionalWaterChestsVersion:
                    GenerateWaterChests(_region._batch[ChunkGenerator.RegionalOceanCavesVersion - ChunkGenerator.RegionalMarbleVersion]!.OceanCaveTreasure);
                    break;
                case ChunkGenerator.RegionalSpiderCavesVersion: GenerateSpiderCaves(_region.DungeonState!.Value.CrackedType); break;
                case ChunkGenerator.RegionalGemCavesVersion: GenerateGemCaves(_region.DungeonState!.Value.CrackedType, _settings.StarGameMultiplier); break;
                case ChunkGenerator.RegionalMossVersion:
                    GenerateMoss(_region._batch[ChunkGenerator.RegionalShimmerVersion - ChunkGenerator.RegionalMarbleVersion]!.ShimmerCenter!.Value, PreviousMossCells(), _region.DungeonState!.Value.CrackedType);
                    break;
                case ChunkGenerator.RegionalTempleVersion:
                    BatchField temple = _region._batch[ChunkGenerator.RegionalJungleTempleVersion - ChunkGenerator.RegionalMarbleVersion]!;
                    FurnishTemple(temple.TempleBounds, temple.TempleRooms);
                    break;
                case ChunkGenerator.RegionalCaveWallsVersion: GenerateCaveWalls(_region.DungeonState!.Value.CrackedType); break;
                case >= ChunkGenerator.RegionalJungleTreesVersion and <= ChunkGenerator.RegionalPilesVersion:
                    int boundary = 70 + version - ChunkGenerator.RegionalJungleTreesVersion;
                    IRegionalDecorationRules rules = _settings.DecorationRules;
                    bool[] solids = (bool[])_settings.ResetSolidity.Clone();
                    solids[484] = false;
                    for (int earlier = ChunkGenerator.RegionalJungleChestsVersion; earlier < version; earlier++)
                        foreach ((ushort type, bool solid) in _region.SolidityChanges(earlier)) solids[type] = solid;
                    LateDecorationCandidates candidates = _region._decorationCandidates!;
                    GenerateLateDecoration(boundary, new LateDecorationInputs
                    {
                        CrimsonTiles = rules.CrimsonTiles,
                        CorruptTiles = rules.CorruptTiles,
                        ResetFrame = rules.ResetFrame,
                        Grass = rules.Grass,
                        Clouds = rules.Clouds,
                        Sand = rules.Sand,
                        BasicChest = rules.BasicChest,
                        Paintings = rules.Paintings,
                        Clearable = rules.Clearable,
                        Moss = rules.Moss,
                        Solid = solids, Candidates = boundary is 70 or 72 or 75 ? candidates.Ordered(boundary) : Array.Empty<Point>(),
                        Exposed = candidates.ExposedSurface(), Islands = _region._islands!.Islands.Select(item => (new Point(ChunkGeometry.FloorMod(item.Origin.OriginX, _settings.Width), item.Origin.OriginY), item.Origin.IslandStyle, item.Origin.IsSkyLake)).ToArray(),
                        HouseCount = 0, Low = _region._decorationSurfaceLow, High = _region._holeSurfaceHigh, Surface = _region.Surface[^1], RockLow = _region._decorationRockLow,
                        JungleMin = _settings.JungleMinX, JungleMax = _settings.JungleMaxX, Copper = _settings.Copper, Iron = _settings.Iron,
                        OreCapacity = _settings.OrePatchCapacity, LavaLine = _region._holeLavaLine, CrackedBrick = _region.DungeonState!.Value.CrackedType,
                        Shimmer = _region._batch[ChunkGenerator.RegionalShimmerVersion - ChunkGenerator.RegionalMarbleVersion]!.ShimmerCenter!.Value,
                        StarMultiplier = _settings.StarGameMultiplier
                    });
                    break;
                case ChunkGenerator.RegionalSpawnPointVersion: FindSpawnPoint(_settings.BeachBordersWidth); break;
                case ChunkGenerator.RegionalGrassWallVersion: GenerateGrassWall(_region.CaveCounts.Count); break;
                case ChunkGenerator.RegionalGuideVersion: break; // NPC 仅在初始活动窗口投影完成后创建。
                case ChunkGenerator.RegionalSunflowersVersion: GenerateSunflowers(); break;
                case ChunkGenerator.RegionalPlantingTreesVersion: GeneratePlantingTrees(); break;
                case ChunkGenerator.RegionalHerbsVersion: GenerateHerbs(); break;
                case ChunkGenerator.RegionalDyePlantsVersion: GenerateDyePlants(); break;
                case ChunkGenerator.RegionalWebsAndHoneyVersion: GenerateWebsAndHoney(); break;
                case ChunkGenerator.RegionalWeedsVersion: GenerateWeeds(_settings.Halloween); break;
                case ChunkGenerator.RegionalGlowingMushroomsVersion: GenerateMushroomsAndJunglePlants(); break;
                case ChunkGenerator.RegionalJunglePlantsVersion: GenerateJunglePlants(); break;
                case ChunkGenerator.RegionalVinesVersion: GenerateVines(); break;
                case ChunkGenerator.RegionalFlowersVersion: GenerateFlowers(); break;
                case ChunkGenerator.RegionalMushroomsVersion: GenerateMushrooms(); break;
                case ChunkGenerator.RegionalGemsInIceBiomeVersion: GenerateIceGems(); break;
                case ChunkGenerator.RegionalRandomGemsVersion: GenerateRandomGems(); break;
                case ChunkGenerator.RegionalMossGrassVersion: GenerateMossGrass(); break;
                case ChunkGenerator.RegionalJungleMudWallsVersion: GenerateJungleMudWalls(); break;
                case ChunkGenerator.RegionalLarvaVersion: GenerateLarva(); break;
                case ChunkGenerator.RegionalSettleLiquidsAgainVersion: GenerateSettleLiquids(_settings.ReducedMaxLiquids, _settings.WorldGenActive && _settings.GeneratingWorld); break;
                case ChunkGenerator.RegionalCactusPalmCoralVersion: GenerateCoastalPlants(); break;
                case ChunkGenerator.RegionalTileCleanupVersion: GenerateTileCleanup(); break;
                case ChunkGenerator.RegionalLihzahrdAltarsVersion: GenerateLihzahrdAltars(); break;
                case ChunkGenerator.RegionalMicroBiomesVersion: GenerateMicroBiomes(); break;
                case ChunkGenerator.RegionalWaterPlantsVersion: GenerateWaterPlants(); break;
                case ChunkGenerator.RegionalStalacVersion: GenerateStalac(); break;
                case ChunkGenerator.RegionalRemoveBrokenTrapsVersion: RemoveBrokenTraps(); break;
                case ChunkGenerator.RegionalFinalCleanupVersion: GenerateFinalCleanup(); break;
                default: throw new ArgumentOutOfRangeException(nameof(version));
            }
            if (version >= ChunkGenerator.RegionalSpiderCavesVersion && version <= ChunkGenerator.RegionalCaveWallsVersion)
                _region.CaveCounts = (_caveCount, _caveLimit, _caveRock, _caveIce, _caveSand, _caveLava, _caveShroom);
            if (version == ChunkGenerator.RegionalMossVersion && (!_settings.NotTheBees || _settings.Remix))
                _region.MossState = (_mossPalette, _neonMoss, _mossTile, _mossWall);
            if ((version is >= ChunkGenerator.RegionalBuriedChestsVersion and <= ChunkGenerator.RegionalPilesVersion || version >= ChunkGenerator.RegionalVinesVersion) && LastMaterialMerge is Edge merged)
                _region.InitialMerge = ((merged & Edge.Up) != 0, (merged & Edge.Down) != 0, (merged & Edge.Left) != 0, (merged & Edge.Right) != 0);
            if (_oreWrites == null) FinishEdits(Changes.Add);
            if (_region._latePassIndex is { } latePass)
                foreach ((ChunkCoord owner, (int Index, TileSnapshot Tile)[] edits) in Changes)
                {
                    long left = _geometry.GetChunkStartX(new ChunkCoord(checked(_firstChunk + owner.X), owner.Y));
                    int top = _geometry.GetChunkStartY(owner);
                    foreach ((int index, TileSnapshot tile) in edits) ObserveLatePass(latePass, checked(left + index / _geometry.Height), top + index % _geometry.Height, tile);
                }
            if (_region._decorationCandidates is { } candidatesAfter && version < ChunkGenerator.RegionalSpreadingGrassVersion)
                foreach ((ChunkCoord owner, (int Index, TileSnapshot Tile)[] edits) in Changes)
                {
                    long left = _geometry.GetChunkStartX(new ChunkCoord(checked(_firstChunk + owner.X), owner.Y));
                    int top = _geometry.GetChunkStartY(owner);
                    foreach ((int index, TileSnapshot tile) in edits) candidatesAfter.Observe(checked(left + index / _geometry.Height), top + index % _geometry.Height, tile);
                }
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
                long left = _geometry.GetChunkStartX(new ChunkCoord(checked(_firstChunk + key.X), key.Y));
                int top = _geometry.GetChunkStartY(key);
                for (int index = 0; index < block.Tiles.Length; index++)
                    candidates.Observe(checked(left + index / _geometry.Height), top + index % _geometry.Height, block.Tiles[index]);
            }
            // Weeds 已按母本读取每列，各 owner 首次物化时建立后续候选，无需再读一次前缀。
            if (_region._latePassIndex is { } latePass && latePass.Owners.Add(key))
            {
                long left = _geometry.GetChunkStartX(new ChunkCoord(checked(_firstChunk + key.X), key.Y));
                int top = _geometry.GetChunkStartY(key);
                for (int index = 0; index < block.Tiles.Length; index++)
                    ObserveLatePass(latePass, checked(left + index / _geometry.Height), top + index % _geometry.Height, block.Tiles[index]);
            }
        }

        // 在 _desertLock 内读取目标版本的入口。历史游标只前进，回读不登记装饰候选。
        internal JungleBlock ReadOwnerInputBefore(ChunkCoord key, int version)
        {
            if (version < ChunkGenerator.RegionalMarbleVersion || version > _version)
                throw new ArgumentOutOfRangeException(nameof(version));
            _region.BatchInputRead?.Invoke(version, new ChunkCoord(checked(_firstChunk + key.X), key.Y));
            if (!_region._batchInputs.TryGetValue(key, out BatchInputHistory? history))
            {
                history = new BatchInputHistory();
                _region._batchInputs.Add(key, history);
            }
            JungleBlock block = base.LoadInput(key);
            // 先补齐已发布的完整前缀，再把同一块借给尚未物化的 owner。
            foreach ((int layerVersion, (int Index, TileSnapshot Tile)[] edits) in history.Layers)
            {
                if (layerVersion >= version) break;
                foreach ((int index, TileSnapshot tile) in edits) block.Tiles[index] = tile;
            }
            while (history.NextVersion < version)
            {
                BatchField prior = _region._batch[history.NextVersion - ChunkGenerator.RegionalMarbleVersion]!;
                if (prior.ReadChanges(key, block) is { } changes)
                    history.Layers.Add((history.NextVersion, changes));
                if (history.NextVersion == ChunkGenerator.RegionalCorruptionVersion && _region._evilSurface.TryGetValue(key, out (int Index, TileSnapshot Tile)[]? surface))
                {
                    history.Layers.Add((history.NextVersion, surface));
                    foreach ((int index, TileSnapshot tile) in surface) block.Tiles[index] = tile;
                }
                history.NextVersion++;
            }
            return block;
        }
    }
}
