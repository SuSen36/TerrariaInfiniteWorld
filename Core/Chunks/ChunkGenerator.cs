using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Biomes;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Carvers;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Cleanup;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Features;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Initialize;
using TerrariaInfiniteWorld.Core.Chunks.Passes.NoiseTerrain;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;
using TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;
using TerrariaInfiniteWorld.Core.Chunks.Passes.WorldInitialization;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

/// <summary>
/// 区块生成器。使用管线架构，按原版 Terraria WorldGen.AddGenPasses 顺序执行各生成 Pass。
///
/// 管线顺序完全对齐原版 AddGenPasses（1.4.4.9），共 98 个 Pass。
/// 已实现的 Pass 有具体逻辑，占位 Pass 的 Apply() 为空（逐步填充）。
///
/// 原版顺序概览：
///   1-2:   Reset + Terrain（初始化 + 地表/岩层计算 + FillColumn）
///   3-4:   Dunes + OceanSand（沙漠沙丘 + 海洋沙滩）
///   5-6:   SurfaceCaves + WavyCaves（洞穴系统）
///   8-16:  IceBiome ~ Granite（群系生成）
///   17-18: DirtToMud + Silt（材质替换）
///   19:    Shinies（矿石）
///   20-22: Webs + Underworld + Corruption（蛛网/地狱/邪恶）
///   23-31: Lakes ~ Shimmer（湖泊/地牢/沙滩/宝石/微光等）
///   32-41: CleanUpDirt ~ JungleChests（清理/结构/祭坛/神庙/蜂巢等）
///   42-47: SettleLiquids ~ Waterfalls（液体结算/绿洲/平滑/瀑布）
///   48-57: Ice ~ Moss（冰/墙/水晶/雕像/宝箱/蜘蛛洞/宝石洞/苔藓）
///   58-63: Temple ~ QuickCleanup（神庙/洞穴墙/丛林树/浮空岛/快速清理）
///   64-70: Pots ~ Piles（罐子/熔炉/草/矿石/倒木/陷阱/堆）
///   71-74: SpawnPoint ~ Sunflowers（出生点/草墙/向导/向日葵）
///   75-89: PlantingTrees ~ Larva（植被：树/草药/染料/蛛网/杂草/蘑菇/藤蔓/花/宝石/苔藓/幼虫）
///   90-98: SettleLiquidsAgain ~ FinalCleanup（最终修饰）
/// </summary>
public sealed class ChunkGenerator : IChunkGenerator
{
	private readonly int _seed;
	private readonly int _maxTilesY;
	private readonly double _worldSurfaceBase;
	private readonly double _rockLayerBase;
	private readonly ChunkGenPipeline _pipeline;
	private readonly BiomeRegionMap _biomeRegionMap;

	public ChunkGenerator(int seed, int surfaceY, int rockY)
	{
		_seed = seed;
		_maxTilesY = surfaceY * 3 + 100; // 近似值，用于比例计算
		_worldSurfaceBase = surfaceY;
		_rockLayerBase = rockY;

		// 注册所有群系数据（必须在 BuildPipeline 之前，因为 Pass 会查询 BiomeRegistry）
		BiomeRegistry.RegisterVanillaBiomes();

		// 创建 Markov 链群系区域映射
		_biomeRegionMap = new BiomeRegionMap(seed);

		// 构建管线：按原版 AddGenPasses 顺序注册所有 Pass
		_pipeline = BuildPipeline();
	}

	public ChunkData Generate(ChunkCoord coord, ChunkGeometry geometry)
	{
		ChunkData chunk = new(coord, geometry.Width, geometry.Height)
		{
			Generated = true
		};

		// 创建生成上下文，传递群系区域映射
		int waterLine = (int)((_rockLayerBase + _maxTilesY) / 2.0);
		int lavaLine = waterLine + 65;

		ChunkGenContext ctx = new(coord, geometry, chunk, _seed, _biomeRegionMap,
			_maxTilesY, _worldSurfaceBase, _rockLayerBase, waterLine, lavaLine);

		// 执行管线
		_pipeline.Execute(ctx);

		chunk.Dirty = true;
		return chunk;
	}

	/// <summary>
	/// 构建原版顺序的生成管线。共 98 个 Pass，对齐 WorldGen.AddGenPasses。
	/// 已实现的 Pass 传入构造参数，占位 Pass 使用无参构造。
	/// </summary>
	private ChunkGenPipeline BuildPipeline()
	{
		ChunkGenPipeline pipeline = new();

		// === 阶段1: 初始化 + 地形 ===
		pipeline.AddPass(new ResetPass());
		pipeline.AddPass(new TerrainPass(_seed, _maxTilesY));

		// === 阶段2: 沙漠/沙滩 ===
		pipeline.AddPass(new DunesPass());
		pipeline.AddPass(new OceanSandPass());

		// === 阶段3: 洞穴 ===
		pipeline.AddPass(new SurfaceCavesPass());
		// pipeline.AddPass(new WavyCavesPass());

		// === 阶段4: 群系 ===
		pipeline.AddPass(new IceBiomePass());
		pipeline.AddPass(new GrassPass());
		pipeline.AddPass(new JunglePass());
		pipeline.AddPass(new MudCavesToGrassPass());
		pipeline.AddPass(new FullDesertPass());
		pipeline.AddPass(new FloatingIslandsPass());
		pipeline.AddPass(new MushroomPatchesPass());
		pipeline.AddPass(new MarblePass());
		pipeline.AddPass(new GranitePass());

		// === 阶段5: 材质替换 ===
		pipeline.AddPass(new DirtToMudPass());
		pipeline.AddPass(new SiltPass());

		// === 阶段6: 矿石 ===
		pipeline.AddPass(new ShiniesPass());

		// === 阶段7: 蛛网/地狱 ===
		pipeline.AddPass(new WebsPass());
		pipeline.AddPass(new UnderworldPass());

		// === 阶段8: 邪恶群系 ===
		pipeline.AddPass(new CorruptionPass());

		// === 阶段9: 湖泊/地牢 ===
		pipeline.AddPass(new LakesPass());
		pipeline.AddPass(new DungeonPass());

		// === 阶段10: 后续群系修饰 ===
		pipeline.AddPass(new SlushPass());
		pipeline.AddPass(new MountainCavesPass());
		pipeline.AddPass(new BeachesPass());
		pipeline.AddPass(new GemsPass());
		pipeline.AddPass(new GravitatingSandPass());
		pipeline.AddPass(new OceanCavesPass());
		pipeline.AddPass(new ShimmerPass());
		pipeline.AddPass(new CleanUpDirtPass());

		// === 阶段11: 特殊结构 ===
		pipeline.AddPass(new PyramidsPass());
		pipeline.AddPass(new DirtRockWallRunnerPass());
		pipeline.AddPass(new LivingTreesPass());
		pipeline.AddPass(new WoodTreeWallsPass());
		pipeline.AddPass(new AltarsPass());
		pipeline.AddPass(new WetJunglePass());
		pipeline.AddPass(new JungleTemplePass());
		pipeline.AddPass(new HivesPass());
		pipeline.AddPass(new JungleChestsPass());

		// === 阶段12: 液体结算 ===
		pipeline.AddPass(new SettleLiquidsPass());
		pipeline.AddPass(new RemoveWaterFromSandPass());
		pipeline.AddPass(new OasisPass());
		pipeline.AddPass(new ShellPilesPass());
		pipeline.AddPass(new SmoothWorldPass());
		pipeline.AddPass(new WaterfallsPass());

		// === 阶段13: 冰/墙/水晶 ===
		pipeline.AddPass(new IcePass());
		pipeline.AddPass(new WallVarietyPass());
		pipeline.AddPass(new LifeCrystalsPass());
		pipeline.AddPass(new StatuesPass());

		// === 阶段14: 宝箱 ===
		pipeline.AddPass(new BuriedChestsPass());
		pipeline.AddPass(new SurfaceChestsPass());
		pipeline.AddPass(new JungleChestsPlacementPass());
		pipeline.AddPass(new WaterChestsPass());

		// === 阶段15: 特殊洞穴 ===
		pipeline.AddPass(new SpiderCavesPass());
		pipeline.AddPass(new GemCavesPass());
		pipeline.AddPass(new MossPass());

		// === 阶段16: 墙壁/树 ===
		pipeline.AddPass(new TemplePass());
		pipeline.AddPass(new CaveWallsPass());
		pipeline.AddPass(new JungleTreesPass());
		pipeline.AddPass(new FloatingIslandHousesPass());
		pipeline.AddPass(new QuickCleanupPass());

		// === 阶段17: 罐子/熔炉/草 ===
		pipeline.AddPass(new PotsPass());
		pipeline.AddPass(new HellforgePass());
		pipeline.AddPass(new SpreadingGrassPass());
		pipeline.AddPass(new SurfaceOreAndStonePass());
		pipeline.AddPass(new PlaceFallenLogPass());

		// === 阶段18: 陷阱/堆 ===
		pipeline.AddPass(new TrapsPass());
		pipeline.AddPass(new PilesPass());

		// === 阶段19: 出生点/墙/向导 ===
		pipeline.AddPass(new SpawnPointPass());
		pipeline.AddPass(new GrassWallPass());
		pipeline.AddPass(new GuidePass());
		pipeline.AddPass(new SunflowersPass());

		// === 阶段20: 植被 ===
		pipeline.AddPass(new PlantingTreesPass());
		pipeline.AddPass(new HerbsPass());
		pipeline.AddPass(new DyePlantsPass());
		pipeline.AddPass(new WebsAndHoneyPass());
		pipeline.AddPass(new WeedsPass());
		pipeline.AddPass(new GlowingMushroomsPass());
		pipeline.AddPass(new JunglePlantsPass());
		pipeline.AddPass(new VinesPass());
		pipeline.AddPass(new FlowersPass());
		pipeline.AddPass(new MushroomsPass());
		pipeline.AddPass(new GemsInIceBiomePass());
		pipeline.AddPass(new RandomGemsPass());
		pipeline.AddPass(new MossGrassPass());
		pipeline.AddPass(new MudWallsInJunglePass());
		pipeline.AddPass(new LarvaPass());

		// === 阶段21: 最终修饰 ===
		pipeline.AddPass(new SettleLiquidsAgainPass());
		pipeline.AddPass(new CactusPalmCoralPass());
		pipeline.AddPass(new TileCleanupPass());
		pipeline.AddPass(new LihzahrdAltarsPass());
		pipeline.AddPass(new MicroBiomesPass());
		pipeline.AddPass(new WaterPlantsPass());
		pipeline.AddPass(new StalacPass());
		pipeline.AddPass(new RemoveBrokenTrapsPass());
		pipeline.AddPass(new FinalCleanupPass());

		return pipeline;
	}
}
