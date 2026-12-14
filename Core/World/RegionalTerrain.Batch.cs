using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Carvers;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Cleanup;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Features;
using TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal (int Count, int Limit, int Rock, int Ice, int Sand, int Lava, int Shroom) CaveCounts { get; private set; }
    internal (int[] Colors, ushort Neon, ushort Tile, ushort Wall)? MossState { get; private set; }
    internal (bool Up, bool Down, bool Left, bool Right)? InitialMerge { get; private set; }
    private BatchField RequireBatch(int version)
    {
        int index = version - ChunkGenerator.RegionalMarbleVersion;
        if ((uint)index >= (uint)_publishedLayers)
            throw new InvalidOperationException($"Terrain version {version} has not been published.");
        if (_batch[index] is not BatchField field)
            throw new InvalidOperationException($"Terrain version {version} has no structure state.");
        return field;
    }

    internal (Point ShimmerCenter, int LastSurface, int LavaLine, double LastRock) WallVarietyInput =>
        (RequireBatch(ChunkGenerator.RegionalShimmerVersion).ShimmerCenter!.Value, _lastSurface, _holeLavaLine, Rock[^1]);
    internal int InitialBastCount => RequireBatch(ChunkGenerator.RegionalBuriedChestsVersion).HouseBastStatues;
    internal IReadOnlyList<Rectangle> InitialCaveRooms => RequireBatch(ChunkGenerator.RegionalBuriedChestsVersion).Structures;
    internal int InitialJungleLootIndex => (_batch[ChunkGenerator.RegionalMicroBiomesVersion - ChunkGenerator.RegionalMarbleVersion] as BatchField)?.JungleLootIndex ?? RequireBatch(ChunkGenerator.RegionalJungleChestsPlacementVersion).JungleLootIndex;
    internal int InitialFurnishedIslandCount => RequireBatch(ChunkGenerator.RegionalFloatingIslandHousesVersion).SkyIslandHouseCount;
    internal IReadOnlyList<int> InitialOrePatches => RequireBatch(ChunkGenerator.RegionalSurfaceOreAndStoneVersion).OrePatches;
    internal (int X, int Y) InitialFallenLog => (_batch[ChunkGenerator.RegionalFlowersVersion - ChunkGenerator.RegionalMarbleVersion] as BatchField)?.RemainingLog ?? RequireBatch(ChunkGenerator.RegionalPlaceFallenLogVersion).LateLog;
    private LateDecorationCandidates? _decorationCandidates;
    private readonly HashSet<ChunkCoord> _indexedDecorationOwners = new();
    private int _publishedLayers;
    private readonly PassLayer?[] _batch = new PassLayer[ChunkGenerator.GeneratorVersion - ChunkGenerator.RegionalMarbleVersion + 1];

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

    // 直接执行的 Pass 只取自己的前态。跳过前序 Pass 的独立请求才需要补齐缺层。
    internal IRegionalPassContext FeatureInput(ChunkGenContext ctx, int version)
    {
        int index = version - ChunkGenerator.RegionalMarbleVersion;
        PassLayer? layer = _batch[index];
        if (layer == null)
        {
            PassLayer previous = AdvanceLayers(ctx, (version - 1, default));
            bool beeMaterials = Settings.NotTheBees && version is ChunkGenerator.RegionalIceVersion or ChunkGenerator.RegionalLifeCrystalsVersion;
            bool needsFraming = version is ChunkGenerator.RegionalWeedsVersion or ChunkGenerator.RegionalWallVarietyVersion
                or ChunkGenerator.RegionalGrassWallVersion or ChunkGenerator.RegionalGemsInIceBiomeVersion
                or ChunkGenerator.RegionalRandomGemsVersion or ChunkGenerator.RegionalMossGrassVersion;
            bool settlement = version is ChunkGenerator.RegionalSettleLiquidsVersion or ChunkGenerator.RegionalSettleLiquidsAgainVersion;
            layer = beeMaterials || needsFraming || settlement
                ? new BatchField(this, ctx, previous, version)
                : new PassLayer(this, ctx, previous, version);
        }
        return layer;
    }

    private PassLayer AdvanceLayers(ChunkGenContext ctx, (int Version, CancellationToken Cancellation) request)
    {
        (int version, CancellationToken cancellationToken) = request;
        cancellationToken.ThrowIfCancellationRequested();
        int target = version - ChunkGenerator.RegionalMarbleVersion;
        if (_publishedLayers <= target)
        {
            _desert ??= new DesertField(this, ctx);
            cancellationToken.ThrowIfCancellationRequested();
            _islands ??= new IslandField(this, ctx, _desert);
            cancellationToken.ThrowIfCancellationRequested();
            _mushrooms ??= new MushroomField(this, ctx, _islands);
        }
        while (_publishedLayers <= target)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int batchVersion = _publishedLayers + ChunkGenerator.RegionalMarbleVersion;
            RegionalTileField previous = _publishedLayers == 0 ? _mushrooms! : _batch[_publishedLayers - 1]!;
            // 独立请求若跳过了前序 Apply，只补齐它读取的前态。
            PassLayer? feature = null;
            switch (batchVersion)
            {
                case ChunkGenerator.RegionalShiniesVersion:
                case ChunkGenerator.RegionalSlushVersion:
                    PassLayer deferred = new(this, ctx, previous, batchVersion);
                    deferred.DeferOwners();
                    break;
                case ChunkGenerator.RegionalMountainCavesVersion:
                    feature = new(this, ctx, previous, batchVersion);
                    MountainCavesPass.Generate(feature);
                    break;
                case ChunkGenerator.RegionalDirtToMudVersion:
                    feature = new(this, ctx, previous, batchVersion);
                    DirtToMudPass.Generate(feature);
                    break;
                case ChunkGenerator.RegionalSiltVersion:
                    feature = new(this, ctx, previous, batchVersion);
                    SiltPass.Generate(feature);
                    break;
                case ChunkGenerator.RegionalWebsVersion:
                    feature = new(this, ctx, previous, batchVersion);
                    WebsPass.Generate(feature);
                    break;
                case ChunkGenerator.RegionalGemsVersion:
                    feature = new(this, ctx, previous, batchVersion);
                    GemsPass.Generate(feature);
                    break;
                case ChunkGenerator.RegionalGravitatingSandVersion:
                    feature = new(this, ctx, previous, batchVersion);
                    GravitatingSandPass.Generate(feature);
                    break;
                case ChunkGenerator.RegionalRemoveWaterFromSandVersion:
                    feature = new(this, ctx, previous, batchVersion);
                    RemoveWaterFromSandPass.Generate(feature);
                    break;
                case ChunkGenerator.RegionalWetJungleVersion:
                    feature = new(this, ctx, previous, batchVersion);
                    WetJunglePass.Generate(feature);
                    break;
                case ChunkGenerator.RegionalDirtRockWallRunnerVersion:
                    feature = new(this, ctx, previous, batchVersion);
                    DirtRockWallRunnerPass.Generate(feature);
                    break;
                case ChunkGenerator.RegionalWaterfallsVersion:
                    feature = new(this, ctx, previous, batchVersion);
                    WaterfallsPass.Generate(feature);
                    break;
                case ChunkGenerator.RegionalJungleMudWallsVersion:
                    feature = new(this, ctx, previous, batchVersion);
                    MudWallsInJunglePass.Generate(feature);
                    break;
                default:
                    BatchField field = new(this, ctx, previous, batchVersion);
                    field.GenerateRemaining(ctx);
                    break;
            }
            feature?.Publish();
            if (batchVersion == ChunkGenerator.RegionalDungeonVersion && DungeonState is { } dungeon)
                ctx.TerrainProfile.DungeonEntrances?.Publish(dungeon.Entrance);
        }
        return _batch[target]!;
    }

    internal void ApplyBatch(ChunkGenContext ctx, int version, CancellationToken cancellationToken = default)
    {
        ChunkCoord key = ctx.RegionOwner;
        (int Index, TileSnapshot Tile)[]? changes = null;
        PassLayer layer;
        lock (_desertLock)
        {
            layer = AdvanceLayers(ctx, (version, cancellationToken));
            if (version == ChunkGenerator.RegionalCleanUpDirtVersion) ((BatchField)layer).ApplyDirtWallCleanup(ctx, key);
            else changes = layer.Changes.GetValueOrDefault(key);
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
        layer.ProjectWater(ctx);
    }

    // 仅在 _desertLock 内构建下一阶段时推进；各阶段的 Changes 在发布后保持不变。
    private readonly Dictionary<ChunkCoord, (int Version, JungleBlock Block)> _batchInputs = new();
    internal Action<int, ChunkCoord>? BatchInputRead { get; set; }
    internal Action<int, ChunkCoord>? BatchInputRebuilt { get; set; }

    private sealed partial class BatchField : PassLayer, ILateGrowthContext, ILiquidSettlementContext
    {
        internal readonly List<Rectangle> Structures = new();

        internal BatchField(RegionalTerrain region, ChunkGenContext ctx, RegionalTileField previous, int version) : base(region, ctx, previous, version,
            version == ChunkGenerator.RegionalCleanUpDirtVersion && previous is BatchField shimmer ? shimmer._preparedDirtRandom : null)
        {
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
            if (version == ChunkGenerator.RegionalWeedsVersion)
            {
                _region._latePassIndex = new LatePassIndex(_settings, _region._worldSurface, ctx.Chunk.GeneratorVersion);
                _region._finalPassIndex = new FinalPassIndex(_settings.Width, _settings.Height,
                    _settings.NoTraps || _settings.Anniversary || _settings.Drunk || _settings.NotTheBees || _settings.Good || _settings.Remix);
            }
        }

        internal void GenerateRemaining(ChunkGenContext ctx, bool dungeonEntranceOnly = false)
        {
            int version = _version;
            switch (version)
            {
                case ChunkGenerator.RegionalMarbleVersion: GenerateStoneBiomes(true); break;
                case ChunkGenerator.RegionalGraniteVersion: GenerateStoneBiomes(false); break;
                case ChunkGenerator.RegionalUnderworldVersion: GenerateUnderworld(); break;
                case ChunkGenerator.RegionalCorruptionVersion: GenerateCorruption(); break;
                case ChunkGenerator.RegionalLakesVersion: GenerateLakes(); break;
                case ChunkGenerator.RegionalDungeonVersion:
                    GenerateDungeon(dungeonEntranceOnly);
                    if (dungeonEntranceOnly) return;
                    break;
                case ChunkGenerator.RegionalBeachesVersion: GenerateBeaches(ctx); break;
                case ChunkGenerator.RegionalOceanCavesVersion: GenerateOceanCaves(); break;
                case ChunkGenerator.RegionalShimmerVersion:
                    GenerateShimmer();
                    PrepareDirtWallCleanup();
                    break;
                case ChunkGenerator.RegionalCleanUpDirtVersion: PublishDirtWallCleanup(); break;
                case ChunkGenerator.RegionalPyramidsVersion: GeneratePyramids(); break;
                case ChunkGenerator.RegionalLivingTreesVersion: GenerateLivingTrees(); break;
                case ChunkGenerator.RegionalWoodTreeWallsVersion: GenerateWoodTreeWalls(); break;
                case ChunkGenerator.RegionalAltarsVersion: GenerateAltars(); break;
                case ChunkGenerator.RegionalJungleTempleVersion: GenerateJungleTemple(_region.PyramidDungeonX ?? throw new InvalidOperationException("Jungle Temple requires the dungeon routing X.")); break;
                case ChunkGenerator.RegionalHivesVersion: GenerateHives(); break;
                case ChunkGenerator.RegionalJungleChestsVersion: GenerateJungleChests(_settings.JungleHut); break;
                case ChunkGenerator.RegionalSettleLiquidsVersion: SettleLiquidsPass.Generate(this, second: false); break;
                case ChunkGenerator.RegionalOasisVersion: GenerateOasis(); break;
                case ChunkGenerator.RegionalShellPilesVersion: GenerateShellPiles(_region.RequireBatch(ChunkGenerator.RegionalBeachesVersion)); break;
                case ChunkGenerator.RegionalSmoothWorldVersion: GenerateSmoothWorld(CollectSmoothCandidates()); break;
                case ChunkGenerator.RegionalIceVersion: IcePass.Generate(this); break;
                case ChunkGenerator.RegionalWallVarietyVersion: WallVarietyPass.Generate(this); break;
                case ChunkGenerator.RegionalLifeCrystalsVersion: LifeCrystalsPass.Generate(this); break;
                case ChunkGenerator.RegionalStatuesVersion:
                    GenerateStatues(Array.ConvertAll(_settings.StatueTiles, value => new Point(value & 0xffff, value >> 16)), _settings.TrappedStatues.ToHashSet(), _region.DungeonState!.Value.CrackedType, _settings.StarGameMultiplier);
                    break;
                case ChunkGenerator.RegionalBuriedChestsVersion:
                    List<Rectangle> protectedAreas = new();
                    foreach (int source in new[] { ChunkGenerator.RegionalShimmerVersion, ChunkGenerator.RegionalHivesVersion, ChunkGenerator.RegionalJungleChestsVersion })
                        protectedAreas.AddRange(_region.RequireBatch(source).Structures);
                    ScatterBuriedChests(new CaveHouseInput(protectedAreas, _region.DesertState.Hive,
                        Array.ConvertAll(_settings.StatueTiles, value => new Point(value & 0xffff, value >> 16)),
                        _settings.TrappedStatues.ToHashSet(), _region.DungeonState!.Value.CrackedType, _settings.BastCount, _settings.BastLimit), _settings.StarGameMultiplier);
                    break;
                case ChunkGenerator.RegionalSurfaceChestsVersion: GenerateSurfaceChests(); break;
                case ChunkGenerator.RegionalJungleChestsPlacementVersion:
                    GenerateJungleChestPlacement(_region.RequireBatch(ChunkGenerator.RegionalJungleChestsVersion).JungleChestCenters, _settings.JungleItemCount);
                    break;
                case ChunkGenerator.RegionalWaterChestsVersion:
                    GenerateWaterChests(_region.RequireBatch(ChunkGenerator.RegionalOceanCavesVersion).OceanCaveTreasure);
                    break;
                case ChunkGenerator.RegionalSpiderCavesVersion: GenerateSpiderCaves(_region.DungeonState!.Value.CrackedType); break;
                case ChunkGenerator.RegionalGemCavesVersion: GenerateGemCaves(_region.DungeonState!.Value.CrackedType, _settings.StarGameMultiplier); break;
                case ChunkGenerator.RegionalMossVersion:
                    GenerateMoss(_region.RequireBatch(ChunkGenerator.RegionalShimmerVersion).ShimmerCenter!.Value, PreviousMossCells(), _region.DungeonState!.Value.CrackedType);
                    break;
                case ChunkGenerator.RegionalTempleVersion:
                    BatchField temple = _region.RequireBatch(ChunkGenerator.RegionalJungleTempleVersion);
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
                        Shimmer = _region.RequireBatch(ChunkGenerator.RegionalShimmerVersion).ShimmerCenter!.Value,
                        StarMultiplier = _settings.StarGameMultiplier
                    });
                    break;
                case ChunkGenerator.RegionalSpawnPointVersion: FindSpawnPoint(_settings.BeachBordersWidth); break;
                case ChunkGenerator.RegionalGrassWallVersion: GrassWallPass.Generate(this); break;
                case ChunkGenerator.RegionalGuideVersion: break; // NPC 仅在初始活动窗口投影完成后创建。
                case ChunkGenerator.RegionalSunflowersVersion: GenerateSunflowers(); break;
                case ChunkGenerator.RegionalPlantingTreesVersion: GeneratePlantingTrees(); break;
                case ChunkGenerator.RegionalHerbsVersion: GenerateHerbs(); break;
                case ChunkGenerator.RegionalDyePlantsVersion: GenerateDyePlants(); break;
                case ChunkGenerator.RegionalWebsAndHoneyVersion: GenerateWebsAndHoney(); break;
                case ChunkGenerator.RegionalWeedsVersion: WeedsPass.Generate(this); break;
                case ChunkGenerator.RegionalGlowingMushroomsVersion: GenerateMushroomsAndJunglePlants(); break;
                case ChunkGenerator.RegionalJunglePlantsVersion: GenerateJunglePlants(); break;
                case ChunkGenerator.RegionalVinesVersion: GenerateVines(); break;
                case ChunkGenerator.RegionalFlowersVersion: GenerateFlowers(); break;
                case ChunkGenerator.RegionalMushroomsVersion: GenerateMushrooms(); break;
                case ChunkGenerator.RegionalGemsInIceBiomeVersion: GemsInIceBiomePass.Generate(this); break;
                case ChunkGenerator.RegionalRandomGemsVersion: RandomGemsPass.Generate(this); break;
                case ChunkGenerator.RegionalMossGrassVersion: MossGrassPass.Generate(this); break;
                case ChunkGenerator.RegionalLarvaVersion: PlaceHiveLarvae(); break;
                case ChunkGenerator.RegionalSettleLiquidsAgainVersion: SettleLiquidsPass.Generate(this, second: true); break;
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
            Publish();
        }
    }
}
