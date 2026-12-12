using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Biomes;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Carvers;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Cleanup;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Features;
using TerrariaInfiniteWorld.Core.Chunks.Passes.NoiseTerrain;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;
using TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;
using TerrariaInfiniteWorld.Core.Chunks.Passes.WorldInitialization;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

/// <summary>
/// 初始世界和远区使用同一条区块管线。默认版本按母本顺序注册从 Reset 到 Final Cleanup 的107项。
/// </summary>
public sealed class ChunkGenerator : IChunkGenerator
{
	private readonly int _seed;
	private readonly int _maxTilesY;
	private readonly double _worldSurfaceBase;
	private readonly double _rockLayerBase;
	private readonly int _waterLine;
	private readonly int _lavaLine;
	private readonly ChunkGenPipeline _pipeline;
	internal Action<string>? InitialPassStarting { set => _pipeline.InitialPassStarting = value; }
	private readonly BiomeStream _biomeStream;
	private readonly TerrainProfile _terrainProfile;
	private readonly BiomeBlender _biomeBlender;
	private readonly StructureOriginRegistry _originRegistry;
	private readonly SemaphoreSlim _dungeonRecoveryGate = new(1, 1);

	/// <summary>生成器版本号。算法变更时递增，用于校验部分生成的区块能否继续推进。</summary>
	public const int LegacyVersion = 6;
	public const int NoiseTerrainVersion = 7;
	public const int VanillaTileWritesVersion = 8;
	public const int DirectSamplingVersion = 9;
	public const int RegionalTerrainVersion = 10;
	public const int RegionalSandPatchesVersion = 11;
	public const int RegionalTunnelsVersion = 12;
	public const int RegionalMountCavesVersion = 13;
	public const int RegionalDirtWallBackgroundsVersion = 14;
	public const int RegionalRocksInDirtVersion = 15;
	public const int RegionalDirtInRocksVersion = 16;
	public const int RegionalClayVersion = 17;
	public const int RegionalSmallHolesVersion = 18;
	public const int RegionalDirtLayerCavesVersion = 19;
	public const int RegionalRockLayerCavesVersion = 20;
	public const int RegionalSurfaceCavesVersion = 21;
	public const int RegionalWavyCavesVersion = 22;
	public const int FramedWavyCavesVersion = 23;
	public const int RegionalSnowVersion = 24;
	public const int RegionalGrassVersion = 25;
	public const int RegionalJungleVersion = 26;
	public const int RegionalMudGrassVersion = 27;
	public const int RegionalBeeMudGrassVersion = 28;
	public const int RegionalFullDesertVersion = 29;
	public const int RegionalFloatingIslandsVersion = 30;
	public const int RegionalMushroomVersion = 31;
	public const int RegionalMarbleVersion = 32;
	public const int RegionalGraniteVersion = 33;
	public const int RegionalDirtToMudVersion = 34;
	public const int RegionalSiltVersion = 35;
	public const int RegionalShiniesVersion = 36;
	public const int RegionalWebsVersion = 37;
	public const int RegionalUnderworldVersion = 38;
	public const int RegionalCorruptionVersion = 39;
	public const int RegionalLakesVersion = 40;
	public const int RegionalDungeonVersion = 41;
	public const int RegionalSlushVersion = 42;
	public const int RegionalMountainCavesVersion = 43;
	public const int RegionalBeachesVersion = 44;
	public const int RegionalGemsVersion = 45;
	public const int RegionalGravitatingSandVersion = 46;
	public const int RegionalOceanCavesVersion = 47;
	public const int RegionalShimmerVersion = 48;
	public const int RegionalCleanUpDirtVersion = 49;
	public const int RegionalPyramidsVersion = 50;
	public const int RegionalDirtRockWallRunnerVersion = 51;
	public const int RegionalLivingTreesVersion = 52;
	public const int RegionalWoodTreeWallsVersion = 53;
	public const int RegionalAltarsVersion = 54;
	public const int RegionalWetJungleVersion = 55;
	public const int RegionalJungleTempleVersion = 56;
	public const int RegionalHivesVersion = 57;
	public const int RegionalJungleChestsVersion = 58;
	public const int RegionalSettleLiquidsVersion = 59;
	public const int RegionalRemoveWaterFromSandVersion = 60;
	public const int RegionalOasisVersion = 61;
	public const int RegionalShellPilesVersion = 62;
	public const int RegionalSmoothWorldVersion = 63;
	public const int RegionalWaterfallsVersion = 64;
	public const int RegionalIceVersion = 65;
	public const int RegionalWallVarietyVersion = 66;
	public const int RegionalLifeCrystalsVersion = 67;
	public const int RegionalStatuesVersion = 68;
	public const int RegionalBuriedChestsVersion = 69;
	public const int RegionalSurfaceChestsVersion = 70;
	public const int RegionalJungleChestsPlacementVersion = 71;
	public const int RegionalWaterChestsVersion = 72;
	public const int RegionalSpiderCavesVersion = 73;
	public const int RegionalGemCavesVersion = 74;
	public const int RegionalMossVersion = 75;
	public const int RegionalTempleVersion = 76;
	public const int RegionalCaveWallsVersion = 77;
	public const int RegionalJungleTreesVersion = 78;
	public const int RegionalFloatingIslandHousesVersion = 79;
	public const int RegionalQuickCleanupVersion = 80;
	public const int RegionalPotsVersion = 81;
	public const int RegionalHellforgeVersion = 82;
	public const int RegionalSpreadingGrassVersion = 83;
	public const int RegionalSurfaceOreAndStoneVersion = 84;
	public const int RegionalPlaceFallenLogVersion = 85;
	public const int RegionalTrapsVersion = 86;
	public const int RegionalPilesVersion = 87;
	public const int RegionalSpawnPointVersion = 88;
	public const int RegionalGrassWallVersion = 89;
	public const int RegionalGuideVersion = 90;
	public const int RegionalSunflowersVersion = 91;
	public const int RegionalPlantingTreesVersion = 92;
	public const int RegionalHerbsVersion = 93;
	public const int RegionalDyePlantsVersion = 94;
	public const int RegionalWebsAndHoneyVersion = 95;
	public const int RegionalWeedsVersion = 96;
	public const int RegionalGlowingMushroomsVersion = 97;
	public const int RegionalJunglePlantsVersion = 98;
	public const int RegionalVinesVersion = 99;
	public const int RegionalFlowersVersion = 100;
	public const int RegionalMushroomsVersion = 101;
	public const int RegionalGemsInIceBiomeVersion = 102;
	public const int RegionalRandomGemsVersion = 103;
	public const int RegionalMossGrassVersion = 104;
	public const int RegionalJungleMudWallsVersion = 105;
	public const int RegionalLarvaVersion = 106;
	public const int RegionalSettleLiquidsAgainVersion = 107;
	public const int RegionalCactusPalmCoralVersion = 108;
	public const int RegionalTileCleanupVersion = 109;
	public const int RegionalLihzahrdAltarsVersion = 110;
	public const int RegionalMicroBiomesVersion = 111;
	public const int RegionalWaterPlantsVersion = 112;
	public const int RegionalStalacVersion = 113;
	public const int RegionalRemoveBrokenTrapsVersion = 114;
	public const int RegionalFinalCleanupVersion = 115;
	public const int GeneratorVersion = RegionalFinalCleanupVersion;
	// 开发版新世界的默认边界单独固定，历史存档沿用已保存的生成版本。
	public const int DefaultWorldVersion = RegionalFinalCleanupVersion;
	internal IEnumerable<Rectangle> InitialStoneStructures => _terrainProfile.RegionAt(0L).StoneStructures;
	internal Point[] InitialMushrooms => _terrainProfile.RegionAt(0L).MushroomCenters;
	public int ActiveVersion { get; }
	internal (Rectangle Underground, Rectangle Hive, Rectangle Bounds, Rectangle Structure, bool Skip) InitialDesert => _terrainProfile.RegionAt(0L).DesertState;
	internal RegionalTerrain InitialRegion => _terrainProfile.RegionAt(0L);
	public DungeonEntranceIndex? DungeonEntrances => _terrainProfile.DungeonEntrances;
	internal WorldDepthLevels? PublishedLevels => _terrainProfile.PublishedLevels;
	internal OceanEdges? InitialOceanEdges => _terrainProfile.InitialOceanEdges;
	internal int InitialJungleExit => _terrainProfile.RegionAt(0L).JungleExit;

	public ChunkGenerator(int seed, int surfaceY, int rockY, int generatorVersion = DirectSamplingVersion)
		: this(new WorldGenSettings(seed, surfaceY, rockY, surfaceY * 3 + 100, generatorVersion: generatorVersion))
	{
	}

	/// <summary>
	/// 使用 WorldGenSettings 构造，集中注入生成参数。
	/// </summary>
	public ChunkGenerator(WorldGenSettings settings)
	{
		if (settings.GeneratorVersion != GeneratorVersion)
			throw new ArgumentOutOfRangeException(nameof(settings), "Unsupported terrain generator version.");
		if (settings.Regions == null)
			throw new ArgumentException("Regional generators require world creation region settings.", nameof(settings));
		ActiveVersion = settings.GeneratorVersion;
		_seed = settings.Seed;
		_maxTilesY = settings.MaxTilesY;
		_worldSurfaceBase = settings.WorldSurface;
		_rockLayerBase = settings.RockLayer;
		_waterLine = settings.WaterLine;
		_lavaLine = settings.LavaLine;

		BiomeRegistry.RegisterVanillaBiomes();

		_biomeStream = new BiomeStream(settings.Seed, settings.Crimson);

		_terrainProfile = new TerrainProfile(settings.Seed, _maxTilesY, _biomeStream)
		{
			Regions = settings.Regions,
			DungeonEntrances = settings.DungeonEntrances
		};

		if (settings.Regions is { ColumnMode: TerrainColumnMode.Continuous } regionSettings)
		{
			WorldDepthLevels? levels = regionSettings.PublishedLevels;
			if (levels == null)
			{
				RegionalTerrain initial = _terrainProfile.RegionAt(0L);
				(int surface, int rock) = initial.WorldLayers;
				levels = new WorldDepthLevels(surface, rock, initial.TerrainPassLayers.Water, initial.TerrainPassLayers.Lava);
			}
			_terrainProfile.PublishedLevels = levels;
			(_worldSurfaceBase, _rockLayerBase, _waterLine, _lavaLine) = (levels.Surface, levels.Rock, levels.Water, levels.Lava);
		}
		_biomeStream.SnowTerrain = _terrainProfile;
		_biomeBlender = new BiomeBlender(_biomeStream);

		_originRegistry = new StructureOriginRegistry();

		_pipeline = BuildPipeline();
	}

	/// <summary>后台恢复已有远区的真实入口。调用方按需请求缺失区域，并在卸载世界时取消。</summary>
	public async Task<GlobalTilePosition?> RecoverDungeonEntranceAsync(long globalX, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		GlobalTilePosition? result = null;
		DungeonEntranceIndex? entrances = DungeonEntrances;
		if (entrances != null && entrances.TryGet(globalX, out GlobalTilePosition published))
			result = published;
		else if (entrances != null && _terrainProfile.Regions != null)
		{
			await _dungeonRecoveryGate.WaitAsync(cancellationToken).ConfigureAwait(false);
			try
			{
				if (entrances.TryGet(globalX, out published))
					result = published;
				else
				{
					GlobalTilePosition entrance = await Task.Run(() => ReplayDungeonEntrance(globalX, cancellationToken), cancellationToken).ConfigureAwait(false);
					cancellationToken.ThrowIfCancellationRequested();
					result = entrances.Publish(entrance);
				}
			}
			finally
			{
				_dungeonRecoveryGate.Release();
			}
		}
		return result;
	}

	private GlobalTilePosition ReplayDungeonEntrance(long globalX, CancellationToken cancellationToken)
	{
		// 回放只读世界创建参数，使用独立的区域、地形和结构缓存。
		TerrainRegionSettings settings = _terrainProfile.Regions!;
		ChunkGeometry geometry = new();
		ChunkCoord coord = geometry.GetChunkCoord(globalX, 0);
		ChunkData scratch = new(coord, geometry.Width, geometry.Height) { GeneratorVersion = ActiveVersion };
		BiomeStream biomes = new(_seed, settings.Crimson, directSampling: true);
		TerrainProfile profile = new(_seed, _maxTilesY, biomes) { Regions = settings, PublishedLevels = PublishedLevels };
		ChunkGenContext ctx = new(coord, geometry, scratch, _seed, biomes, _maxTilesY, _worldSurfaceBase,
			_rockLayerBase, _waterLine, _lavaLine, profile, new BiomeBlender(biomes), new StructureOriginRegistry());
		return profile.RegionAt(ctx.ChunkStartX).ReplayDungeonEntrance(ctx, cancellationToken);
	}

	public ChunkData Generate(ChunkCoord coord, ChunkGeometry geometry)
	{
		return GenerateUpToStage(coord, geometry, ChunkGenerationStage.Complete);
	}

	/// <summary>
	/// 生成 Chunk 到指定阶段。如果 Chunk 已达到或超过该阶段，直接返回。
	/// 支持从已有 ChunkData 继续生成（断点恢复）。
	/// </summary>
	public ChunkData GenerateUpToStage(ChunkCoord coord, ChunkGeometry geometry,
		ChunkGenerationStage targetStage, ChunkData? existingChunk = null)
	{
		ChunkData chunk = existingChunk ?? new ChunkData(coord, geometry.Width, geometry.Height);

		// 版本不匹配时强制重生成
		if (chunk.Generated) return chunk;

		if (existingChunk != null && chunk.GeneratorVersion != ActiveVersion && chunk.GenerationStage != ChunkGenerationStage.Uninitialized)
			throw new InvalidOperationException("Cannot resume a partial chunk from a different generator version.");

		if (chunk.GeneratorVersion != ActiveVersion)
		{
			chunk.GenerationStage = ChunkGenerationStage.Uninitialized;
			chunk.GeneratorVersion = ActiveVersion;
		}

		if (ChunkGenerationStages.IsOrAfter(chunk.GenerationStage, targetStage))
		{
			return chunk;
		}

		ChunkGenContext ctx = new(coord, geometry, chunk, _seed, _biomeStream,
			_maxTilesY, _worldSurfaceBase, _rockLayerBase, _waterLine, _lavaLine,
			_terrainProfile, _biomeBlender, _originRegistry);

		// 设置默认地表后处理修正器
		// 默认为空，其他 Mod 可通过 ctx.SurfaceModifier 注入自定义修正
		ctx.SurfaceModifier = null;

		// 执行从当前阶段到目标阶段之间的所有 Pass
		_pipeline.ExecuteUpToCategory(ctx, chunk.GenerationStage, targetStage);

		// 更新阶段标记
		chunk.GenerationStage = targetStage;
		chunk.GeneratorVersion = ActiveVersion;

		if (targetStage == ChunkGenerationStage.Complete)
		{
			chunk.Generated = true;
		}

		chunk.Dirty = true;
		return chunk;
	}

	/// <summary>
	/// 按世界生成版本构建管线，完整版本只注册母本的 107 个步骤。
	/// </summary>
	private ChunkGenPipeline BuildPipeline()
	{
		ChunkGenPipeline pipeline = new();

		// === 阶段1: 初始化 + 地形 ===
		pipeline.AddPass(new TerrainPass());

		// === 阶段2: 沙漠/沙滩 ===
		pipeline.AddPass(new DunesPass());
		pipeline.AddPass(new OceanSandPass());
		pipeline.AddPass(new SandPatchesPass());
		pipeline.AddPass(new TunnelsPass());
		pipeline.AddPass(new MountCavesPass());

		// === 阶段3: 洞穴 ===
		pipeline.AddPass(new DirtWallBackgroundsPass());
		pipeline.AddPass(new RocksInDirtPass());
		pipeline.AddPass(new DirtInRocksPass());
		pipeline.AddPass(new ClayPass());
		pipeline.AddPass(new SmallHolesPass(true));
		pipeline.AddPass(new DirtLayerCavesPass(true));
		pipeline.AddPass(new RockLayerCavesPass(true));
		pipeline.AddPass(new SurfaceCavesPass(true));
		pipeline.AddPass(new WavyCavesPass());

		// === 阶段4: 群系 ===
		pipeline.AddPass(new IceBiomePass(true));
		pipeline.AddPass(new GrassPass(true));
		pipeline.AddPass(new JunglePass(true));
		pipeline.AddPass(new MudCavesToGrassPass(true));
		pipeline.AddPass(new FullDesertPass(true));
		pipeline.AddPass(new FloatingIslandsPass(true));
		pipeline.AddPass(new MushroomPatchesPass(true));
		pipeline.AddPass(new MarblePass(true));
		pipeline.AddPass(new GranitePass(true));

		// === 阶段5: 材质替换 ===
		pipeline.AddPass(new DirtToMudPass(true));
		pipeline.AddPass(new SiltPass(true));

		// === 阶段6: 矿石 ===
		pipeline.AddPass(new ShiniesPass(true));

		// === 阶段7: 蛛网/地狱 ===
		pipeline.AddPass(new WebsPass(true));
		pipeline.AddPass(new UnderworldPass(RegionalUnderworldVersion));

		// === 阶段8: 邪恶群系 ===
		pipeline.AddPass(new CorruptionPass(true));

		// === 阶段9: 湖泊/地牢 ===
		pipeline.AddPass(new LakesPass(true));
		pipeline.AddPass(new DungeonPass(true));

		// === 阶段10: 后续群系修饰 ===
		pipeline.AddPass(new SlushPass(true));
		pipeline.AddPass(new MountainCavesPass(true));
		pipeline.AddPass(new BeachesPass(true));
		pipeline.AddPass(new GemsPass(true));
		pipeline.AddPass(new GravitatingSandPass(true));
		pipeline.AddPass(new OceanCavesPass(true));
		pipeline.AddPass(new ShimmerPass(RegionalShimmerVersion));
		pipeline.AddPass(new CleanUpDirtPass(RegionalCleanUpDirtVersion));

		// === 阶段11: 特殊结构 ===
		pipeline.AddPass(new PyramidsPass(RegionalPyramidsVersion));
		pipeline.AddPass(new DirtRockWallRunnerPass(RegionalDirtRockWallRunnerVersion));
		pipeline.AddPass(new LivingTreesPass(RegionalLivingTreesVersion));
		pipeline.AddPass(new LivingTreesPass(RegionalWoodTreeWallsVersion, woodTreeWalls: true));
		pipeline.AddPass(new AltarsPass(RegionalAltarsVersion));
		pipeline.AddPass(new WetJunglePass(RegionalWetJungleVersion));
		pipeline.AddPass(new JungleTemplePass(RegionalJungleTempleVersion));
		pipeline.AddPass(new HivesPass(RegionalHivesVersion));
		pipeline.AddPass(new JungleChestsPass(RegionalJungleChestsVersion));

		// === 阶段12: 液体结算 ===
		pipeline.AddPass(new SettleLiquidsPass(RegionalSettleLiquidsVersion));
		pipeline.AddPass(new RemoveWaterFromSandPass(RegionalRemoveWaterFromSandVersion));
		pipeline.AddPass(new OasisPass(RegionalOasisVersion));
		pipeline.AddPass(new ShellPilesPass(RegionalShellPilesVersion));
		pipeline.AddPass(new SmoothWorldPass(RegionalSmoothWorldVersion));
		pipeline.AddPass(new WaterfallsPass(RegionalWaterfallsVersion));

		// === 阶段13: 冰/墙/水晶 ===
		pipeline.AddPass(new IcePass(RegionalIceVersion));
		pipeline.AddPass(new WallVarietyPass(RegionalWallVarietyVersion));
		pipeline.AddPass(new LifeCrystalsPass(RegionalLifeCrystalsVersion));
		pipeline.AddPass(new StatuesPass(RegionalStatuesVersion));

		// === 阶段14: 宝箱 ===
		pipeline.AddPass(new BuriedChestsPass(RegionalBuriedChestsVersion));
		pipeline.AddPass(new SurfaceChestsPass(RegionalSurfaceChestsVersion));
		pipeline.AddPass(new JungleChestsPass(RegionalJungleChestsPlacementVersion));
		pipeline.AddPass(new WaterChestsPass(RegionalWaterChestsVersion));

		// === 阶段15: 特殊洞穴 ===
		pipeline.AddPass(new SpiderCavesPass(RegionalSpiderCavesVersion));
		pipeline.AddPass(new GemCavesPass(RegionalGemCavesVersion));
		pipeline.AddPass(new MossPass(RegionalMossVersion));

		// === 阶段16: 墙壁/树 ===
		pipeline.AddPass(new JungleTemplePass(JungleTemplePass.Observation.Furnishing, RegionalTempleVersion));
		pipeline.AddPass(new CaveWallsPass(RegionalCaveWallsVersion));
		pipeline.AddPass(new JungleTreesPass(RegionalJungleTreesVersion));
		pipeline.AddPass(new FloatingIslandsPass(regional: true, houseBoundary: true));
		pipeline.AddPass(new QuickCleanupPass(RegionalQuickCleanupVersion));

		// === 阶段17: 罐子/熔炉/草 ===
		pipeline.AddPass(new PotsPass(RegionalPotsVersion));
		pipeline.AddPass(new UnderworldPass(RegionalHellforgeVersion));
		pipeline.AddPass(new SpreadingGrassPass(RegionalSpreadingGrassVersion));
		pipeline.AddPass(new SurfaceOreAndStonePass(RegionalSurfaceOreAndStoneVersion));
		pipeline.AddPass(new PlaceFallenLogPass(RegionalPlaceFallenLogVersion));

		// === 阶段18: 陷阱/堆 ===
		pipeline.AddPass(new TrapsPass(RegionalTrapsVersion));
		pipeline.AddPass(new PilesPass(RegionalPilesVersion));

		// === 阶段19: 出生点/墙/向导 ===
		pipeline.AddPass(new SpawnPointPass());
		pipeline.AddPass(new GrassWallPass(RegionalGrassWallVersion));
		pipeline.AddPass(new SunflowersPass(RegionalSunflowersVersion));

		// === 阶段20: 植被 ===
		pipeline.AddPass(new PlantingTreesPass(RegionalPlantingTreesVersion));
		pipeline.AddPass(new HerbsPass(RegionalHerbsVersion));
		pipeline.AddPass(new DyePlantsPass(RegionalDyePlantsVersion));
		pipeline.AddPass(new WebsAndHoneyPass(RegionalWebsAndHoneyVersion));
		pipeline.AddPass(new WeedsPass(RegionalWeedsVersion));
		pipeline.AddPass(new GlowingMushroomsPass(RegionalGlowingMushroomsVersion));
		pipeline.AddPass(new JunglePlantsPass(RegionalJunglePlantsVersion));
		pipeline.AddPass(new VinesPass(RegionalVinesVersion));
		pipeline.AddPass(new FlowersPass(RegionalFlowersVersion));
		pipeline.AddPass(new MushroomsPass(RegionalMushroomsVersion));
		pipeline.AddPass(new GemsInIceBiomePass(RegionalGemsInIceBiomeVersion));
		pipeline.AddPass(new RandomGemsPass(RegionalRandomGemsVersion));
		pipeline.AddPass(new MossGrassPass(RegionalMossGrassVersion));
		pipeline.AddPass(new MudWallsInJunglePass(RegionalJungleMudWallsVersion));
		pipeline.AddPass(new HivesPass(HivesPass.Observation.Larva, RegionalLarvaVersion));

		// === 阶段21: 最终修饰 ===
		pipeline.AddPass(new SettleLiquidsAgainPass(RegionalSettleLiquidsAgainVersion));
		pipeline.AddPass(new CactusPalmCoralPass(RegionalCactusPalmCoralVersion));
		pipeline.AddPass(new TileCleanupPass(RegionalTileCleanupVersion));
		pipeline.AddPass(new JungleTemplePass(JungleTemplePass.Observation.Altars, RegionalLihzahrdAltarsVersion));
		pipeline.AddPass(new MicroBiomesPass(RegionalMicroBiomesVersion));
		pipeline.AddPass(new WaterPlantsPass(RegionalWaterPlantsVersion));
		pipeline.AddPass(new StalacPass(RegionalStalacVersion));
		pipeline.AddPass(new RemoveBrokenTrapsPass(RegionalRemoveBrokenTrapsVersion));
		pipeline.AddPass(new FinalCleanupPass(RegionalFinalCleanupVersion));

		// 唯一终层固定为 Final Cleanup；该调用同时承担 ExecutionStage 重排，不可省略。
		pipeline.ScheduleRegionalStructures("Final Cleanup");
		return pipeline;
	}
}
