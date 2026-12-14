using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Carvers;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Cleanup;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Features;
using TerrariaInfiniteWorld.Core.Chunks.Passes.NoiseTerrain;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;
using TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;
using TerrariaInfiniteWorld.Core.Chunks.Passes.WorldInitialization;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal (int Count, int Limit, int Rock, int Ice, int Sand, int Lava, int Shroom) CaveCounts { get; set; }
    internal (int[] Colors, ushort Neon, ushort Tile, ushort Wall)? MossState { get; private set; }
    internal (bool Up, bool Down, bool Left, bool Right)? InitialMerge { get; private set; }
    internal BatchField RequireBatch(int version)
    {
        int index = version - ChunkGenerator.RegionalMarbleVersion;
        if ((uint)index >= (uint)_publishedLayers)
            throw new InvalidOperationException($"Terrain version {version} has not been published.");
        if (_batch[index] is not BatchField field)
            throw new InvalidOperationException($"Terrain version {version} has no structure state.");
        return field;
    }

    internal Point ShimmerOrigin => RequireBatch(ChunkGenerator.RegionalShimmerVersion).ShimmerCenter ?? Point.Empty;
    internal (Point ShimmerCenter, int LastSurface, int LavaLine, double LastRock) WallVarietyInput =>
        (RequireBatch(ChunkGenerator.RegionalShimmerVersion).ShimmerCenter!.Value, _lastSurface, _holeLavaLine, Rock[^1]);
    internal readonly List<(GlobalTilePosition Center, int Width)> OasisPositions = new();
    internal int InitialBastCount => RequireBatch(ChunkGenerator.RegionalBuriedChestsVersion).HouseBastStatues;
    internal IReadOnlyList<Rectangle> InitialCaveRooms => RequireBatch(ChunkGenerator.RegionalBuriedChestsVersion).Structures;
    internal int InitialJungleLootIndex => (_batch[ChunkGenerator.RegionalMicroBiomesVersion - ChunkGenerator.RegionalMarbleVersion] as BatchField)?.JungleLootIndex ?? RequireBatch(ChunkGenerator.RegionalJungleChestsPlacementVersion).JungleLootIndex;
    internal int InitialFurnishedIslandCount => RequireBatch(ChunkGenerator.RegionalFloatingIslandHousesVersion).SkyIslandHouseCount;
    internal IReadOnlyList<int> InitialOrePatches => RequireBatch(ChunkGenerator.RegionalSurfaceOreAndStoneVersion).OrePatches;
    internal GlobalTilePosition? SpawnCandidate { get; set; }
    internal int SpawnAttempts { get; set; }
    internal (int Count, int Limit)? GrassWallCount { get; set; }
    internal (int X, int Y)? RemainingLog { get; set; }
    internal (int X, int Y) InitialFallenLog => RemainingLog ?? RequireBatch(ChunkGenerator.RegionalPlaceFallenLogVersion).LateLog;
    internal LateDecorationCandidates? _decorationCandidates;
    private readonly HashSet<ChunkCoord> _indexedDecorationOwners = new();
    private int _publishedLayers;
    internal readonly PassLayer?[] _batch = new PassLayer[ChunkGenerator.GeneratorVersion - ChunkGenerator.RegionalMarbleVersion + 1];

    internal IEnumerable<Rectangle> StoneStructures
    {
        get
        {
            for (int i = 0; i <= ChunkGenerator.RegionalGraniteVersion - ChunkGenerator.RegionalMarbleVersion; i++)
                if (_batch[i] is BatchField field)
                    foreach (Rectangle area in field.Structures) yield return area;
        }
    }

    private LivingTreesPass.WallCandidates? _treeWalls;
    internal LivingTreesPass.WallCandidates TreeWalls => _treeWalls ??= new(Settings.Width, _worldSurface);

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
            bool needsFraming = version is ChunkGenerator.RegionalLakesVersion or ChunkGenerator.RegionalSpawnPointVersion
                or ChunkGenerator.RegionalLihzahrdAltarsVersion or ChunkGenerator.RegionalStalacVersion
                or ChunkGenerator.RegionalSunflowersVersion or ChunkGenerator.RegionalWebsAndHoneyVersion
                or ChunkGenerator.RegionalWeedsVersion or ChunkGenerator.RegionalGlowingMushroomsVersion
                or ChunkGenerator.RegionalJunglePlantsVersion or ChunkGenerator.RegionalVinesVersion
                or ChunkGenerator.RegionalFlowersVersion or ChunkGenerator.RegionalWallVarietyVersion
                or ChunkGenerator.RegionalGrassWallVersion or ChunkGenerator.RegionalGemsInIceBiomeVersion
                or ChunkGenerator.RegionalRandomGemsVersion or ChunkGenerator.RegionalMossGrassVersion;
            bool settlement = version is ChunkGenerator.RegionalSettleLiquidsVersion or ChunkGenerator.RegionalSettleLiquidsAgainVersion;
            bool underworld = version is ChunkGenerator.RegionalUnderworldVersion or ChunkGenerator.RegionalHellforgeVersion;
            layer = beeMaterials || needsFraming || settlement || underworld
                ? new BatchField(this, ctx, previous, version)
                : new PassLayer(this, ctx, previous, version);
        }
        return layer;
    }

    internal BatchField GenerationInput(ChunkGenContext ctx, int version)
    {
        int index = version - ChunkGenerator.RegionalMarbleVersion;
        BatchField? layer = (BatchField?)_batch[index];
        if (layer == null)
        {
            RegionalTileField previous;
            if (index == 0)
            {
                _desert ??= new DesertField(this, ctx);
                _islands ??= new IslandField(this, ctx, _desert);
                previous = _mushrooms ??= new MushroomField(this, ctx, _islands);
            }
            else previous = AdvanceLayers(ctx, (version - 1, default));
            layer = new BatchField(this, ctx, previous, version);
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
                case ChunkGenerator.RegionalWoodTreeWallsVersion:
                    feature = new(this, ctx, previous, batchVersion);
                    LivingTreesPass.GenerateWalls(feature);
                    break;
                case ChunkGenerator.RegionalAltarsVersion:
                    feature = new(this, ctx, previous, batchVersion);
                    AltarsPass.Generate(feature);
                    break;
                case ChunkGenerator.RegionalOasisVersion:
                    feature = new(this, ctx, previous, batchVersion);
                    OasisPass.Generate(feature);
                    break;
                case ChunkGenerator.RegionalHerbsVersion:
                    feature = new(this, ctx, previous, batchVersion);
                    HerbsPass.Generate(feature);
                    break;
                case ChunkGenerator.RegionalMushroomsVersion:
                    feature = new(this, ctx, previous, batchVersion);
                    MushroomsPass.Generate(feature);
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
        PassLayer layer;
        lock (_desertLock) layer = AdvanceLayers(ctx, (version, cancellationToken));
        layer.Project(ctx);
    }

    // 仅在 _desertLock 内构建下一阶段时推进；各阶段的 Changes 在发布后保持不变。
    private readonly Dictionary<ChunkCoord, (int Version, JungleBlock Block)> _batchInputs = new();
    internal Action<int, ChunkCoord>? BatchInputRead { get; set; }
    internal Action<int, ChunkCoord>? BatchInputRebuilt { get; set; }

    internal sealed partial class BatchField : PassLayer, IStalacContext, ILiquidSettlementContext, IUnderworldContext
    {
        internal Random? _preparedDirtRandom;
        internal Dictionary<ChunkCoord, (int Index, TileSnapshot Tile)[]>? _preparedDirtWalls;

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
            if (version is >= ChunkGenerator.RegionalJungleTreesVersion and <= ChunkGenerator.RegionalPilesVersion)
                PrepareLateDecoration(version);
            if (version == ChunkGenerator.RegionalWeedsVersion)
            {
                _region._latePassIndex = new LatePassIndex(_settings, _region._worldSurface, ctx.Chunk.GeneratorVersion);
                _region._finalPassIndex = new FinalPassIndex(_settings.Width, _settings.Height,
                    _settings.NoTraps || _settings.Anniversary || _settings.Drunk || _settings.NotTheBees || _settings.Good || _settings.Remix);
            }
        }

        internal void GenerateRemaining(ChunkGenContext ctx)
        {
            int version = _version;
            switch (version)
            {
                case ChunkGenerator.RegionalMarbleVersion: MarblePass.Generate(this); break;
                case ChunkGenerator.RegionalGraniteVersion: GranitePass.Generate(this); break;
                case ChunkGenerator.RegionalUnderworldVersion: UnderworldPass.Generate(this); break;
                case ChunkGenerator.RegionalCorruptionVersion: CorruptionPass.GenerateCorruption(this); break;
                case ChunkGenerator.RegionalLakesVersion: LakesPass.Generate(this); break;
                case ChunkGenerator.RegionalDungeonVersion: DungeonPass.Generate(this); break;
                case ChunkGenerator.RegionalBeachesVersion: BeachesPass.GenerateBeaches(this, ctx); break;
                case ChunkGenerator.RegionalOceanCavesVersion: OceanCavesPass.GenerateOceanCaves(this); break;
                case ChunkGenerator.RegionalShimmerVersion: ShimmerPass.Generate(this); break;
                case ChunkGenerator.RegionalCleanUpDirtVersion: CleanUpDirtPass.PublishDirtWallCleanup(this); break;
                case ChunkGenerator.RegionalPyramidsVersion: PyramidsPass.GeneratePyramids(this); break;
                case ChunkGenerator.RegionalLivingTreesVersion: LivingTreesPass.GenerateLivingTrees(this); break;
                case ChunkGenerator.RegionalJungleTempleVersion: JungleTemplePass.Generate(this); break;
                case ChunkGenerator.RegionalHivesVersion: HivesPass.GenerateHives(this); break;
                case ChunkGenerator.RegionalJungleChestsVersion: JungleChestsPass.Generate(this); break;
                case ChunkGenerator.RegionalSettleLiquidsVersion: SettleLiquidsPass.Generate(this, second: false); break;
                case ChunkGenerator.RegionalShellPilesVersion: ShellPilesPass.Generate(this); break;
                case ChunkGenerator.RegionalSmoothWorldVersion: SmoothWorldPass.Generate(this); break;
                case ChunkGenerator.RegionalIceVersion: IcePass.Generate(this); break;
                case ChunkGenerator.RegionalWallVarietyVersion: WallVarietyPass.Generate(this); break;
                case ChunkGenerator.RegionalLifeCrystalsVersion: LifeCrystalsPass.Generate(this); break;
                case ChunkGenerator.RegionalStatuesVersion: StatuesPass.Generate(this); break;
                case ChunkGenerator.RegionalBuriedChestsVersion: BuriedChestsPass.Generate(this); break;
                case ChunkGenerator.RegionalSurfaceChestsVersion: SurfaceChestsPass.GenerateSurfaceChests(this); break;
                case ChunkGenerator.RegionalJungleChestsPlacementVersion: JungleChestsPass.GenerateJungleChestsPlacement(this); break;
                case ChunkGenerator.RegionalWaterChestsVersion: WaterChestsPass.Generate(this); break;
                case ChunkGenerator.RegionalSpiderCavesVersion: SpiderCavesPass.Generate(this); break;
                case ChunkGenerator.RegionalGemCavesVersion: GemCavesPass.Generate(this); break;
                case ChunkGenerator.RegionalMossVersion: MossPass.Generate(this); break;
                case ChunkGenerator.RegionalTempleVersion: JungleTemplePass.GenerateTemple(this); break;
                case ChunkGenerator.RegionalCaveWallsVersion: CaveWallsPass.Generate(this); break;
                case ChunkGenerator.RegionalJungleTreesVersion: JungleTreesPass.Generate(this); break;
                case ChunkGenerator.RegionalFloatingIslandHousesVersion: FloatingIslandsPass.GenerateFloatingIslandHouses(this); break;
                case ChunkGenerator.RegionalQuickCleanupVersion: QuickCleanupPass.Generate(this); break;
                case ChunkGenerator.RegionalPotsVersion: PotsPass.Generate(this); break;
                case ChunkGenerator.RegionalHellforgeVersion: UnderworldPass.FurnishHellforges(this); break;
                case ChunkGenerator.RegionalSpreadingGrassVersion: SpreadingGrassPass.Generate(this); break;
                case ChunkGenerator.RegionalSurfaceOreAndStoneVersion: SurfaceOreAndStonePass.Generate(this); break;
                case ChunkGenerator.RegionalPlaceFallenLogVersion: PlaceFallenLogPass.Generate(this); break;
                case ChunkGenerator.RegionalTrapsVersion: TrapsPass.Generate(this); break;
                case ChunkGenerator.RegionalPilesVersion: PilesPass.Generate(this); break;
                case ChunkGenerator.RegionalSpawnPointVersion: SpawnPointPass.Generate(this); break;
                case ChunkGenerator.RegionalGrassWallVersion: GrassWallPass.Generate(this); break;
                case ChunkGenerator.RegionalGuideVersion: break; // NPC 仅在初始活动窗口投影完成后创建。
                case ChunkGenerator.RegionalSunflowersVersion: SunflowersPass.Generate(this); break;
                case ChunkGenerator.RegionalPlantingTreesVersion: PlantingTreesPass.GeneratePlantingTrees(this); break;
                case ChunkGenerator.RegionalDyePlantsVersion: DyePlantsPass.GenerateDyePlants(this); break;
                case ChunkGenerator.RegionalWebsAndHoneyVersion: WebsAndHoneyPass.Generate(this); break;
                case ChunkGenerator.RegionalWeedsVersion: WeedsPass.Generate(this); break;
                case ChunkGenerator.RegionalGlowingMushroomsVersion: GlowingMushroomsPass.Generate(this); break;
                case ChunkGenerator.RegionalJunglePlantsVersion: JunglePlantsPass.Generate(this); break;
                case ChunkGenerator.RegionalVinesVersion: VinesPass.Generate(this); break;
                case ChunkGenerator.RegionalFlowersVersion: FlowersPass.Generate(this); break;
                case ChunkGenerator.RegionalGemsInIceBiomeVersion: GemsInIceBiomePass.Generate(this); break;
                case ChunkGenerator.RegionalRandomGemsVersion: RandomGemsPass.Generate(this); break;
                case ChunkGenerator.RegionalMossGrassVersion: MossGrassPass.Generate(this); break;
                case ChunkGenerator.RegionalLarvaVersion: HivesPass.PlaceHiveLarvae(this); break;
                case ChunkGenerator.RegionalSettleLiquidsAgainVersion: SettleLiquidsPass.Generate(this, second: true); break;
                case ChunkGenerator.RegionalCactusPalmCoralVersion: CactusPalmCoralPass.GenerateCoastalPlants(this); break;
                case ChunkGenerator.RegionalTileCleanupVersion: TileCleanupPass.GenerateTileCleanup(this); break;
                case ChunkGenerator.RegionalLihzahrdAltarsVersion: JungleTemplePass.PlaceAltars(this); break;
                case ChunkGenerator.RegionalMicroBiomesVersion: MicroBiomesPass.Generate(this); break;
                case ChunkGenerator.RegionalWaterPlantsVersion: WaterPlantsPass.GenerateWaterPlants(this); break;
                case ChunkGenerator.RegionalStalacVersion: StalacPass.Generate(this); break;
                case ChunkGenerator.RegionalRemoveBrokenTrapsVersion: RemoveBrokenTrapsPass.RemoveBrokenTraps(this); break;
                case ChunkGenerator.RegionalFinalCleanupVersion: FinalCleanupPass.GenerateFinalCleanup(this); break;
                default: throw new ArgumentOutOfRangeException(nameof(version));
            }
            Publish();
        }
    }
}
