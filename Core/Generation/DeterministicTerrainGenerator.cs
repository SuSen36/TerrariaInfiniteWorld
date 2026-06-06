using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using Microsoft.Xna.Framework;
using ReLogic.Utilities;
using Terraria;
using Terraria.DataStructures;
using static Terraria.WorldGen;
using Terraria.GameContent.Biomes;
using Terraria.GameContent.Events;
using Terraria.GameContent.Generation;
using Terraria.ID;
using Terraria.Localization;
using Terraria.WorldBuilding;
using Terraria.Utilities;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Generation;

/// <summary>
/// 确定性地形生成器。移植原版 TerrainPass 的地表高度生成逻辑，
/// 使用确定性哈希替代序列随机，保证相同坐标始终产生相同结果。
/// <para/>
/// 生成步骤通过 <see cref="ChunkGenPass"/> 列表管理，与原版 GenPass 体系类似。
/// 其他模组可通过 <c>ModifyChunkGenTasks</c> 钩子插入自定义生成步骤。
/// <para/>
/// === TODO: 世界级坐标的 Chunk 过滤 ===
/// <para/>
/// 当前所有 Pass 方法已将世界级计算中的 ctx.Geometry.Width 替换为 Main.maxTilesX，
/// 修复了缩放因子、数量计算、位置选择等错误。但存在一个遗留问题：
/// <para/>
/// 许多 Pass 使用 ctx.HashRange(i, salt, 0, Main.maxTilesX) 选择世界级 X 坐标，
/// 然后直接通过 Main.tile[x, y] 访问 tile 数据。在无限世界中，当前 chunk 的
/// active window 仅覆盖 [ChunkStartX, ChunkStartX + Width) 范围，HashRange 返回的
/// 世界坐标可能落在当前 chunk 之外，导致：
/// <para/>
///   1. 写入不属于当前 chunk 的 tile → 该 tile 可能属于其他 chunk 或尚未加载，
///      写入结果在 chunk 切换后可能丢失或覆盖错误位置。<br/>
///   2. 读取不属于当前 chunk 的 tile → 可能读到未初始化/旧数据，导致判断错误。<br/>
///   3. TileRunner 等扩散操作 → 从世界坐标开始扩散，可能修改 chunk 外的大片区域。
/// <para/>
/// 受影响的 Pass 方法（使用 HashRange 选择世界 X 坐标后直接操作 Main.tile）：
/// <para/>
///   - PassDirtToMud, PassSilt, PassShinies (矿脉/泥土/淤砂放置)<br/>
///   - PassWebs, PassUnderworld (蜘蛛网/地狱生成)<br/>
///   - PassGems, PassCreateOceanCaves, PassShimmer (宝石/海洋洞穴/微光)<br/>
///   - PassLifeCrystals, PassStatues, PassBuriedChests (水晶/雕像/宝箱)<br/>
///   - PassSurfaceChests, PassWaterChests, PassSpiderCaves, PassGemCaves<br/>
///   - PassMoss, PassCaveWalls, PassPots, PassHellforge<br/>
///   - PassSurfaceOreAndStone, PassTraps, PassPiles<br/>
///   - PassSunflowers, PassMicroBiomes, PassFinalCleanup<br/>
///   - 以及其他使用 Main.maxTilesX 做 HashRange 上界的 Pass
/// <para/>
/// 修复方案（待实施）：
/// <para/>
///   方案 A: 在每个 Pass 中，对 HashRange 返回的世界 X 坐标做 chunk 范围过滤，
///           只处理落在 [ChunkStartX, ChunkStartX + Width) 内的坐标。
///           使用 ctx.WorldToLocalX(worldX) 检查，返回 -1 则跳过。
///   <para/>
///   方案 B: 对 TileRunner 等扩散操作，记录其修改的 tile 区域，
///           事后只保留落在当前 chunk 范围内的修改。
///   <para/>
///   方案 C: 引入"虚拟 tile 层"，所有世界级写入先写入虚拟层，
///           chunk 加载时从虚拟层读取属于自己的部分。
/// <para/>
/// 当前状态：缩放和数量计算已修复（Main.maxTilesX），但 chunk 过滤尚未实施。
/// 每个 Pass 中的世界级坐标操作需要逐一添加过滤逻辑。
/// </summary>
public sealed class DeterministicTerrainGenerator : IChunkGenerator
{
	// --- 世界参数 ---
	internal readonly int _seed;
	internal readonly int _maxTilesY;
	internal readonly double _worldSurfaceBase;
	internal readonly double _rockLayerBase;
	internal readonly int _waterLine;
	internal readonly int _lavaLine;

	// --- 生成步骤列表（参考 WorldGenerator._passes / _totalLoadWeight）---
	internal readonly List<ChunkGenPass> _passes = new();
	internal double _totalLoadWeight;

	// --- 原版 pass 字典（参考 WorldGen._vanillaGenPasses）---
	// AddGenPasses 注册到此字典，AddGenPassesFromLoadTime 中 Reset+Append 到 _passes。
	// 这样每次创建 generator 时 pass 的 Enabled 状态可以正确重置。
	internal static readonly Dictionary<string, ChunkGenPass> _vanillaChunkGenPasses = new();

	/// <summary>
	/// 获取默认的 chunk 生成步骤只读字典。
	/// 参考 <c>WorldGen.VanillaGenPasses</c>，
	/// 模组可据此查找已有步骤的名称和权重。
	/// </summary>
	public static IReadOnlyDictionary<string, ChunkGenPass> VanillaChunkGenPasses => _vanillaChunkGenPasses;

	// --- 分段/群系区域缓存 ---
	// GetSegmentIndex 和 GetBiomeRegionIndex 需要从 X=0 线性扫描，
	// 缓存已计算的分段起始位置以避免重复计算。
	// 跟踪已缓存的最大正/负段索引，避免每次线性扫描整个字典。
	private readonly Dictionary<long, long> _segmentStartCache = new();
	private readonly Dictionary<long, long> _biomeRegionStartCache = new();
	private readonly Dictionary<long, BiomeType> _biomeRegionTypeCache = new();
	private long _maxCachedSegmentIdx = -1;   // 已缓存的最大正段索引
	private long _minCachedSegmentIdx = 1;    // 已缓存的最小负段索引
	
	public DeterministicTerrainGenerator(int seed, int surfaceY, int rockY)
	{
		_seed = seed;
		_maxTilesY = surfaceY * 3 + 100; // 近似值，用于比例计算
		_worldSurfaceBase = surfaceY;
		_rockLayerBase = rockY;
		// 原版 TerrainPass：waterLine = (rockLayer + maxTilesY) / 2 + random(-100, 20)
		// lavaLine = waterLine + random(50, 80)
		_waterLine = (int)((_rockLayerBase + _maxTilesY) / 2.0);
		_lavaLine = _waterLine + 65; // 近似 random(50, 80) 的中间值

		// 参考 WorldGen.generateWorld 中的流程：
		//   AddGenPasses() → 注册到 _vanillaGenPasses 字典
		//   AddGenPassesFromLoadTime() → Reset + Append 到 _passes
		AddChunkGenPasses();
		AddGenPassesFromLoadTime();
	}

	/// <summary>
	/// 注册一个生成步骤。参考 <c>WorldGenerator.Append</c>，
	/// 自动累加 <see cref="_totalLoadWeight"/>。
	/// </summary>
	internal void Append(ChunkGenPass pass)
	{
		_passes.Add(pass);
		_totalLoadWeight += pass.Weight;
	}

	/// <summary>
	/// 注册默认的 chunk 生成步骤到字典。
	/// 参考 <c>WorldGen.AddGenPasses</c>，只在字典中注册，不直接添加到 _passes。
	/// 名称、权重、顺序对齐原版 1.4.4.9 <c>WorldGen.AddGenPasses</c> 实际注册的 pass。
	/// </summary>
	private void AddChunkGenPasses()
	{
		// 只在首次调用时注册（字典为空时）
		if (_vanillaChunkGenPasses.Count > 0)
			return;

		// --- 对齐原版 WorldGen.AddGenPasses 注册顺序 ---
		AddChunkGenPass("Reset", 0.9667, PassReset);
		AddChunkGenPass("Terrain", 507.352, PassTerrain);
		AddChunkGenPass("Dunes", 239.7913, PassDunes, isWorldScope: true);
		AddChunkGenPass("Ocean Sand", 10.4129, PassOceanSand);
		AddChunkGenPass("Surface Caves", 42.3857, PassSurfaceCaves);
		AddChunkGenPass("Wavy Caves", 4.3622, PassWavyCaves);
		AddChunkGenPass("Generate Ice Biome", 100.005, PassGenerateIceBiome);
		AddChunkGenPass("Grass", 29.7885, PassGrass);
		AddChunkGenPass("Jungle", 11205.83, PassJungle);
		AddChunkGenPass("Mud Caves To Grass", 3319.761, PassMudCavesToGrass);
		AddChunkGenPass("Full Desert", 9730.408, PassFullDesert);
		AddChunkGenPass("Floating Islands", 1364.3461, PassFloatingIslands);
		AddChunkGenPass("Mushroom Patches", 743.7686, PassMushroomPatches);
		AddChunkGenPass("Marble", 5358.8843, PassMarble);
		AddChunkGenPass("Granite", 2142.6638, PassGranite);
		AddChunkGenPass("Dirt To Mud", 351.3519, PassDirtToMud);
		AddChunkGenPass("Silt", 211.84, PassSilt);
		AddChunkGenPass("Shinies", 237.4298, PassShinies);
		AddChunkGenPass("Webs", 50.6646, PassWebs);
		AddChunkGenPass("Underworld", 8936.494, PassUnderworld);
		AddChunkGenPass("Corruption", 1094.237, PassCorruption);
		AddChunkGenPass("Lakes", 12.1766, PassLakes, isWorldScope: true);
		AddChunkGenPass("Dungeon", 477.1963, PassDungeon, isWorldScope: true);
		AddChunkGenPass("Slush", 55.1857, PassSlush);
		AddChunkGenPass("Mountain Caves", 11.4819, PassMountainCaves);
		AddChunkGenPass("Beaches", 7.8287, PassBeaches);
		AddChunkGenPass("Gems", 895.426, PassGems);
		AddChunkGenPass("Gravitating Sand", 933.5295, PassGravitatingSand);
		AddChunkGenPass("Create Ocean Caves", 1f, PassCreateOceanCaves);
		AddChunkGenPass("Shimmer", 1f, PassShimmer);
		AddChunkGenPass("Clean Up Dirt", 697.0276, PassCleanUpDirt);
		AddChunkGenPass("Pyramids", 6.6884f, PassPyramids, isWorldScope: true);
		AddChunkGenPass("Dirt Rock Wall Runner", 24.7648f, PassDirtRockWallRunner);
		AddChunkGenPass("Living Trees", 4.937f, PassLivingTrees);
		AddChunkGenPass("Wood Tree Walls", 76.8709f, PassWoodTreeWalls);
		AddChunkGenPass("Altars", 72.6607f, PassAltars);
		AddChunkGenPass("Wet Jungle", 23.492f, PassWetJungle);
		AddChunkGenPass("Jungle Temple", 595.8422f, PassJungleTemple, isWorldScope: true);
		AddChunkGenPass("Hives", 371.392f, PassHives);
		//AddChunkGenPass("Jungle Chests", 0.5896f, PassJungleChests);
		//AddChunkGenPass("Settle Liquids", 9398.525f, PassSettleLiquids);
		AddChunkGenPass("Remove Water From Sand", 22.0898f, PassRemoveWaterFromSand);
		AddChunkGenPass("Oasis", 1f, PassOasis);
		AddChunkGenPass("Shell Piles", 1f, PassShellPiles);
		AddChunkGenPass("Smooth World", 5841.608, PassSmoothWorld);
		AddChunkGenPass("Waterfalls", 4118.666f, PassWaterfalls);
		AddChunkGenPass("Ice", 163.0777f, PassIce);
		AddChunkGenPass("Wall Variety", 5264.0215f, PassWallVariety);
		AddChunkGenPass("Life Crystals", 2.7582f, PassLifeCrystals);
		//AddChunkGenPass("Statues", 64.5737, PassStatues);
		//AddChunkGenPass("Buried Chests", 1102.5532f, PassBuriedChests);
		//AddChunkGenPass("Surface Chests", 12.8337f, PassSurfaceChests);
		//AddChunkGenPass("Jungle Chests Placement", 1.3546f, PassJungleChestsPlacement);
		//AddChunkGenPass("Water Chests", 12.5981f, PassWaterChests);
		//AddChunkGenPass("Spider Caves", 475.4143f, PassSpiderCaves);
		//AddChunkGenPass("Gem Caves", 36.0143f, PassGemCaves);
		//AddChunkGenPass("Moss", 655.8314, PassMoss);
		//AddChunkGenPass("Temple", 5.6917f, PassTemple, isWorldScope: true);
		//AddChunkGenPass("Cave Walls", 1f, PassCaveWalls);
		//暂时注释这些运行不了的pass
		//AddChunkGenPass("Jungle Trees", 817.2459, PassJungleTrees);
		//AddChunkGenPass("Floating Island Houses", 1.5022f, PassFloatingIslandHouses, isWorldScope: true);
		//AddChunkGenPass("Quick Cleanup", 1374.467f, PassQuickCleanup);
		//AddChunkGenPass("Pots", 1638.6091, PassPots);
		//AddChunkGenPass("Hellforge", 2.8645f, PassHellforge);
		//AddChunkGenPass("Spreading Grass", 127.7581, PassSpreadingGrass);
		//AddChunkGenPass("Surface Ore and Stone", 1f, PassSurfaceOreAndStone);
		//AddChunkGenPass("Place Fallen Log", 17.3377f, PassPlaceFallenLog);
		//AddChunkGenPass("Traps", 562.9085f, PassTraps);
		//AddChunkGenPass("Piles", 288.3675f, PassPiles);
		////AddChunkGenPass("Spawn Point", 0.012f, PassSpawnPoint);
		//AddChunkGenPass("Grass Wall", 604.9992f, PassGrassWall);
		////AddChunkGenPass("Guide", 0.016f, PassGuide);
		//AddChunkGenPass("Sunflowers", 4.1757f, PassSunflowers);
		//AddChunkGenPass("Planting Trees", 325.0993, PassPlantingTrees);
		//AddChunkGenPass("Herbs", 120.1871f, PassHerbs);
		//AddChunkGenPass("Dye Plants", 226.6394f, PassDyePlants);
		//AddChunkGenPass("Webs And Honey", 608.9524f, PassWebsAndHoney);
		//AddChunkGenPass("Weeds", 187.9759, PassWeeds);
		//AddChunkGenPass("Glowing Mushrooms and Jungle Plants", 686.4958, PassGlowingMushroomsAndJunglePlants);
		//AddChunkGenPass("Jungle Plants", 1295.0378f, PassJunglePlants);
		//AddChunkGenPass("Vines", 1132.5549, PassVines);
		//AddChunkGenPass("Flowers", 16.7723, PassFlowers);
		//AddChunkGenPass("Mushrooms", 0.2294, PassMushrooms);
		//AddChunkGenPass("Gems In Ice Biome", 10.3092, PassGemsInIceBiome);
		//AddChunkGenPass("Random Gems", 18.4925, PassRandomGems);
		//AddChunkGenPass("Moss Grass", 687.742, PassMossGrass);
		//AddChunkGenPass("Muds Walls In Jungle", 89.7739f, PassMudsWallsInJungle);
		//AddChunkGenPass("Larva", 0.2074f, PassLarva);
		//AddChunkGenPass("Settle Liquids Again", 7073.647f, PassSettleLiquidsAgain);
		//AddChunkGenPass("Cactus, Palm Trees, & Coral", 31.6349, PassCactusPalmTreesAndCoral);
		//AddChunkGenPass("Tile Cleanup", 1896.7603, PassTileCleanup);
		//AddChunkGenPass("Lihzahrd Altars", 0.0071f, PassLihzahrdAltars);
		//AddChunkGenPass("Micro Biomes", 3547.4304f, PassMicroBiomes);
		//AddChunkGenPass("Water Plants", 1f, PassWaterPlants);
		//AddChunkGenPass("Stalac", 1180.9058f, PassStalac);
		//AddChunkGenPass("Remove Broken Traps", 1293.4247f, PassRemoveBrokenTraps);
		//AddChunkGenPass("Final Cleanup", 2080.294, PassFinalCleanup);
	}

	/// <summary>参考 <c>WorldGen.AddGenerationPass</c>，注册到字典。</summary>
	private void AddChunkGenPass(string name, double weight, Action<ChunkGenContext> method, bool isWorldScope = false)
	{
		_vanillaChunkGenPasses.Add(name, new ChunkGenPassLegacy(name, weight, method, isWorldScope));
	}

	/// <summary>
	/// 参考 <c>WorldGen.AddGenPassesFromLoadTime</c>：
	/// 遍历字典中所有 pass，Reset 后 Append 到 _passes。
	/// </summary>
	private void AddGenPassesFromLoadTime()
	{
		foreach (KeyValuePair<string, ChunkGenPass> kvp in _vanillaChunkGenPasses)
		{
			kvp.Value.Reset();
			Append(kvp.Value);
		}
	}

	private bool _globalInitialized;

	/// <summary>设置后，Generate() 会在每个 pass 执行前更新 Message 显示当前 pass 名称。</summary>
	internal GenerationProgress? Progress { get; set; }

	public ChunkData Generate(ChunkCoord coord, ChunkGeometry geometry)
	{
		ChunkData chunk = new(coord, geometry.Width, geometry.Height)
		{
			Generated = true
		};

		ChunkGenContext context = new(this, chunk, coord, geometry);

		// Global one-time initialization (vanilla does this once in generateWorld)
		if (!_globalInitialized)
		{
			_globalInitialized = true;
			InitializeGlobalSettings(context);
		}

		// 参考 WorldGenerator.GenerateWorld：遍历 _passes 执行 Apply。
		// 已在 ModifyChunkGenTasks 中 RemoveAll(!Enabled)，此处无需再检查。
		// 世界级 pass（IsWorldScope）暂仍全部执行，待 Phase 4 逐个迁移后改为过滤执行。
		foreach (ChunkGenPass pass in _passes)
		{
			if (Progress != null)
				Progress.Message = pass.Name;
			pass.Apply(context);
		}

		chunk.Dirty = true;
		return chunk;
	}

	// ============================================================
	// Pass 鏂规硶锛氬榻愬師鐗?1.4.4.9 WorldGen.AddGenPasses 涓殑姣忎釜 pass
	// ============================================================

	/// <summary>
	/// One-time global initialization that vanilla does once in generateWorld.
	/// Extracted from PassReset to avoid redundant per-chunk execution.
	/// Uses Main.maxTilesX for world-scale calculations (not ctx.Geometry.Width which is chunk width).
	/// </summary>
	private void InitializeGlobalSettings(ChunkGenContext ctx)
	{
		GenVars.crimsonLeft = ctx.HashRange(0, 4866, 0, 2) != 0;
		gen = true;
		SetupStatueList();
		RandomizeWeather();
		Main.cloudAlpha = 0f;
		Main.maxRaining = 0f;
		Main.raining = false;
		WorldGen.heartCount = 0;
		GenVars.extraBastStatueCount = 0;
		GenVars.extraBastStatueCountMax = 2;
		Main.checkXMas();
		Main.checkHalloween();
		WorldGen.ResetGenerator();
		GenVars.UndergroundDesertLocation = Rectangle.Empty;
		GenVars.UndergroundDesertHiveLocation = Rectangle.Empty;
		GenVars.numLarva = 0;
		List<int> hellChestItems = new List<int> { 274, 220, 112, 218, 3019 };
		if (remixWorldGen)
		{
			hellChestItems = new List<int> { 274, 220, 683, 218, 3019 };
		}
		List<int> shuffledChestItems = new List<int>();
		int shuffleIdx = 0;
		while (hellChestItems.Count > 0)
		{
			int index = ctx.HashRange(shuffleIdx, 4867, 0, hellChestItems.Count);
			int item = hellChestItems[index];
			shuffledChestItems.Add(item);
			hellChestItems.RemoveAt(index);
			shuffleIdx++;
		}
		GenVars.hellChestItem = shuffledChestItems.ToArray();
		int dayLength = 86400;
		Main.slimeRainTime = -ctx.HashRange(0, 4868, dayLength * 2, dayLength * 3);
		Main.cloudBGActive = -ctx.HashRange(0, 4869, 8640, 86400);
		WorldGen.skipFramingDuringGen = false;
		SavedOreTiers.Copper = 7;
		SavedOreTiers.Iron = 6;
		SavedOreTiers.Silver = 9;
		SavedOreTiers.Gold = 8;
		GenVars.copperBar = 20;
		GenVars.ironBar = 22;
		GenVars.silverBar = 21;
		GenVars.goldBar = 19;
		if (ctx.HashRange(0, 4870, 0, 2) == 0)
		{
			GenVars.copper = 166;
			GenVars.copperBar = 703;
			SavedOreTiers.Copper = 166;
		}
		if ((!dontStarveWorldGen || drunkWorldGen) && ctx.HashRange(0, 4871, 0, 2) == 0)
		{
			GenVars.iron = 167;
			GenVars.ironBar = 704;
			SavedOreTiers.Iron = 167;
		}
		if (ctx.HashRange(0, 4872, 0, 2) == 0)
		{
			GenVars.silver = 168;
			GenVars.silverBar = 705;
			SavedOreTiers.Silver = 168;
		}
		if ((!dontStarveWorldGen || drunkWorldGen) && ctx.HashRange(0, 4873, 0, 2) == 0)
		{
			GenVars.gold = 169;
			GenVars.goldBar = 706;
			SavedOreTiers.Gold = 169;
		}
		crimson = ctx.HashRange(0, 4874, 0, 2) == 0;
		if (WorldGenParam_Evil == 0)
		{
			crimson = false;
		}
		if (WorldGenParam_Evil == 1)
		{
			crimson = true;
		}
		if (GenVars.jungleHut == 0)
		{
			GenVars.jungleHut = 119;
		}
		else if (GenVars.jungleHut == 1)
		{
			GenVars.jungleHut = 120;
		}
		else if (GenVars.jungleHut == 2)
		{
			GenVars.jungleHut = 158;
		}
		else if (GenVars.jungleHut == 3)
		{
			GenVars.jungleHut = 175;
		}
		else if (GenVars.jungleHut == 4)
		{
			GenVars.jungleHut = 45;
		}
		Main.worldID = ctx.HashRange(0, 4875, 0, int.MaxValue);
		RandomizeTreeStyle();
		RandomizeCaveBackgrounds();
		RandomizeBackgrounds(new DeterministicRandom(ctx, 5520));
		RandomizeMoonState(new DeterministicRandom(ctx, 5530));
		TreeTops.CopyExistingWorldInfoForWorldGeneration();
		GenVars.dungeonSide = ((ctx.HashRange(0, 4876, 0, 2) != 0) ? 1 : (-1));
		if (remixWorldGen)
		{
			if (GenVars.dungeonSide == -1)
			{
				double junglePercentRight = 1.0 - (double)ctx.HashRange(0, 4877, 20, 35) * 0.01;
				GenVars.jungleOriginX = (int)((double)Main.maxTilesX * junglePercentRight);
			}
			else
			{
				double junglePercentLeft = (double)ctx.HashRange(0, 4878, 20, 35) * 0.01;
				GenVars.jungleOriginX = (int)((double)Main.maxTilesX * junglePercentLeft);
			}
		}
		else
		{
			int minValue = 15;
			int maxValue = 30;
			if (tenthAnniversaryWorldGen && !remixWorldGen)
			{
				minValue = 25;
				maxValue = 35;
			}
			if (GenVars.dungeonSide == -1)
			{
				double junglePercentRightNormal = 1.0 - (double)ctx.HashRange(0, 4879, minValue, maxValue) * 0.01;
				GenVars.jungleOriginX = (int)((double)Main.maxTilesX * junglePercentRightNormal);
			}
			else
			{
				double junglePercentLeftNormal = (double)ctx.HashRange(0, 4880, minValue, maxValue) * 0.01;
				GenVars.jungleOriginX = (int)((double)Main.maxTilesX * junglePercentLeftNormal);
			}
		}
		// 原版：genRand.Next(maxTilesX) + while 拒绝采样 → 等价于直接在目标区间内生成
		int dungeonCenterX;
		if (GenVars.dungeonSide == 1)
		{
			dungeonCenterX = ctx.HashRange(0, 4882, (int)(Main.maxTilesX * 0.6), (int)(Main.maxTilesX * 0.75) + 1);
		}
		else
		{
			dungeonCenterX = ctx.HashRange(0, 4883, (int)(Main.maxTilesX * 0.25), (int)(Main.maxTilesX * 0.4) + 1);
		}
		int dungeonHalfWidth = ctx.HashRange(0, 4884, 50, 90);
		double worldScale = (double)Main.maxTilesX / 4200.0;
		dungeonHalfWidth += (int)((double)ctx.HashRange(0, 4885, 20, 40) * worldScale);
		dungeonHalfWidth += (int)((double)ctx.HashRange(0, 4886, 20, 40) * worldScale);
		int snowLeft = dungeonCenterX - dungeonHalfWidth;
		dungeonHalfWidth = ctx.HashRange(0, 4887, 50, 90);
		dungeonHalfWidth += (int)((double)ctx.HashRange(0, 4888, 20, 40) * worldScale);
		dungeonHalfWidth += (int)((double)ctx.HashRange(0, 4889, 20, 40) * worldScale);
		int snowRight = dungeonCenterX + dungeonHalfWidth;
		if (snowLeft < 0)
		{
			snowLeft = 0;
		}
		if (snowRight > Main.maxTilesX)
		{
			snowRight = Main.maxTilesX;
		}
		GenVars.snowOriginLeft = snowLeft;
		GenVars.snowOriginRight = snowRight;
		GenVars.leftBeachEnd = ctx.HashRange(0, 4890, GenVars.beachSandRandomCenter - GenVars.beachSandRandomWidthRange, GenVars.beachSandRandomCenter + GenVars.beachSandRandomWidthRange);
		if (tenthAnniversaryWorldGen && !remixWorldGen)
		{
			GenVars.leftBeachEnd = GenVars.beachSandRandomCenter + GenVars.beachSandRandomWidthRange;
		}
		if (GenVars.dungeonSide == 1)
		{
			GenVars.leftBeachEnd += GenVars.beachSandDungeonExtraWidth;
		}
		else
		{
			GenVars.leftBeachEnd += GenVars.beachSandJungleExtraWidth;
		}
		GenVars.rightBeachStart = Main.maxTilesX - ctx.HashRange(0, 4891, GenVars.beachSandRandomCenter - GenVars.beachSandRandomWidthRange, GenVars.beachSandRandomCenter + GenVars.beachSandRandomWidthRange);
		if (tenthAnniversaryWorldGen && !remixWorldGen)
		{
			GenVars.rightBeachStart = Main.maxTilesX - (GenVars.beachSandRandomCenter + GenVars.beachSandRandomWidthRange);
		}
		if (GenVars.dungeonSide == -1)
		{
			GenVars.rightBeachStart -= GenVars.beachSandDungeonExtraWidth;
		}
		else
		{
			GenVars.rightBeachStart -= GenVars.beachSandJungleExtraWidth;
		}
		int dungeonMargin = 50;
		if (GenVars.dungeonSide == -1)
		{
			GenVars.dungeonLocation = ctx.HashRange(0, 4892, GenVars.leftBeachEnd + dungeonMargin, (int)((double)Main.maxTilesX * 0.2));
		}
		else
		{
			GenVars.dungeonLocation = ctx.HashRange(0, 4893, (int)((double)Main.maxTilesX * 0.8), GenVars.rightBeachStart - dungeonMargin);
		}
		int worldSizeCategory = 0;
		if (Main.maxTilesX >= 8400)
		{
			worldSizeCategory = 2;
		}
		else if (Main.maxTilesX >= 6400)
		{
			worldSizeCategory = 1;
		}
		GenVars.extraBastStatueCountMax = 2 + worldSizeCategory;
	}

	private void PassReset(ChunkGenContext ctx)
	{
		// Per-chunk reset: only state that must be fresh for each chunk generation
		GenVars.numOceanCaveTreasure = 0;
		GenVars.skipDesertTileCheck = false;
		WorldGen.growGrassUnderground = false;
		Liquid.ReInit();
		noTileActions = true;
		Main.tileSolid[659] = false;
	}

	private void PassTerrain(ChunkGenContext ctx)
	{
		for (int x = 0; x < ctx.Geometry.Width; x++)
		{
			long globalX = ctx.ChunkStartX + x;
			double worldSurface = GetWorldSurface(globalX);
			double rockLayer = GetRockLayer(globalX);
			FillColumn(ctx.Chunk, x, ctx.ChunkStartY, ctx.Geometry.Height, globalX, worldSurface, rockLayer);
		}
	}

	// REVIEW: ctx.Geometry.Width → Main.maxTilesX for world-scale calculations (vanilla: WorldGen.AddGenPasses "Dunes")
	private void PassDunes(ChunkGenContext ctx)
	{
		// 原版使用 passConfig.Get<WorldGenRange>("Count") 按 WorldWidth 缩放，默认 Min=1, Max=2
		int duneCount = ctx.HashRange(0, 5500, 1, 3);
		// 原版使用 passConfig.Get<double>("ChanceOfPyramid")，默认 0.8
		double chanceOfPyramid = 0.8;
		if (drunkWorldGen)
		{
			chanceOfPyramid = 1.0;
		}
		double worldScale = (double)Main.maxTilesX / 4200.0;
		GenVars.PyrX = new int[duneCount + 3];
		GenVars.PyrY = new int[duneCount + 3];
		// TODO: 原版 Biome.Place 内部用 GenBase._tiles 无边界检查，需要制作无限世界版本
		DunesBiome dunesBiome = GenVars.configuration.CreateBiome<DunesBiome>();

		long chunkMinX = ctx.ChunkStartX;
		long chunkMaxX = ctx.ChunkStartX + ctx.Geometry.Width;

		for (int i = 0; i < duneCount; i++)
		{
			// 确定性预计算沙丘中心位置
			// 原版用 RandomWorldPoint(0, 500, 0, 500) 在活跃窗口内随机取点
			// 无限世界中用确定性哈希计算全局 X 坐标
			int duneCenterX = ctx.HashRange(i, 5501, 50, Main.maxTilesX - 50);
			int duneCenterY = (int)ctx.GetWorldSurface(duneCenterX);

			// 避开丛林/雪地/中心区域
			bool tooCloseToJungle = Math.Abs(duneCenterX - GenVars.jungleOriginX) < (int)(600.0 * worldScale);
			bool tooCloseToCenter = Math.Abs(duneCenterX - Main.maxTilesX / 2) < 300;
			bool tooCloseToSnow = duneCenterX > GenVars.snowOriginLeft - 300 && duneCenterX < GenVars.snowOriginRight + 300;

			// 确定性拒绝采样：用不同 salt 生成候选位置
			int attempts = 0;
			int salt = 5502;
			while ((tooCloseToJungle || tooCloseToCenter || tooCloseToSnow) && attempts < Main.maxTilesX * 2)
			{
				duneCenterX = ctx.HashRange(i, salt++, 50, Main.maxTilesX - 50);
				duneCenterY = (int)ctx.GetWorldSurface(duneCenterX);
				tooCloseToJungle = Math.Abs(duneCenterX - GenVars.jungleOriginX) < (int)(600.0 * worldScale);
				if (attempts >= Main.maxTilesX) tooCloseToJungle = false;
				tooCloseToCenter = Math.Abs(duneCenterX - Main.maxTilesX / 2) < 300;
				tooCloseToSnow = duneCenterX > GenVars.snowOriginLeft - 300 && duneCenterX < GenVars.snowOriginRight + 300;
				if (attempts >= Main.maxTilesX * 2) tooCloseToSnow = false;
				attempts++;
			}

			// 注册世界级特征（沙丘约 100-200 格宽）
			const int duneBoundingRadius = 200;
			FeatureRegistry.Register(new WorldFeature("Dunes", duneCenterX, duneBoundingRadius));

			// chunk 过滤：只对与当前 chunk 重叠的沙丘执行 Place
			long featureMinX = duneCenterX - duneBoundingRadius;
			long featureMaxX = duneCenterX + duneBoundingRadius;
			if (featureMinX > chunkMaxX || featureMaxX < chunkMinX)
				continue;

			Point dunePoint = new(duneCenterX, duneCenterY);
			dunesBiome.Place(dunePoint, GenVars.structures);

			// 金字塔坐标
			if (ctx.HashRange(i, 4783, 0, 1000000) / 1000000.0 <= chanceOfPyramid)
			{
				int pyramidX = ctx.HashRange(i, 4784, duneCenterX - 200, duneCenterX + 200);
				// 用 GetWorldSurface 替代扫描 Main.tile 查找地表 Y
				int pyramidY = (int)ctx.GetWorldSurface(pyramidX) + 20;
				GenVars.PyrX[GenVars.numPyr] = pyramidX;
				GenVars.PyrY[GenVars.numPyr] = pyramidY;
				GenVars.numPyr++;
			}
		}
	}

	// REVIEW: ctx.Geometry.Width → Main.maxTilesX for world-scale calculations (vanilla: WorldGen.AddGenPasses "Ocean Sand")
	private void PassOceanSand(ChunkGenContext ctx)
	{
		for (int i = 0; i < 3; i++)
		{
			// 原版：genRand.Next(maxTilesX) + while 拒绝中间区域 → HashRangeSplit
			int sandCenterX = ctx.HashRangeSplit(i, 4785, 0, Main.maxTilesX, (int)(Main.maxTilesX * 0.4) + 1, (int)(Main.maxTilesX * 0.6));
			int sandRadius = ctx.HashRange(i, 4787, 35, 90);
			if (i == 1)
			{
				double worldScale = (double)Main.maxTilesX / 4200.0;
				sandRadius += (int)((double)ctx.HashRange(i, 4788, 20, 40) * worldScale);
			}
			if (ctx.HashRange(i, 4789, 0, 3) == 0)
			{
				sandRadius *= 2;
			}
			if (i == 1)
			{
				sandRadius *= 2;
			}
			int sandLeft = sandCenterX - sandRadius;
			sandRadius = ctx.HashRange(i, 4790, 35, 90);
			if (ctx.HashRange(i, 4791, 0, 3) == 0)
			{
				sandRadius *= 2;
			}
			if (i == 1)
			{
				sandRadius *= 2;
			}
			int sandRight = sandCenterX + sandRadius;
			if (sandLeft < 0)
			{
				sandLeft = 0;
			}
			if (sandRight > Main.maxTilesX)
			{
				sandRight = Main.maxTilesX;
			}
			if (i == 0)
			{
				sandLeft = 0;
				sandRight = GenVars.leftBeachEnd;
			}
			else if (i == 2)
			{
				sandLeft = GenVars.rightBeachStart;
				sandRight = Main.maxTilesX;
			}
			else if (i == 1)
			{
				continue;
			}
			int sandDepth = ctx.HashRange(i, 4792, 50, 100);
			// Clamp world X range to current chunk
			int chunkLeft = Math.Max(sandLeft, (int)ctx.ChunkStartX);
			int chunkRight = Math.Min(sandRight, (int)(ctx.ChunkStartX + ctx.Geometry.Width));
			for (int j = chunkLeft; j < chunkRight; j++)
			{
				if (ctx.HashRange(j, 4793, 0, 2) == 0)
				{
					sandDepth += ctx.HashRange(j, 4794, -1, 2);
					if (sandDepth < 50)
					{
						sandDepth = 50;
					}
					if (sandDepth > 200)
					{
						sandDepth = 200;
					}
				}
				for (int k = 0; (double)k < (Main.worldSurface + Main.rockLayer) / 2.0; k++)
				{
					if (Main.tile[j, k].HasTile)
					{
						if (j == (sandLeft + sandRight) / 2 && ctx.HashRange(j, 4795, 0, 6) == 0)
						{
							GenVars.PyrX[GenVars.numPyr] = j;
							GenVars.PyrY[GenVars.numPyr] = k;
							GenVars.numPyr++;
						}
						int depth = sandDepth;
						if (j - sandLeft < depth)
						{
							depth = j - sandLeft;
						}
						if (sandRight - j < depth)
						{
							depth = sandRight - j;
						}
						depth += ctx.HashRange(j, 4796, 0, 5);
						for (int l = k; l < k + depth; l++)
						{
							if (j > sandLeft + ctx.HashRange(j * 100 + l, 4797, 0, 5) && j < sandRight - ctx.HashRange(j * 100 + l, 4798, 0, 5))
							{
								Main.tile[j, l].TileType = TileID.Sand;
							}
						}
						break;
					}
				}
			}
		}
	}

	// REVIEW: ctx.Geometry.Width → Main.maxTilesX for world-scale calculations (vanilla: WorldGen.AddGenPasses "Surface Caves")
	private void PassSurfaceCaves(ChunkGenContext ctx)
	{
		int smallCaveCount = (int)((double)Main.maxTilesX * 0.002);
		int mediumCaveCount = (int)((double)Main.maxTilesX * 0.0007);
		int largeCaveCount = (int)((double)Main.maxTilesX * 0.0003);
		if (remixWorldGen)
		{
			smallCaveCount *= 3;
			mediumCaveCount *= 3;
			largeCaveCount *= 3;
		}
		for (int i = 0; i < smallCaveCount; i++)
		{
			// 原版拒绝采样 → HashRangeSplit，排除中间+海滩区域
			int caveX = ctx.HashRangeSplit(i, 4810, GenVars.leftBeachEnd + 20, GenVars.rightBeachStart - 19, (int)(Main.maxTilesX * 0.45) + 1, (int)(Main.maxTilesX * 0.55));
			for (int j = 0; (double)j < GenVars.worldSurfaceHigh; j++)
			{
				if (Main.tile[caveX, j].HasTile)
				{
					WorldGenHelper.TileRunner(ctx, caveX, j, ctx.HashRange(i, 4812, 3, 6), ctx.HashRange(i, 4813, 5, 50), -1, addTile: false, (double)ctx.HashRange(i, 4814, -10, 11) * 0.1, 1.0);
					break;
				}
			}
		}
		for (int k = 0; k < mediumCaveCount; k++)
		{
			int caveX = ctx.HashRangeSplit(k, 4815, GenVars.leftBeachEnd + 20, GenVars.rightBeachStart - 19, (int)(Main.maxTilesX * 0.43) + 1, (int)(Main.maxTilesX * 0.57));
			for (int l = 0; (double)l < GenVars.worldSurfaceHigh; l++)
			{
				if (Main.tile[caveX, l].HasTile)
				{
					WorldGenHelper.TileRunner(ctx, caveX, l, ctx.HashRange(k, 4817, 10, 15), ctx.HashRange(k, 4818, 50, 130), -1, addTile: false, (double)ctx.HashRange(k, 4819, -10, 11) * 0.1, 2.0);
					break;
				}
			}
		}
		for (int m = 0; m < largeCaveCount; m++)
		{
			int caveX = ctx.HashRangeSplit(m, 4820, GenVars.leftBeachEnd + 20, GenVars.rightBeachStart - 19, (int)(Main.maxTilesX * 0.4) + 1, (int)(Main.maxTilesX * 0.6));
			for (int n = 0; (double)n < GenVars.worldSurfaceHigh; n++)
			{
				if (Main.tile[caveX, n].HasTile)
				{
					WorldGenHelper.TileRunner(ctx, caveX, n, ctx.HashRange(m, 4822, 12, 25), ctx.HashRange(m, 4823, 150, 500), -1, addTile: false, (double)ctx.HashRange(m, 4824, -10, 11) * 0.1, 4.0);
					WorldGenHelper.TileRunner(ctx, caveX, n, ctx.HashRange(m, 4825, 8, 17), ctx.HashRange(m, 4826, 60, 200), -1, addTile: false, (double)ctx.HashRange(m, 4827, -10, 11) * 0.1, 2.0);
					WorldGenHelper.TileRunner(ctx, caveX, n, ctx.HashRange(m, 4828, 5, 13), ctx.HashRange(m, 4829, 40, 170), -1, addTile: false, (double)ctx.HashRange(m, 4830, -10, 11) * 0.1, 2.0);
					break;
				}
			}
		}
		int flatCaveCount = (int)((double)Main.maxTilesX * 0.0004);
		for (int fi = 0; fi < flatCaveCount; fi++)
		{
			int caveX = ctx.HashRangeSplit(fi, 4799, GenVars.leftBeachEnd + 20, GenVars.rightBeachStart - 19, (int)(Main.maxTilesX * 0.4) + 1, (int)(Main.maxTilesX * 0.6));
			for (int fj = 0; (double)fj < GenVars.worldSurfaceHigh; fj++)
			{
				if (Main.tile[caveX, fj].HasTile)
				{
					WorldGenHelper.TileRunner(ctx, caveX, fj, ctx.HashRange(fi, 4801, 7, 12), ctx.HashRange(fi, 4802, 150, 250), -1, addTile: false, 0.0, 1.0, noYChange: true);
					break;
				}
			}
		}
		double worldScale = (double)Main.maxTilesX / 4200.0;
		for (int ci = 0; (double)ci < 5.0 * worldScale; ci++)
		{
			try
			{
				int rockLayerY = (int)Main.rockLayer;
				int underworldY = Main.maxTilesY - 400;
				if (rockLayerY >= underworldY)
				{
					rockLayerY = underworldY - 1;
				}
				Caverer(ctx.HashRange(ci, 4803, GenVars.surfaceCavesBeachAvoidance2, Main.maxTilesX - GenVars.surfaceCavesBeachAvoidance2), ctx.HashRange(ci, 4804, rockLayerY, underworldY));
			}
			catch
			{
			}
		}
	}

	// REVIEW: ctx.Geometry.Width → Main.maxTilesX for world-scale calculations (vanilla: WorldGen.AddGenPasses "Wavy Caves")
	private void PassWavyCaves(ChunkGenContext ctx)
	{
		if (dontStarveWorldGen)
		{
			double worldScale = (double)Main.maxTilesX / 4200.0;
			worldScale *= worldScale;
			int caveCount = (int)(35.0 * worldScale);
			if (Main.remixWorld)
			{
				caveCount /= 3;
			}
			int prevY = 0;
			int minSpacing = 80;
			for (int i = 0; i < caveCount; i++)
			{
				double progress = (double)i / (double)(caveCount - 1);
				int caveY = ctx.HashRange(i, 4901, (int)Main.worldSurface + 100, Main.UnderworldLayer - 100);
				int attempts = 0;
				while (Math.Abs(caveY - prevY) < minSpacing)
				{
					attempts++;
					if (attempts > 100)
					{
						break;
					}
					caveY = ctx.HashRange(i * 100 + attempts, 4902, (int)Main.worldSurface + 100, Main.UnderworldLayer - 100);
				}
				prevY = caveY;
				int margin = 80;
				int startX = margin + (int)((double)(Main.maxTilesX - margin * 2) * progress);
				try
				{
					WavyCaverer(startX, caveY, 12 + ctx.HashRange(i, 4903, 3, 6), 0.25 + ctx.HashDouble(i, 4904), ctx.HashRange(i, 4905, 300, 500), -1);
				}
				catch
				{
				}
			}
		}
	}

	private void PassGenerateIceBiome(ChunkGenContext ctx)
	{
		GenVars.snowTop = (int)Main.worldSurface;
		int iceBiomeTop = GenVars.lavaLine - ctx.HashRange(0, 4846, 160, 200);
		int iceBiomeBottom = GenVars.lavaLine;
		if (remixWorldGen)
		{
			iceBiomeBottom = Main.maxTilesY - 250;
			iceBiomeTop = iceBiomeBottom - ctx.HashRange(0, 4847, 160, 200);
		}
		int snowLeftBound = GenVars.snowOriginLeft;
		int snowRightBound = GenVars.snowOriginRight;
		int iceDepthOffset = 10;
		for (int i = 0; i <= iceBiomeBottom - 140; i++)
		{
			snowLeftBound += ctx.HashRange(i, 4848, -4, 4);
			snowRightBound += ctx.HashRange(i, 4849, -3, 5);
			if (i > 0)
			{
				snowLeftBound = (snowLeftBound + GenVars.snowMinX[i - 1]) / 2;
				snowRightBound = (snowRightBound + GenVars.snowMaxX[i - 1]) / 2;
			}
			if (GenVars.dungeonSide > 0)
			{
				if (ctx.HashRange(i, 4850, 0, 4) == 0)
				{
					snowLeftBound++;
					snowRightBound++;
				}
			}
			else if (ctx.HashRange(i, 4851, 0, 4) == 0)
			{
				snowLeftBound--;
				snowRightBound--;
			}
			GenVars.snowMinX[i] = snowLeftBound;
			GenVars.snowMaxX[i] = snowRightBound;
			for (int j = snowLeftBound; j < snowRightBound; j++)
			{
				if (i < iceBiomeTop)
				{
					if (Main.tile[j, i].WallType == WallID.DirtUnsafe)
					{
						Main.tile[j, i].WallType = WallID.SnowWallUnsafe;
					}
					switch (Main.tile[j, i].TileType)
					{
					case TileID.Dirt:
					case TileID.Grass:
					case TileID.CorruptGrass:
					case TileID.ClayBlock:
					case TileID.Sand:
						Main.tile[j, i].TileType = TileID.SnowBlock;
						break;
					case TileID.Stone:
						Main.tile[j, i].TileType = TileID.IceBlock;
						break;
					}
				}
				else
				{
					iceDepthOffset += ctx.HashRange(i * 1000 + j, 4858, -3, 4);
					if (ctx.HashRange(i * 1000 + j, 4859, 0, 3) == 0)
					{
						iceDepthOffset += ctx.HashRange(i * 1000 + j, 4860, -4, 5);
						if (ctx.HashRange(i * 1000 + j, 4861, 0, 3) == 0)
						{
							iceDepthOffset += ctx.HashRange(i * 1000 + j, 4862, -6, 7);
						}
					}
					if (iceDepthOffset < 0)
					{
						iceDepthOffset = ctx.HashRange(i * 1000 + j, 4863, 0, 3);
					}
					else if (iceDepthOffset > 50)
					{
						iceDepthOffset = 50 - ctx.HashRange(i * 1000 + j, 4864, 0, 3);
					}
					for (int k = i; k < i + iceDepthOffset; k++)
					{
						if (Main.tile[j, k].WallType == WallID.DirtUnsafe)
						{
							Main.tile[j, k].WallType = WallID.SnowWallUnsafe;
						}
						switch (Main.tile[j, k].TileType)
						{
						case TileID.Dirt:
						case TileID.Grass:
						case TileID.CorruptGrass:
						case TileID.ClayBlock:
						case TileID.Sand:
							Main.tile[j, k].TileType = TileID.SnowBlock;
							break;
						case TileID.Stone:
							Main.tile[j, k].TileType = TileID.IceBlock;
							break;
						}
					}
				}
			}
			if (GenVars.snowBottom < i)
			{
				GenVars.snowBottom = i;
			}
		}
	}

	// REVIEW: ctx.Geometry.Width → Main.maxTilesX for world-scale calculations (vanilla: WorldGen.AddGenPasses "Grass")
	private void PassGrass(ChunkGenContext ctx)
	{
		double grassCount = (double)(Main.maxTilesX * Main.maxTilesY) * 0.002;
		for (int i = 0; (double)i < grassCount; i++)
		{
			int grassX = ctx.HashRange(i * 2, 5026, 1, Main.maxTilesX - 1);
			int grassY = ctx.HashRange(i * 2, 5027, (int)GenVars.worldSurfaceLow, (int)GenVars.worldSurfaceHigh);
			if (grassY >= Main.maxTilesY)
			{
				grassY = Main.maxTilesY - 2;
			}
			if (Main.tile[grassX - 1, grassY].HasTile && Main.tile[grassX - 1, grassY].TileType == TileID.Dirt && Main.tile[grassX + 1, grassY].HasTile && Main.tile[grassX + 1, grassY].TileType == TileID.Dirt && Main.tile[grassX, grassY - 1].HasTile && Main.tile[grassX, grassY - 1].TileType == TileID.Dirt && Main.tile[grassX, grassY + 1].HasTile && Main.tile[grassX, grassY + 1].TileType == TileID.Dirt)
			{
				Tile t0 = Main.tile[grassX, grassY];
				t0.HasTile = true;
				t0.TileType = TileID.Grass;
			}
			grassX = ctx.HashRange(i * 2 + 1, 5028, 1, Main.maxTilesX - 1);
			grassY = ctx.HashRange(i * 2 + 1, 5029, 0, (int)GenVars.worldSurfaceLow);
			if (grassY >= Main.maxTilesY)
			{
				grassY = Main.maxTilesY - 2;
			}
			if (Main.tile[grassX - 1, grassY].HasTile && Main.tile[grassX - 1, grassY].TileType == TileID.Dirt && Main.tile[grassX + 1, grassY].HasTile && Main.tile[grassX + 1, grassY].TileType == TileID.Dirt && Main.tile[grassX, grassY - 1].HasTile && Main.tile[grassX, grassY - 1].TileType == TileID.Dirt && Main.tile[grassX, grassY + 1].HasTile && Main.tile[grassX, grassY + 1].TileType == TileID.Dirt)
			{
				Tile t1 = Main.tile[grassX, grassY];
				t1.HasTile = true;
				t1.TileType = TileID.Grass;
			}
		}
	}

	// REVIEW: ctx.Geometry.Width → Main.maxTilesX for world-scale calculations (vanilla: WorldGen.AddGenPasses "Jungle")
	private void PassJungle(ChunkGenContext ctx)
	{
		double _worldScale = (double)Main.maxTilesX / 4200.0 * 1.5;
		double worldScale = _worldScale;
		Point val = new Point(GenVars.jungleOriginX, (int)((double)Main.maxTilesY + Main.rockLayer) / 2);
		int x = val.X;
		int y = val.Y;
		Point zero = Point.Zero;

		// ApplyRandomMovement(100, 100)
		x += ctx.HashRange(0, 4906, (int)(-100.0 * _worldScale), 1 + (int)(100.0 * _worldScale));
		y += ctx.HashRange(0, 4907, (int)(-100.0 * _worldScale), 1 + (int)(100.0 * _worldScale));
		y = Utils.Clamp(y, (int)Main.rockLayer, Main.maxTilesY);
		zero.X += x;
		zero.Y += y;

		// PlaceFirstPassMud(x, y, 3)
		GenVars.mudWall = true;
		WorldGenHelper.TileRunner(ctx, x, y, ctx.HashRange(0, 4908, (int)(250.0 * _worldScale), (int)(500.0 * _worldScale)), ctx.HashRange(0, 4909, 50, 150), 59, addTile: false, GenVars.dungeonSide * 3);
		GenVars.mudWall = false;

		// PlaceGemsAt(x, y, 63, 2)
		for (int gi = 0; (double)gi < 6.0 * _worldScale; gi++)
		{
			WorldGenHelper.TileRunner(ctx, x + ctx.HashRange(gi, 4910, -(int)(125.0 * _worldScale), (int)(125.0 * _worldScale)), y + ctx.HashRange(gi, 4911, -(int)(125.0 * _worldScale), (int)(125.0 * _worldScale)), ctx.HashRange(gi, 4912, 3, 7), ctx.HashRange(gi, 4913, 3, 8), ctx.HashRange(gi, 4914, 63, 65));
		}

		// ApplyRandomMovement(250, 150)
		x += ctx.HashRange(0, 4915, (int)(-250.0 * _worldScale), 1 + (int)(250.0 * _worldScale));
		y += ctx.HashRange(0, 4916, (int)(-150.0 * _worldScale), 1 + (int)(150.0 * _worldScale));
		y = Utils.Clamp(y, (int)Main.rockLayer, Main.maxTilesY);
		zero.X += x;
		zero.Y += y;

		// PlaceFirstPassMud(x, y, 0)
		GenVars.mudWall = true;
		WorldGenHelper.TileRunner(ctx, x, y, ctx.HashRange(0, 4917, (int)(250.0 * _worldScale), (int)(500.0 * _worldScale)), ctx.HashRange(0, 4918, 50, 150), 59, addTile: false, 0);
		GenVars.mudWall = false;

		// PlaceGemsAt(x, y, 65, 2)
		for (int gi2 = 0; (double)gi2 < 6.0 * _worldScale; gi2++)
		{
			WorldGenHelper.TileRunner(ctx, x + ctx.HashRange(gi2, 4919, -(int)(125.0 * _worldScale), (int)(125.0 * _worldScale)), y + ctx.HashRange(gi2, 4920, -(int)(125.0 * _worldScale), (int)(125.0 * _worldScale)), ctx.HashRange(gi2, 4921, 3, 7), ctx.HashRange(gi2, 4922, 3, 8), ctx.HashRange(gi2, 4923, 65, 67));
		}

		int oldX = x;
		int oldY = y;

		// ApplyRandomMovement(400, 150)
		x += ctx.HashRange(0, 4924, (int)(-400.0 * _worldScale), 1 + (int)(400.0 * _worldScale));
		y += ctx.HashRange(0, 4925, (int)(-150.0 * _worldScale), 1 + (int)(150.0 * _worldScale));
		y = Utils.Clamp(y, (int)Main.rockLayer, Main.maxTilesY);
		zero.X += x;
		zero.Y += y;

		// PlaceFirstPassMud(x, y, -3)
		GenVars.mudWall = true;
		WorldGenHelper.TileRunner(ctx, x, y, ctx.HashRange(0, 4926, (int)(250.0 * _worldScale), (int)(500.0 * _worldScale)), ctx.HashRange(0, 4927, 50, 150), 59, addTile: false, GenVars.dungeonSide * -3);
		GenVars.mudWall = false;

		// PlaceGemsAt(x, y, 67, 2)
		for (int gi3 = 0; (double)gi3 < 6.0 * _worldScale; gi3++)
		{
			WorldGenHelper.TileRunner(ctx, x + ctx.HashRange(gi3, 4928, -(int)(125.0 * _worldScale), (int)(125.0 * _worldScale)), y + ctx.HashRange(gi3, 4929, -(int)(125.0 * _worldScale), (int)(125.0 * _worldScale)), ctx.HashRange(gi3, 4930, 3, 7), ctx.HashRange(gi3, 4931, 3, 8), ctx.HashRange(gi3, 4932, 67, 69));
		}

		x = zero.X / 3;
		y = zero.Y / 3;
		int jungleCaveSize = ctx.HashRange(0, 4933, (int)(400.0 * worldScale), (int)(600.0 * worldScale));
		int jungleBeachMargin = (int)(25.0 * worldScale);
		x = Utils.Clamp(x, GenVars.leftBeachEnd + jungleCaveSize / 2 + jungleBeachMargin, GenVars.rightBeachStart - jungleCaveSize / 2 - jungleBeachMargin);
		GenVars.mudWall = true;
		WorldGenHelper.TileRunner(ctx, x, y, jungleCaveSize, 10000, 59, addTile: false, 0.0, -20.0, noYChange: true);

		// GenerateTunnelToSurface(x, y)
		{
			double tunnelSize = ctx.HashRange(0, 4934, 5, 11);
			Vector2D pos = new Vector2D { X = x, Y = y };
			Vector2D vel = new Vector2D
			{
				X = (double)ctx.HashRange(0, 4935, -10, 11) * 0.1,
				Y = (double)ctx.HashRange(0, 4936, 10, 20) * 0.1
			};
			int branchTimer = 0;
			bool running = true;
			int tunnelStep = 0;
			while (running)
			{
				if (pos.Y < Main.worldSurface)
				{
					if (WorldGen.drunkWorldGen)
						running = false;
					int cx = Utils.Clamp((int)pos.X, 10, Main.maxTilesX - 10);
					int cy = Utils.Clamp((int)pos.Y, 10, Main.maxTilesY - 10);
					if (cy < 5) cy = 5;
					if (Main.tile[cx, cy].WallType == WallID.None && !Main.tile[cx, cy].HasTile && Main.tile[cx, cy - 3].WallType == WallID.None && !Main.tile[cx, cy - 3].HasTile && Main.tile[cx, cy - 1].WallType == WallID.None && !Main.tile[cx, cy - 1].HasTile && Main.tile[cx, cy - 4].WallType == WallID.None && !Main.tile[cx, cy - 4].HasTile && Main.tile[cx, cy - 2].WallType == WallID.None && !Main.tile[cx, cy - 2].HasTile && Main.tile[cx, cy - 5].WallType == WallID.None && !Main.tile[cx, cy - 5].HasTile)
						running = false;
				}
				GenVars.JungleX = (int)pos.X;
				tunnelSize += (double)ctx.HashRange(tunnelStep, 4937, -20, 21) * 0.1;
				if (tunnelSize < 5.0) tunnelSize = 5.0;
				if (tunnelSize > 10.0) tunnelSize = 10.0;
				int x1 = Utils.Clamp((int)(pos.X - tunnelSize * 0.5), 10, Main.maxTilesX - 10);
				int x2 = Utils.Clamp((int)(pos.X + tunnelSize * 0.5), 10, Main.maxTilesX - 10);
				int y1 = Utils.Clamp((int)(pos.Y - tunnelSize * 0.5), 10, Main.maxTilesY - 10);
				int y2 = Utils.Clamp((int)(pos.Y + tunnelSize * 0.5), 10, Main.maxTilesY - 10);
				for (int tk = x1; tk < x2; tk++)
				{
					for (int tl = y1; tl < y2; tl++)
					{
						if (Math.Abs((double)tk - pos.X) + Math.Abs((double)tl - pos.Y) < tunnelSize * 0.5 * (1.0 + (double)ctx.HashRange(tunnelStep * 100 + tk, 4938, -10, 11) * 0.015))
							WorldGenHelper.KillTile(ctx, tk, tl);
					}
				}
				branchTimer++;
				if (branchTimer > 10 && ctx.HashRange(tunnelStep, 4939, 0, 50) < branchTimer)
				{
					branchTimer = 0;
					int bdir = -2;
					if (ctx.HashRange(tunnelStep, 4940, 0, 2) == 0) bdir = 2;
					WorldGenHelper.TileRunner(ctx, (int)pos.X, (int)pos.Y, ctx.HashRange(tunnelStep, 4941, 3, 20), ctx.HashRange(tunnelStep, 4942, 10, 100), -1, addTile: false, bdir);
				}
				pos += vel;
				vel.Y += (double)ctx.HashRange(tunnelStep, 4943, -10, 11) * 0.01;
				if (vel.Y > 0.0) vel.Y = 0.0;
				if (vel.Y < -2.0) vel.Y = -2.0;
				vel.X += (double)ctx.HashRange(tunnelStep, 4944, -10, 11) * 0.1;
				if (pos.X < (double)(x - 200)) vel.X += (double)ctx.HashRange(tunnelStep, 4945, 5, 21) * 0.1;
				if (pos.X > (double)(x + 200)) vel.X -= (double)ctx.HashRange(tunnelStep, 4946, 5, 21) * 0.1;
				if (vel.X > 1.5) vel.X = 1.5;
				if (vel.X < -1.5) vel.X = -1.5;
				tunnelStep++;
			}
		}

		GenVars.mudWall = false;

		// GenerateHolesInMudWalls()
		for (int hi = 0; hi < Main.maxTilesX / 4; hi++)
		{
			int hx = ctx.HashRange(hi, 4947, 20, Main.maxTilesX - 20);
			int hy = ctx.HashRange(hi, 4948, (int)GenVars.worldSurface + 10, Main.UnderworldLayer);
			int hAttempts = 0;
			while (Main.tile[hx, hy].WallType != WallID.JungleUnsafe && Main.tile[hx, hy].WallType != WallID.MudUnsafe)
			{
				hx = ctx.HashRange(hi * 100 + hAttempts, 4949, 20, Main.maxTilesX - 20);
				hy = ctx.HashRange(hi * 100 + hAttempts, 4950, (int)GenVars.worldSurface + 10, Main.UnderworldLayer);
				if (++hAttempts > 50) break;
			}
			if (hAttempts <= 50)
				WorldGenHelper.MudWallRunner(ctx, hx, hy);
		}

		// GenerateFinishingTouches(oldX, oldY)
		{
			int fx = oldX;
			int fy = oldY;
			for (int fi = 0; (double)fi <= 20.0 * worldScale; fi++)
			{
				fx += ctx.HashRange(fi, 4951, (int)(-5.0 * worldScale), (int)(6.0 * worldScale));
				fy += ctx.HashRange(fi, 4952, (int)(-5.0 * worldScale), (int)(6.0 * worldScale));
				WorldGenHelper.TileRunner(ctx, fx, fy, ctx.HashRange(fi, 4953, 40, 100), ctx.HashRange(fi, 4954, 300, 500), 59);
			}
			for (int fj = 0; (double)fj <= 10.0 * worldScale; fj++)
			{
				fx = oldX + ctx.HashRange(fj, 4955, (int)(-600.0 * worldScale), (int)(600.0 * worldScale));
				fy = oldY + ctx.HashRange(fj, 4956, (int)(-200.0 * worldScale), (int)(200.0 * worldScale));
				int fAttempts = 0;
				while (fx < 1 || fx >= Main.maxTilesX - 1 || fy < 1 || fy >= Main.maxTilesY - 1 || Main.tile[fx, fy].TileType != TileID.Mud)
				{
					fx = oldX + ctx.HashRange(fj * 100 + fAttempts, 4957, (int)(-600.0 * worldScale), (int)(600.0 * worldScale));
					fy = oldY + ctx.HashRange(fj * 100 + fAttempts, 4958, (int)(-200.0 * worldScale), (int)(200.0 * worldScale));
					if (++fAttempts > 50) break;
				}
				if (fAttempts > 50) continue;
				for (int fk = 0; (double)fk < 8.0 * worldScale; fk++)
				{
					fx += ctx.HashRange(fj * 10 + fk, 4959, -30, 31);
					fy += ctx.HashRange(fj * 10 + fk, 4960, -30, 31);
					int ftype = -1;
					if (ctx.HashRange(fj * 10 + fk, 4961, 0, 7) == 0) ftype = -2;
					WorldGenHelper.TileRunner(ctx, fx, fy, ctx.HashRange(fj * 10 + fk, 4962, 10, 20), ctx.HashRange(fj * 10 + fk, 4963, 30, 70), ftype);
				}
			}
			for (int fl = 0; (double)fl <= 300.0 * worldScale; fl++)
			{
				fx = oldX + ctx.HashRange(fl, 4964, (int)(-600.0 * worldScale), (int)(600.0 * worldScale));
				fy = oldY + ctx.HashRange(fl, 4965, (int)(-200.0 * worldScale), (int)(200.0 * worldScale));
				int fAttempts2 = 0;
				while (fx < 1 || fx >= Main.maxTilesX - 1 || fy < 1 || fy >= Main.maxTilesY - 1 || Main.tile[fx, fy].TileType != TileID.Mud)
				{
					fx = oldX + ctx.HashRange(fl * 100 + fAttempts2, 4966, (int)(-600.0 * worldScale), (int)(600.0 * worldScale));
					fy = oldY + ctx.HashRange(fl * 100 + fAttempts2, 4967, (int)(-200.0 * worldScale), (int)(200.0 * worldScale));
					if (++fAttempts2 > 50) break;
				}
				if (fAttempts2 > 50) continue;
				WorldGenHelper.TileRunner(ctx, fx, fy, ctx.HashRange(fl, 4968, 4, 10), ctx.HashRange(fl, 4969, 5, 30), 1);
				if (ctx.HashRange(fl, 4970, 0, 4) == 0)
				{
					int ftype2 = ctx.HashRange(fl, 4971, 63, 69);
					WorldGenHelper.TileRunner(ctx, fx + ctx.HashRange(fl, 4972, -1, 2), fy + ctx.HashRange(fl, 4973, -1, 2), ctx.HashRange(fl, 4974, 3, 7), ctx.HashRange(fl, 4975, 4, 8), ftype2);
				}
			}
		}
	}
	private void PassMudCavesToGrass(ChunkGenContext ctx)
	{
		WorldGenHelper.NotTheBees(ctx);
		for (int x = 0; x < ctx.Geometry.Width; x++)
		{
			for (int j = 0; j < Main.maxTilesY; j++)
			{
				if (Main.tile[x, j].HasTile)
				{
					grassSpread = 0;
					WorldGenHelper.SpreadGrass(ctx, x, j, 59, 60);
				}
			}
		}
		SmallConsecutivesFound = 0;
		SmallConsecutivesEliminated = 0;
		for (int k = 10; k < Main.maxTilesX - 10; k++)
		{
			WorldGenHelper.ScanTileColumnAndRemoveClumps(ctx, k);
		}
	}

	private void PassFullDesert(ChunkGenContext ctx)
	{
		Main.tileSolid[484] = false;
		int desertAttempts = 0;
		int desertDirection = GenVars.dungeonSide;
		int halfWorldWidth = Main.maxTilesX / 2;
		int desertOffset = ctx.HashRange(0, 4894, 0, halfWorldWidth) / 8;
		desertOffset += halfWorldWidth / 8;
		int desertCenterX = halfWorldWidth + desertOffset * -desertDirection;
		int placeAttempt = 0;
		// TODO: 原版 Biome.Place 内部用 GenBase._tiles 无边界检查，需要制作无限世界版本
		DesertBiome desertBiome = GenVars.configuration.CreateBiome<DesertBiome>();
		while (!desertBiome.Place(new Point(desertCenterX, (int)GenVars.worldSurfaceHigh + 25), GenVars.structures))
		{
			desertOffset = ctx.HashRange(placeAttempt, 4895, 0, halfWorldWidth) / 2;
			desertOffset += halfWorldWidth / 8;
			desertOffset += ctx.HashRange(placeAttempt, 4896, 0, Math.Max(1, placeAttempt / 12));
			desertCenterX = halfWorldWidth + desertOffset * -desertDirection;
			if (++placeAttempt > Main.maxTilesX / 4)
			{
				desertDirection *= -1;
				placeAttempt = 0;
				desertAttempts++;
				if (desertAttempts >= 2)
				{
					GenVars.skipDesertTileCheck = true;
				}
			}
		}
		if (remixWorldGen)
		{
			for (int x = 50; x < Main.maxTilesX - 50; x++)
			{
				for (int j = (int)Main.rockLayer + ctx.HashRange(x, 4340, -1, 2); j < Main.maxTilesY - 50; j++)
				{
					if ((Main.tile[x, j].TileType == TileID.Sandstone || Main.tile[x, j].TileType == TileID.HardenedSand || Main.tile[x, j].TileType == TileID.Sand) && !WorldGenHelper.SolidTile(ctx, x, j - 1))
					{
						int sandDepth = ctx.HashRange(x * 10000 + j, 4341, 4, 7);
						for (int k = j; k < j + sandDepth && Main.tile[x, k + 1].HasTile && (Main.tile[x, k].TileType == TileID.Sandstone || Main.tile[x, k].TileType == TileID.HardenedSand); k++)
						{
							Main.tile[x, k].TileType = TileID.Sand;
						}
					}
				}
			}
		}
	}

	private void PassFloatingIslands(ChunkGenContext ctx)
	{
		GenVars.numIslandHouses = 0;
		GenVars.skyIslandHouseCount = 0;
		int islandCount = (int)((double)Main.maxTilesX * 0.0008);
		int islandPlaced = 0;
		double totalFeatures = islandCount + GenVars.skyLakes;

		long chunkMinX = ctx.ChunkStartX;
		long chunkMaxX = ctx.ChunkStartX + ctx.Geometry.Width;

		for (int i = 0; (double)i < totalFeatures; i++)
		{
			int searchCounter = Main.maxTilesX;
			while (--searchCounter > 0)
			{
				bool validLocation = true;
				int islandX = ctx.HashRangeSplit(i * 100, 4897, (int)((double)Main.maxTilesX * 0.1), (int)((double)Main.maxTilesX * 0.9), Main.maxTilesX / 2 - 149, Main.maxTilesX / 2 + 150);
				for (int j = 0; j < GenVars.numIslandHouses; j++)
				{
					if (islandX > GenVars.floatingIslandHouseX[j] - 180 && islandX < GenVars.floatingIslandHouseX[j] + 180)
					{
						validLocation = false;
						break;
					}
				}
				if (validLocation)
				{
					// 用 GetWorldSurface 替代扫描 Main.tile 查找地表 Y
					int surfaceY = (int)ctx.GetWorldSurface(islandX);
					if (surfaceY > 0)
					{
						int islandStyle = 0;
						searchCounter = -1;
						int islandAltitude = ctx.HashRange(i * 100 + islandX, 4899, 90, surfaceY - 100);
						islandAltitude = Math.Min(islandAltitude, (int)GenVars.worldSurfaceLow - 50);

						// 注册世界级特征（浮空岛约 80-150 格宽）
						const int islandBoundingRadius = 150;
						FeatureRegistry.Register(new WorldFeature("FloatingIslands", islandX, islandBoundingRadius));

						// chunk 过滤：只对与当前 chunk 重叠的浮空岛执行 Place
						long featureMinX = islandX - islandBoundingRadius;
						long featureMaxX = islandX + islandBoundingRadius;
						bool overlapsChunk = featureMinX <= chunkMaxX && featureMaxX >= chunkMinX;

						if (overlapsChunk)
						{
							if (islandPlaced >= islandCount)
							{
								GenVars.skyLake[GenVars.numIslandHouses] = true;
								CloudLake(islandX, islandAltitude);
							}
							else
							{
								GenVars.skyLake[GenVars.numIslandHouses] = false;
								if (drunkWorldGen && !remixWorldGen)
								{
									if (ctx.HashRange(i * 100 + islandX, 4900, 0, 2) == 0)
									{
										islandStyle = 3;
										SnowCloudIsland(islandX, islandAltitude);
									}
									else
									{
										islandStyle = 1;
										DesertCloudIsland(islandX, islandAltitude);
									}
								}
								else
								{
									if (remixWorldGen && drunkWorldGen)
									{
										islandStyle = ((GenVars.crimsonLeft && islandX < Main.maxTilesX / 2) ? 5 : ((GenVars.crimsonLeft || islandX <= Main.maxTilesX / 2) ? 4 : 5));
									}
									else if (getGoodWorldGen || remixWorldGen)
									{
										islandStyle = ((!crimson) ? 4 : 5);
									}
									else if (Main.tenthAnniversaryWorld)
									{
										islandStyle = 6;
									}
									CloudIsland(islandX, islandAltitude);
								}
							}
						}

						GenVars.floatingIslandHouseX[GenVars.numIslandHouses] = islandX;
						GenVars.floatingIslandHouseY[GenVars.numIslandHouses] = islandAltitude;
						GenVars.floatingIslandStyle[GenVars.numIslandHouses] = islandStyle;
						GenVars.numIslandHouses++;
						islandPlaced++;
					}
				}
			}
		}
	}

	private void PassMushroomPatches(ChunkGenContext ctx)
	{
		if (remixWorldGen)
		{
			for (int x = 10; x < Main.maxTilesX - 10; x++)
			{
				long globalX = ctx.ChunkStartX + x;
				for (int j = Main.maxTilesY + ctx.HashRange(globalX, 4350, 0, 3) - 350; j < Main.maxTilesY - 10; j++)
				{
					if (Main.tile[x, j].TileType == TileID.Dirt)
					{
						Main.tile[x, j].TileType = TileID.Mud;
					}
				}
			}
		}
		double mushroomCount = (double)Main.maxTilesX / 700.0;
		if (mushroomCount > (double)GenVars.maxMushroomBiomes)
		{
			mushroomCount = GenVars.maxMushroomBiomes;
		}
		for (int k = 0; (double)k < mushroomCount; k++)
		{
			int attemptCount = 0;
			bool tooClose = true;
			while (tooClose)
			{
				int patchX = ctx.HashRange(k * 100 + attemptCount, 4351, (int)((double)Main.maxTilesX * 0.2), (int)((double)Main.maxTilesX * 0.8));
				if (attemptCount > Main.maxTilesX / 4)
				{
					patchX = ctx.HashRange(k * 100 + attemptCount, 4352, (int)((double)Main.maxTilesX * 0.25), (int)((double)Main.maxTilesX * 0.975));
				}
				int patchY = ((!remixWorldGen) ? ctx.HashRange(k * 100 + attemptCount, 4353, (int)Main.rockLayer + 50, Main.maxTilesY - 300) : ctx.HashRange(k * 100 + attemptCount, 4354, (int)Main.worldSurface + 50, (int)Main.rockLayer - 50));
				tooClose = false;
				int checkRadius = 100;
				int minSpacing = 500;
				for (int l = patchX - checkRadius; l < patchX + checkRadius; l += 3)
				{
					for (int m = patchY - checkRadius; m < patchY + checkRadius; m += 3)
					{
						if (WorldGenHelper.InWorld(ctx, l, m))
						{
							if (Main.tile[l, m].TileType == TileID.SnowBlock || Main.tile[l, m].TileType == TileID.IceBlock || Main.tile[l, m].TileType == TileID.BreakableIce || Main.tile[l, m].TileType == TileID.JungleGrass || Main.tile[l, m].TileType == TileID.Granite || Main.tile[l, m].TileType == TileID.Marble)
							{
								tooClose = true;
								break;
							}
							if (GenVars.UndergroundDesertLocation.Contains(new Point(l, m)))
							{
								tooClose = true;
								break;
							}
						}
						else
						{
							tooClose = true;
						}
					}
				}
				if (!tooClose)
				{
					for (int n = 0; n < GenVars.numMushroomBiomes; n++)
					{
						if (Vector2D.Distance(GenVars.mushroomBiomesPosition[n].ToVector2D(), new Vector2D((double)patchX, (double)patchY)) < (double)minSpacing)
						{
							tooClose = true;
						}
					}
				}
				if (!tooClose && GenVars.numMushroomBiomes < GenVars.maxMushroomBiomes)
				{
					WorldGenHelper.ShroomPatch(ctx, patchX, patchY);
					for (int subPatchIdx = 0; subPatchIdx < 5; subPatchIdx++)
					{
						int subX = patchX + ctx.HashRange(k * 100 + subPatchIdx, 4355, -40, 41);
						int subY = patchY + ctx.HashRange(k * 100 + subPatchIdx, 4356, -40, 41);
						WorldGenHelper.ShroomPatch(ctx, subX, subY);
					}
					GenVars.mushroomBiomesPosition[GenVars.numMushroomBiomes].X = patchX;
					GenVars.mushroomBiomesPosition[GenVars.numMushroomBiomes].Y = patchY;
					GenVars.numMushroomBiomes++;
				}
				attemptCount++;
				if (attemptCount > Main.maxTilesX / 2)
				{
					break;
				}
			}
		}
		for (int scanX = 0; scanX < ctx.Geometry.Width; scanX++)
		{
			for (int scanY = (int)Main.worldSurface; scanY < Main.maxTilesY; scanY++)
			{
				if (WorldGenHelper.InWorld(ctx, scanX, scanY, 50) && Main.tile[scanX, scanY].HasTile)
				{
					grassSpread = 0;
					WorldGenHelper.SpreadGrass(ctx, scanX, scanY, 59, 70, repeat: false);
				}
			}
		}
		for (int grassScanX = 0; grassScanX < ctx.Geometry.Width; grassScanX++)
		{
			long globalX2 = ctx.ChunkStartX + grassScanX;
			for (int grassScanY = (int)Main.worldSurface; grassScanY < Main.maxTilesY; grassScanY++)
			{
				if (Main.tile[grassScanX, grassScanY].HasTile && Main.tile[grassScanX, grassScanY].TileType == TileID.MushroomGrass)
				{
					int type = 59;
					for (int neighborX = grassScanX - 1; neighborX <= grassScanX + 1; neighborX++)
					{
						for (int neighborY = grassScanY - 1; neighborY <= grassScanY + 1; neighborY++)
						{
							if (Main.tile[neighborX, neighborY].HasTile)
							{
								if (!Main.tile[neighborX - 1, neighborY].HasTile && !Main.tile[neighborX + 1, neighborY].HasTile)
								{
									WorldGenHelper.KillTile(ctx, neighborX, neighborY);
								}
								else if (!Main.tile[neighborX, neighborY - 1].HasTile && !Main.tile[neighborX, neighborY + 1].HasTile)
								{
									WorldGenHelper.KillTile(ctx, neighborX, neighborY);
								}
							}
							else if (Main.tile[neighborX - 1, neighborY].HasTile && Main.tile[neighborX + 1, neighborY].HasTile)
							{
								WorldGenHelper.PlaceTile(ctx, neighborX, neighborY, type);
								if (Main.tile[neighborX - 1, grassScanY].TileType == TileID.MushroomGrass)
								{
									Main.tile[neighborX - 1, grassScanY].TileType = TileID.Mud;
								}
								if (Main.tile[neighborX + 1, grassScanY].TileType == TileID.MushroomGrass)
								{
									Main.tile[neighborX + 1, grassScanY].TileType = TileID.Mud;
								}
							}
							else if (Main.tile[neighborX, neighborY - 1].HasTile && Main.tile[neighborX, neighborY + 1].HasTile)
							{
								WorldGenHelper.PlaceTile(ctx, neighborX, neighborY, type);
								if (Main.tile[neighborX, grassScanY - 1].TileType == TileID.MushroomGrass)
								{
									Main.tile[neighborX, grassScanY - 1].TileType = TileID.Mud;
								}
								if (Main.tile[neighborX, grassScanY + 1].TileType == TileID.MushroomGrass)
								{
									Main.tile[neighborX, grassScanY + 1].TileType = TileID.Mud;
								}
							}
						}
					}
					if (ctx.HashRange(globalX2 * 10000 + grassScanY, 4357, 0, 4) == 0)
					{
						int mx = grassScanX + ctx.HashRange(globalX2 * 10000 + grassScanY, 4358, -20, 21);
						int my = grassScanY + ctx.HashRange(globalX2 * 10000 + grassScanY, 4359, -20, 21);
						if (WorldGenHelper.InWorld(ctx, mx, my) && Main.tile[mx, my].TileType == TileID.Mud)
						{
							Main.tile[mx, my].TileType = TileID.MushroomGrass;
						}
					}
				}
			}
		}
	}

	private void PassMarble(ChunkGenContext ctx)
	{
		// TODO: 原版使用 passConfig.Get<WorldGenRange>("Count") 按 WorldArea 缩放，默认 Min=4, Max=8
		int marbleCount = ctx.HashRange(0, 5501, 4, 9);
		double marbleSlotWidth = (double)(Main.maxTilesX - 160) / (double)marbleCount;
		int marbleAttempt = 0;
		int marblePlaced = 0;
		while (marblePlaced < marbleCount)
		{
			double marbleProgress = (double)marblePlaced / (double)marbleCount;
			Point val = RandomRectanglePoint((int)(marbleProgress * (double)(Main.maxTilesX - 160)) + 80, (int)GenVars.rockLayer + 20, (int)marbleSlotWidth, Main.maxTilesY - ((int)GenVars.rockLayer + 40) - 200);
			if (remixWorldGen)
			{
				val = RandomRectanglePoint((int)(marbleProgress * (double)(Main.maxTilesX - 160)) + 80, (int)GenVars.worldSurface + 100, (int)marbleSlotWidth, (int)GenVars.rockLayer - (int)GenVars.worldSurface - 100);
			}
			// 原版拒绝采样 → HashRangeSplit
			val.X = ctx.HashRangeSplit(marblePlaced * 100 + marbleAttempt, 5030, beachDistance, Main.maxTilesX - beachDistance, (int)(Main.maxTilesX * 0.45) + 1, (int)(Main.maxTilesX * 0.55));
			marbleAttempt++;
			// 无限世界改造：使用 WorldGenHelper.PlaceMarbleBiome 替代原版 MarbleBiome.Place
			if (WorldGenHelper.PlaceMarbleBiome(ctx, val))
			{
				marblePlaced++;
				marbleAttempt = 0;
			}
			else if (marbleAttempt > Main.maxTilesX * 10)
			{
				marbleCount = marblePlaced;
				marblePlaced++;
				marbleAttempt = 0;
			}
		}
	}

	private void PassGranite(ChunkGenContext ctx)
	{
		// TODO: 原版使用 passConfig.Get<WorldGenRange>("Count") 按 WorldWidth 缩放，默认 Min=4, Max=8
		int graniteCount = ctx.HashRange(0, 5502, 4, 9);
		double graniteSlotWidth = (double)(Main.maxTilesX - 200) / (double)graniteCount;
		int granitePlaced = 0;
		int graniteAttempt = 0;
		while (granitePlaced < graniteCount)
		{
			double graniteProgress = (double)granitePlaced / (double)graniteCount;
			Point val = RandomRectanglePoint((int)(graniteProgress * (double)(Main.maxTilesX - 200)) + 100, (int)GenVars.rockLayer + 20, (int)graniteSlotWidth, Main.maxTilesY - ((int)GenVars.rockLayer + 40) - 200);
			if (remixWorldGen)
			{
				val = RandomRectanglePoint((int)(graniteProgress * (double)(Main.maxTilesX - 200)) + 100, (int)GenVars.worldSurface + 100, (int)graniteSlotWidth, (int)GenVars.rockLayer - (int)GenVars.worldSurface - 100);
			}
			// 原版拒绝采样 → HashRangeSplit
			val.X = ctx.HashRangeSplit(granitePlaced * 100 + graniteAttempt, 5031, beachDistance, Main.maxTilesX - beachDistance, (int)(Main.maxTilesX * 0.45) + 1, (int)(Main.maxTilesX * 0.55));
			graniteAttempt++;
			if (WorldGenHelper.GraniteCanPlace(val))
			{
				// 无限世界改造：使用 WorldGenHelper.PlaceGraniteBiome 替代原版 GraniteBiome.Place
				if (WorldGenHelper.PlaceGraniteBiome(ctx, val))
				{
					granitePlaced++;
					graniteAttempt = 0;
				}
			}
			else if (graniteAttempt > Main.maxTilesX * 10)
			{
				graniteCount = granitePlaced;
				granitePlaced++;
				graniteAttempt = 0;
			}
		}
	}

	private void PassDirtToMud(ChunkGenContext ctx)
	{
		double mudConversionCount = (double)(Main.maxTilesX * Main.maxTilesY) * 0.001;
		for (int i = 0; (double)i < mudConversionCount; i++)
		{
			if (remixWorldGen)
			{
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(i * 2, 5032, 0, Main.maxTilesX), ctx.HashRange(i * 2, 5033, (int)Main.worldSurface, (int)GenVars.rockLayerLow), ctx.HashRange(i * 2, 5034, 2, 6), ctx.HashRange(i * 2, 5035, 2, 40), 59, addTile: false, 0.0, 0.0, noYChange: false, overRide: true, 53);
			}
			else
			{
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(i * 2 + 1, 5036, 0, Main.maxTilesX), ctx.HashRange(i * 2 + 1, 5037, (int)GenVars.rockLayerLow, Main.maxTilesY), ctx.HashRange(i * 2 + 1, 5038, 2, 6), ctx.HashRange(i * 2 + 1, 5039, 2, 40), 59, addTile: false, 0.0, 0.0, noYChange: false, overRide: true, 53);
			}
		}
	}

	private void PassSilt(ChunkGenContext ctx)
	{
		for (int i = 0; i < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 0.0001); i++)
		{
			int siltX = ctx.HashRange(i, 4360, 0, Main.maxTilesX);
			int siltY = ctx.HashRange(i, 4361, (int)GenVars.rockLayerHigh, Main.maxTilesY);
			if (remixWorldGen)
			{
				siltY = ctx.HashRange(i, 4362, (int)Main.worldSurface, (int)Main.rockLayer);
			}
			if (Main.tile[siltX, siltY].WallType != WallID.Sandstone && Main.tile[siltX, siltY].WallType != WallID.HardenedSand)
			{
				WorldGenHelper.TileRunner(ctx, siltX, siltY, ctx.HashRange(i, 4363, 5, 12), ctx.HashRange(i, 4364, 15, 50), 123);
			}
		}
		for (int j = 0; j < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 0.0005); j++)
		{
			int smallSiltX = ctx.HashRange(j, 4365, 0, Main.maxTilesX);
			int smallSiltY = ctx.HashRange(j, 4366, (int)GenVars.rockLayerHigh, Main.maxTilesY);
			if (remixWorldGen)
			{
				smallSiltY = ctx.HashRange(j, 4367, (int)Main.worldSurface, (int)Main.rockLayer);
			}
			if (Main.tile[smallSiltX, smallSiltY].WallType != WallID.Sandstone && Main.tile[smallSiltX, smallSiltY].WallType != WallID.HardenedSand)
			{
				WorldGenHelper.TileRunner(ctx, smallSiltX, smallSiltY, ctx.HashRange(j, 4368, 2, 5), ctx.HashRange(j, 4369, 2, 5), 123);
			}
		}
	}

	private void PassShinies(ChunkGenContext ctx)
	{
		if (remixWorldGen)
		{
			for (int i = 0; i < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 6E-05); i++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(i, 4400, 0, 2) == 0)
					{
						GenVars.copper = 7;
					}
					else
					{
						GenVars.copper = 166;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(i, 4401, 0, Main.maxTilesX), ctx.HashRange(i, 4402, (int)GenVars.worldSurfaceLow, (int)GenVars.worldSurfaceHigh), ctx.HashRange(i, 4403, 3, 6), ctx.HashRange(i, 4404, 2, 6), GenVars.copper);
			}
			for (int j = 0; j < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 8E-05); j++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(j, 4405, 0, 2) == 0)
					{
						GenVars.copper = 7;
					}
					else
					{
						GenVars.copper = 166;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(j, 4406, 0, Main.maxTilesX), ctx.HashRange(j, 4407, (int)GenVars.worldSurfaceHigh, (int)GenVars.rockLayerHigh), ctx.HashRange(j, 4408, 3, 7), ctx.HashRange(j, 4409, 3, 7), GenVars.copper);
			}
			for (int k = 0; k < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 0.0002); k++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(k, 4410, 0, 2) == 0)
					{
						GenVars.copper = 7;
					}
					else
					{
						GenVars.copper = 166;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(k, 4411, 0, Main.maxTilesX), ctx.HashRange(k, 4412, (int)GenVars.rockLayerLow, Main.maxTilesY), ctx.HashRange(k, 4413, 4, 9), ctx.HashRange(k, 4414, 4, 8), GenVars.copper);
			}
			for (int l = 0; l < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 3E-05); l++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(l, 4415, 0, 2) == 0)
					{
						GenVars.iron = 6;
					}
					else
					{
						GenVars.iron = 167;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(l, 4416, 0, Main.maxTilesX), ctx.HashRange(l, 4417, (int)GenVars.worldSurfaceLow, (int)GenVars.worldSurfaceHigh), ctx.HashRange(l, 4418, 3, 7), ctx.HashRange(l, 4419, 2, 5), GenVars.iron);
			}
			for (int m = 0; m < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 8E-05); m++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(m, 4420, 0, 2) == 0)
					{
						GenVars.iron = 6;
					}
					else
					{
						GenVars.iron = 167;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(m, 4421, 0, Main.maxTilesX), ctx.HashRange(m, 4422, (int)GenVars.worldSurfaceHigh, (int)GenVars.rockLayerHigh), ctx.HashRange(m, 4423, 3, 6), ctx.HashRange(m, 4424, 3, 6), GenVars.iron);
			}
			for (int n = 0; n < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 0.0002); n++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(n, 4425, 0, 2) == 0)
					{
						GenVars.iron = 6;
					}
					else
					{
						GenVars.iron = 167;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(n, 4426, 0, Main.maxTilesX), ctx.HashRange(n, 4427, (int)GenVars.rockLayerLow, Main.maxTilesY), ctx.HashRange(n, 4428, 4, 9), ctx.HashRange(n, 4429, 4, 8), GenVars.iron);
			}
			for (int si = 0; si < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 2.6E-05); si++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(si, 4430, 0, 2) == 0)
					{
						GenVars.silver = 9;
					}
					else
					{
						GenVars.silver = 168;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(si, 4431, 0, Main.maxTilesX), ctx.HashRange(si, 4432, (int)Main.rockLayer - 100, Main.maxTilesY - 250), ctx.HashRange(si, 4433, 3, 6), ctx.HashRange(si, 4434, 3, 6), GenVars.silver);
			}
			for (int si2 = 0; si2 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 0.00015); si2++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(si2, 4435, 0, 2) == 0)
					{
						GenVars.silver = 9;
					}
					else
					{
						GenVars.silver = 168;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(si2, 4436, 0, Main.maxTilesX), ctx.HashRange(si2, 4437, (int)Main.worldSurface, (int)Main.rockLayer), ctx.HashRange(si2, 4438, 4, 9), ctx.HashRange(si2, 4439, 4, 8), GenVars.silver);
			}
			for (int si3 = 0; si3 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 0.00017); si3++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(si3, 4440, 0, 2) == 0)
					{
						GenVars.silver = 9;
					}
					else
					{
						GenVars.silver = 168;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(si3, 4441, 0, Main.maxTilesX), ctx.HashRange(si3, 4442, 0, (int)GenVars.worldSurfaceLow), ctx.HashRange(si3, 4443, 4, 9), ctx.HashRange(si3, 4444, 4, 8), GenVars.silver);
			}
			for (int gi = 0; gi < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 0.00012); gi++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(gi, 4445, 0, 2) == 0)
					{
						GenVars.gold = 8;
					}
					else
					{
						GenVars.gold = 169;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(gi, 4446, 0, Main.maxTilesX), ctx.HashRange(gi, 4447, (int)Main.worldSurface, (int)Main.rockLayer), ctx.HashRange(gi, 4448, 4, 8), ctx.HashRange(gi, 4449, 4, 8), GenVars.gold);
			}
			for (int gi2 = 0; gi2 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 0.00012); gi2++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(gi2, 4450, 0, 2) == 0)
					{
						GenVars.gold = 8;
					}
					else
					{
						GenVars.gold = 169;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(gi2, 4451, 0, Main.maxTilesX), ctx.HashRange(gi2, 4452, 0, (int)GenVars.worldSurfaceLow - 20), ctx.HashRange(gi2, 4453, 4, 8), ctx.HashRange(gi2, 4454, 4, 8), GenVars.gold);
			}
			if (drunkWorldGen)
			{
				for (int di = 0; di < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 2.25E-05 / 2.0); di++)
				{
					WorldGenHelper.TileRunner(ctx, ctx.HashRange(di, 4455, 0, Main.maxTilesX), ctx.HashRange(di, 4456, (int)Main.rockLayer, Main.maxTilesY), ctx.HashRange(di, 4457, 3, 6), ctx.HashRange(di, 4458, 4, 8), 204);
				}
				for (int di2 = 0; di2 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 2.25E-05 / 2.0); di2++)
				{
					WorldGenHelper.TileRunner(ctx, ctx.HashRange(di2, 4459, 0, Main.maxTilesX), ctx.HashRange(di2, 4460, (int)Main.rockLayer, Main.maxTilesY), ctx.HashRange(di2, 4461, 3, 6), ctx.HashRange(di2, 4462, 4, 8), 22);
				}
			}
			if (crimson)
			{
				for (int ci = 0; ci < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 4.25E-05); ci++)
				{
					WorldGenHelper.TileRunner(ctx, ctx.HashRange(ci, 4463, 0, Main.maxTilesX), ctx.HashRange(ci, 4464, (int)Main.worldSurface, (int)Main.rockLayer), ctx.HashRange(ci, 4465, 3, 6), ctx.HashRange(ci, 4466, 4, 8), 204);
				}
			}
			else
			{
				for (int ci2 = 0; ci2 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 4.25E-05); ci2++)
				{
					WorldGenHelper.TileRunner(ctx, ctx.HashRange(ci2, 4467, 0, Main.maxTilesX), ctx.HashRange(ci2, 4468, (int)Main.worldSurface, (int)Main.rockLayer), ctx.HashRange(ci2, 4469, 3, 6), ctx.HashRange(ci2, 4470, 4, 8), 22);
				}
			}
		}
		else
		{
			for (int ci3 = 0; ci3 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 6E-05); ci3++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(ci3, 4471, 0, 2) == 0)
					{
						GenVars.copper = 7;
					}
					else
					{
						GenVars.copper = 166;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(ci3, 4472, 0, Main.maxTilesX), ctx.HashRange(ci3, 4473, (int)GenVars.worldSurfaceLow, (int)GenVars.worldSurfaceHigh), ctx.HashRange(ci3, 4474, 3, 6), ctx.HashRange(ci3, 4475, 2, 6), GenVars.copper);
			}
			for (int ci4 = 0; ci4 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 8E-05); ci4++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(ci4, 4476, 0, 2) == 0)
					{
						GenVars.copper = 7;
					}
					else
					{
						GenVars.copper = 166;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(ci4, 4477, 0, Main.maxTilesX), ctx.HashRange(ci4, 4478, (int)GenVars.worldSurfaceHigh, (int)GenVars.rockLayerHigh), ctx.HashRange(ci4, 4479, 3, 7), ctx.HashRange(ci4, 4480, 3, 7), GenVars.copper);
			}
			for (int ci5 = 0; ci5 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 0.0002); ci5++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(ci5, 4481, 0, 2) == 0)
					{
						GenVars.copper = 7;
					}
					else
					{
						GenVars.copper = 166;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(ci5, 4482, 0, Main.maxTilesX), ctx.HashRange(ci5, 4483, (int)GenVars.rockLayerLow, Main.maxTilesY), ctx.HashRange(ci5, 4484, 4, 9), ctx.HashRange(ci5, 4485, 4, 8), GenVars.copper);
			}
			for (int ii = 0; ii < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 3E-05); ii++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(ii, 4486, 0, 2) == 0)
					{
						GenVars.iron = 6;
					}
					else
					{
						GenVars.iron = 167;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(ii, 4487, 0, Main.maxTilesX), ctx.HashRange(ii, 4488, (int)GenVars.worldSurfaceLow, (int)GenVars.worldSurfaceHigh), ctx.HashRange(ii, 4489, 3, 7), ctx.HashRange(ii, 4490, 2, 5), GenVars.iron);
			}
			for (int ii2 = 0; ii2 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 8E-05); ii2++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(ii2, 4491, 0, 2) == 0)
					{
						GenVars.iron = 6;
					}
					else
					{
						GenVars.iron = 167;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(ii2, 4492, 0, Main.maxTilesX), ctx.HashRange(ii2, 4493, (int)GenVars.worldSurfaceHigh, (int)GenVars.rockLayerHigh), ctx.HashRange(ii2, 4494, 3, 6), ctx.HashRange(ii2, 4495, 3, 6), GenVars.iron);
			}
			for (int ii3 = 0; ii3 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 0.0002); ii3++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(ii3, 4496, 0, 2) == 0)
					{
						GenVars.iron = 6;
					}
					else
					{
						GenVars.iron = 167;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(ii3, 4497, 0, Main.maxTilesX), ctx.HashRange(ii3, 4498, (int)GenVars.rockLayerLow, Main.maxTilesY), ctx.HashRange(ii3, 4499, 4, 9), ctx.HashRange(ii3, 4500, 4, 8), GenVars.iron);
			}
			for (int si4 = 0; si4 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 2.6E-05); si4++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(si4, 4501, 0, 2) == 0)
					{
						GenVars.silver = 9;
					}
					else
					{
						GenVars.silver = 168;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(si4, 4502, 0, Main.maxTilesX), ctx.HashRange(si4, 4503, (int)GenVars.worldSurfaceHigh, (int)GenVars.rockLayerHigh), ctx.HashRange(si4, 4504, 3, 6), ctx.HashRange(si4, 4505, 3, 6), GenVars.silver);
			}
			for (int si5 = 0; si5 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 0.00015); si5++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(si5, 4506, 0, 2) == 0)
					{
						GenVars.silver = 9;
					}
					else
					{
						GenVars.silver = 168;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(si5, 4507, 0, Main.maxTilesX), ctx.HashRange(si5, 4508, (int)GenVars.rockLayerLow, Main.maxTilesY), ctx.HashRange(si5, 4509, 4, 9), ctx.HashRange(si5, 4510, 4, 8), GenVars.silver);
			}
			for (int si6 = 0; si6 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 0.00017); si6++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(si6, 4511, 0, 2) == 0)
					{
						GenVars.silver = 9;
					}
					else
					{
						GenVars.silver = 168;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(si6, 4512, 0, Main.maxTilesX), ctx.HashRange(si6, 4513, 0, (int)GenVars.worldSurfaceLow), ctx.HashRange(si6, 4514, 4, 9), ctx.HashRange(si6, 4515, 4, 8), GenVars.silver);
			}
			for (int gi3 = 0; gi3 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 0.00012); gi3++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(gi3, 4516, 0, 2) == 0)
					{
						GenVars.gold = 8;
					}
					else
					{
						GenVars.gold = 169;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(gi3, 4517, 0, Main.maxTilesX), ctx.HashRange(gi3, 4518, (int)GenVars.rockLayerLow, Main.maxTilesY), ctx.HashRange(gi3, 4519, 4, 8), ctx.HashRange(gi3, 4520, 4, 8), GenVars.gold);
			}
			for (int gi4 = 0; gi4 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 0.00012); gi4++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(gi4, 4521, 0, 2) == 0)
					{
						GenVars.gold = 8;
					}
					else
					{
						GenVars.gold = 169;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(gi4, 4522, 0, Main.maxTilesX), ctx.HashRange(gi4, 4523, 0, (int)GenVars.worldSurfaceLow - 20), ctx.HashRange(gi4, 4524, 4, 8), ctx.HashRange(gi4, 4525, 4, 8), GenVars.gold);
			}
			if (drunkWorldGen)
			{
				for (int di3 = 0; di3 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 2.25E-05 / 2.0); di3++)
				{
					WorldGenHelper.TileRunner(ctx, ctx.HashRange(di3, 4526, 0, Main.maxTilesX), ctx.HashRange(di3, 4527, (int)Main.rockLayer, Main.maxTilesY), ctx.HashRange(di3, 4528, 3, 6), ctx.HashRange(di3, 4529, 4, 8), 204);
				}
				for (int di4 = 0; di4 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 2.25E-05 / 2.0); di4++)
				{
					WorldGenHelper.TileRunner(ctx, ctx.HashRange(di4, 4530, 0, Main.maxTilesX), ctx.HashRange(di4, 4531, (int)Main.rockLayer, Main.maxTilesY), ctx.HashRange(di4, 4532, 3, 6), ctx.HashRange(di4, 4533, 4, 8), 22);
				}
			}
			if (crimson)
			{
				for (int ci6 = 0; ci6 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 2.25E-05); ci6++)
				{
					WorldGenHelper.TileRunner(ctx, ctx.HashRange(ci6, 4534, 0, Main.maxTilesX), ctx.HashRange(ci6, 4535, (int)Main.rockLayer, Main.maxTilesY), ctx.HashRange(ci6, 4536, 3, 6), ctx.HashRange(ci6, 4537, 4, 8), 204);
				}
			}
			else
			{
				for (int ci7 = 0; ci7 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 2.25E-05); ci7++)
				{
					WorldGenHelper.TileRunner(ctx, ctx.HashRange(ci7, 4538, 0, Main.maxTilesX), ctx.HashRange(ci7, 4539, (int)Main.rockLayer, Main.maxTilesY), ctx.HashRange(ci7, 4540, 3, 6), ctx.HashRange(ci7, 4541, 4, 8), 22);
				}
			}
		}
	}

	private void PassWebs(ChunkGenContext ctx)
	{
		for (int i = 0; i < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 0.0006); i++)
		{
			int j = ctx.HashRange(i, 4550, 20, Main.maxTilesX - 20);
			int caveY = ctx.HashRange(i, 4551, (int)GenVars.worldSurfaceHigh, Main.maxTilesY - 20);
			if (i < GenVars.numMCaves)
			{
				j = GenVars.mCaveX[i];
				caveY = GenVars.mCaveY[i];
			}
			if (!Main.tile[j, caveY].HasTile && ((double)caveY > Main.worldSurface || Main.tile[j, caveY].WallType > WallID.None))
			{
				while (!Main.tile[j, caveY].HasTile && caveY > (int)GenVars.worldSurfaceLow)
				{
					caveY--;
				}
				caveY++;
				int scanDir = 1;
				if (ctx.HashRange(i, 4552, 0, 2) == 0)
				{
					scanDir = -1;
				}
				for (; !Main.tile[j, caveY].HasTile && j > 10 && j < Main.maxTilesX - 10; j += scanDir)
				{
				}
				j -= scanDir;
				if ((double)caveY > Main.worldSurface || Main.tile[j, caveY].WallType > WallID.None)
				{
					WorldGenHelper.TileRunner(ctx, j, caveY, ctx.HashRange(i, 4553, 4, 11), ctx.HashRange(i, 4554, 2, 4), 51, addTile: true, scanDir, -1.0, noYChange: false, overRide: false);
				}
			}
		}
	}

	private void PassUnderworld(ChunkGenContext ctx)
	{
		// 地狱地表曲线：使用 globalX 确定性哈希保证跨 chunk 连续性
		int hellSurfaceY = Main.maxTilesY - ctx.HashRange(ctx.ChunkStartX, 4560, 150, 190);
		for (int x = 0; x < ctx.Geometry.Width; x++)
		{
			long globalX = ctx.ChunkStartX + x;
			hellSurfaceY += ctx.HashRange(globalX, 4561, -3, 4);
			if (hellSurfaceY < Main.maxTilesY - 190)
			{
				hellSurfaceY = Main.maxTilesY - 190;
			}
			if (hellSurfaceY > Main.maxTilesY - 160)
			{
				hellSurfaceY = Main.maxTilesY - 160;
			}
			for (int j = hellSurfaceY - 20 - ctx.HashRange(globalX, 4562, 0, 3); j < Main.maxTilesY; j++)
			{
				if (j >= hellSurfaceY)
				{
					Tile t2 = Main.tile[x,  j];
					t2.HasTile = false;
					t2.LiquidType = LiquidID.Water;
					t2.LiquidAmount = 0;
				}
				else
				{
					Main.tile[x, j].TileType = TileID.Ash;
				}
			}
		}
		// 岩浆层曲线
		int lavaLineY = Main.maxTilesY - ctx.HashRange(ctx.ChunkStartX, 4563, 40, 70);
		for (int k = 10; k < Main.maxTilesX - 10; k++)
		{
			long globalK = ctx.ChunkStartX + k;
			lavaLineY += ctx.HashRange(globalK, 4564, -10, 11);
			if (lavaLineY > Main.maxTilesY - 60)
			{
				lavaLineY = Main.maxTilesY - 60;
			}
			if (lavaLineY < Main.maxTilesY - 100)
			{
				lavaLineY = Main.maxTilesY - 120;
			}
			for (int l = lavaLineY; l < Main.maxTilesY - 10; l++)
			{
				if (!Main.tile[k, l].HasTile)
				{
					Tile t3 = Main.tile[k,  l];
					t3.LiquidType = LiquidID.Lava;
					t3.LiquidAmount = byte.MaxValue;
				}
			}
		}
		for (int m = 0; m < ctx.Geometry.Width; m++)
		{
			long globalM = ctx.ChunkStartX + m;
			if (ctx.HashRange(globalM, 4565, 0, 50) == 0)
			{
				int hellHouseY = Main.maxTilesY - 65;
				while (!Main.tile[m, hellHouseY].HasTile && hellHouseY > Main.maxTilesY - 135)
				{
					hellHouseY--;
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(globalM, 4566, 0, Main.maxTilesX), hellHouseY + ctx.HashRange(globalM, 4567, 20, 50), ctx.HashRange(globalM, 4568, 15, 20), 1000, 57, addTile: true, 0.0, ctx.HashRange(globalM, 4569, 1, 3), noYChange: true);
			}
		}
		WorldGenHelper.QuickWater(ctx, -2);
		for (int n = 0; n < ctx.Geometry.Width; n++)
		{
			long globalN = ctx.ChunkStartX + n;
			if (ctx.HashRange(globalN, 4570, 0, 13) == 0)
			{
				int ruinsSearchY = Main.maxTilesY - 65;
				while ((Main.tile[n, ruinsSearchY].LiquidAmount > 0 || Main.tile[n, ruinsSearchY].HasTile) && ruinsSearchY > Main.maxTilesY - 140)
				{
					ruinsSearchY--;
				}
				if ((!drunkWorldGen && !remixWorldGen) || ctx.HashRange(globalN, 4571, 0, 3) == 0)
				{
					WorldGenHelper.TileRunner(ctx, n, ruinsSearchY - ctx.HashRange(globalN, 4572, 2, 5), ctx.HashRange(globalN, 4573, 5, 30), 1000, 57, addTile: true, 0.0, ctx.HashRange(globalN, 4574, 1, 3), noYChange: true);
				}
				double ruinsScale = ctx.HashRange(globalN, 4575, 1, 3);
				if (ctx.HashRange(globalN, 4576, 0, 3) == 0)
				{
					ruinsScale *= 0.5;
				}
				if ((!drunkWorldGen && !remixWorldGen) || ctx.HashRange(globalN, 4577, 0, 3) == 0)
				{
					if (ctx.HashRange(globalN, 4578, 0, 2) == 0)
					{
						WorldGenHelper.TileRunner(ctx, n, ruinsSearchY - ctx.HashRange(globalN, 4579, 2, 5), (int)((double)ctx.HashRange(globalN, 4580, 5, 15) * ruinsScale), (int)((double)ctx.HashRange(globalN, 4581, 10, 15) * ruinsScale), 57, addTile: true, 1.0, 0.3);
					}
					if (ctx.HashRange(globalN, 4582, 0, 2) == 0)
					{
						ruinsScale = ctx.HashRange(globalN, 4583, 1, 3);
						WorldGenHelper.TileRunner(ctx, n, ruinsSearchY - ctx.HashRange(globalN, 4584, 2, 5), (int)((double)ctx.HashRange(globalN, 4585, 5, 15) * ruinsScale), (int)((double)ctx.HashRange(globalN, 4586, 10, 15) * ruinsScale), 57, addTile: true, -1.0, 0.3);
					}
				}
				WorldGenHelper.TileRunner(ctx, n + ctx.HashRange(globalN, 4587, -10, 10), ruinsSearchY + ctx.HashRange(globalN, 4588, -10, 10), ctx.HashRange(globalN, 4589, 5, 15), ctx.HashRange(globalN, 4590, 5, 10), -2, addTile: false, ctx.HashRange(globalN, 4591, -1, 3), ctx.HashRange(globalN, 4592, -1, 3));
				if (ctx.HashRange(globalN, 4593, 0, 3) == 0)
				{
					WorldGenHelper.TileRunner(ctx, n + ctx.HashRange(globalN, 4594, -10, 10), ruinsSearchY + ctx.HashRange(globalN, 4595, -10, 10), ctx.HashRange(globalN, 4596, 10, 30), ctx.HashRange(globalN, 4597, 10, 20), -2, addTile: false, ctx.HashRange(globalN, 4598, -1, 3), ctx.HashRange(globalN, 4599, -1, 3));
				}
				if (ctx.HashRange(globalN, 4600, 0, 5) == 0)
				{
					WorldGenHelper.TileRunner(ctx, n + ctx.HashRange(globalN, 4601, -15, 15), ruinsSearchY + ctx.HashRange(globalN, 4602, -15, 10), ctx.HashRange(globalN, 4603, 15, 30), ctx.HashRange(globalN, 4604, 5, 20), -2, addTile: false, ctx.HashRange(globalN, 4605, -1, 3), ctx.HashRange(globalN, 4606, -1, 3));
				}
			}
		}
		for (int hellCaveIdx = 0; hellCaveIdx < ctx.Geometry.Width; hellCaveIdx++)
		{
			WorldGenHelper.TileRunner(ctx, ctx.HashRange(hellCaveIdx, 4607, 20, Main.maxTilesX - 20), ctx.HashRange(hellCaveIdx, 4608, Main.maxTilesY - 180, Main.maxTilesY - 10), ctx.HashRange(hellCaveIdx, 4609, 2, 7), ctx.HashRange(hellCaveIdx, 4610, 2, 7), -2);
		}
		if (drunkWorldGen || remixWorldGen)
		{
			for (int extraHellCaveIdx = 0; extraHellCaveIdx < Main.maxTilesX * 2; extraHellCaveIdx++)
			{
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(extraHellCaveIdx, 4611, (int)((double)Main.maxTilesX * 0.35), (int)((double)Main.maxTilesX * 0.65)), ctx.HashRange(extraHellCaveIdx, 4612, Main.maxTilesY - 180, Main.maxTilesY - 10), ctx.HashRange(extraHellCaveIdx, 4613, 5, 20), ctx.HashRange(extraHellCaveIdx, 4614, 5, 10), -2);
			}
		}
		for (int lavaFillIdx = 0; lavaFillIdx < ctx.Geometry.Width; lavaFillIdx++)
		{
			if (!Main.tile[lavaFillIdx, Main.maxTilesY - 145].HasTile)
			{
				Main.tile[lavaFillIdx, Main.maxTilesY - 145].LiquidAmount = byte.MaxValue;
				Tile t4 = Main.tile[lavaFillIdx,  Main.maxTilesY - 145];
				t4.LiquidType = LiquidID.Lava;
			}
			if (!Main.tile[lavaFillIdx, Main.maxTilesY - 144].HasTile)
			{
				Main.tile[lavaFillIdx, Main.maxTilesY - 144].LiquidAmount = byte.MaxValue;
				Tile t5 = Main.tile[lavaFillIdx,  Main.maxTilesY - 144];
				t5.LiquidType = LiquidID.Lava;
			}
		}
		for (int ashRunnerIdx = 0; ashRunnerIdx < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 0.0008); ashRunnerIdx++)
		{
			WorldGenHelper.TileRunner(ctx, ctx.HashRange(ashRunnerIdx, 4615, 0, Main.maxTilesX), ctx.HashRange(ashRunnerIdx, 4616, Main.maxTilesY - 140, Main.maxTilesY), ctx.HashRange(ashRunnerIdx, 4617, 2, 7), ctx.HashRange(ashRunnerIdx, 4618, 3, 7), 58);
		}
		if (remixWorldGen)
		{
			// remixWorldGen 地狱走廊：使用 chunk-local 坐标
			int corridorLeft = (int)((double)Main.maxTilesX * 0.38);
			int corridorRight = (int)((double)Main.maxTilesX * 0.62);
			int corridorX = corridorLeft;
			int corridorY = Main.maxTilesY - 1;
			int corridorCeiling = Main.maxTilesY - 135;
			int corridorFloor = Main.maxTilesY - 160;
			bool reachedCeiling = false;
			WorldGenHelper.QuickWater(ctx, -2);
			for (; corridorY < Main.maxTilesY - 1 || corridorX < corridorRight; corridorX++)
			{
				if (!reachedCeiling)
				{
					corridorY -= ctx.HashRange(corridorX, 4619, 1, 4);
					if (corridorY < corridorCeiling)
					{
						reachedCeiling = true;
					}
				}
				else if (corridorX >= corridorRight)
				{
					corridorY += ctx.HashRange(corridorX, 4620, 1, 4);
					if (corridorY > Main.maxTilesY - 1)
					{
						corridorY = Main.maxTilesY - 1;
					}
				}
				else
				{
					if ((corridorX <= Main.maxTilesX / 2 - 5 || corridorX >= Main.maxTilesX / 2 + 5) && ctx.HashRange(corridorX, 4621, 0, 4) == 0)
					{
						int subChoice = ctx.HashRange(corridorX, 4622, 0, 17);
						if (subChoice < 6) // ~1/3
						{
							corridorY += ctx.HashRange(corridorX, 4623, -1, 2);
						}
						else if (subChoice < 8) // ~1/6
						{
							corridorY += ctx.HashRange(corridorX, 4624, -2, 3);
						}
						else if (subChoice < 9) // ~1/8
						{
							corridorY += ctx.HashRange(corridorX, 4625, -4, 5);
						}
					}
					if (corridorY < corridorFloor)
					{
						corridorY = corridorFloor;
					}
					if (corridorY > corridorCeiling)
					{
						corridorY = corridorCeiling;
					}
				}
				for (int clearY = corridorY; clearY > corridorY - 20; clearY--)
				{
					Main.tile[corridorX, clearY].LiquidAmount = 0;
				}
				for (int fillY = corridorY; fillY < Main.maxTilesY; fillY++)
				{
					Main.tile[corridorX, fillY].Clear(TileDataType.All);
					Tile t6 = Main.tile[corridorX,  fillY];
					t6.HasTile = true;
					t6.TileType = TileID.Ash;
				}
			}
			WorldGenHelper.QuickWater(ctx, -2);
			for (int grassX = corridorLeft; grassX < corridorRight + 15; grassX++)
			{
				for (int grassY = Main.maxTilesY - 300; grassY < corridorCeiling + 20; grassY++)
				{
					Main.tile[grassX, grassY].LiquidAmount = 0;
					if (Main.tile[grassX, grassY].TileType == TileID.Ash && Main.tile[grassX, grassY].HasTile && (!Main.tile[grassX - 1, grassY - 1].HasTile || !Main.tile[grassX, grassY - 1].HasTile || !Main.tile[grassX + 1, grassY - 1].HasTile || !Main.tile[grassX - 1, grassY].HasTile || !Main.tile[grassX + 1, grassY].HasTile || !Main.tile[grassX - 1, grassY + 1].HasTile || !Main.tile[grassX, grassY + 1].HasTile || !Main.tile[grassX + 1, grassY + 1].HasTile))
					{
						Main.tile[grassX, grassY].TileType = TileID.AshGrass;
					}
				}
			}
			for (int treeX = corridorLeft; treeX < corridorRight + 15; treeX++)
			{
				for (int treeY = Main.maxTilesY - 200; treeY < corridorCeiling + 20; treeY++)
				{
					if (Main.tile[treeX, treeY].TileType == TileID.AshGrass && Main.tile[treeX, treeY].HasTile && !Main.tile[treeX, treeY - 1].HasTile && ctx.HashRange(treeX, 4626, 0, 3) == 0)
					{
						TryGrowingTreeByType(634, treeX, treeY);
					}
				}
			}
		}
		else if (!drunkWorldGen)
		{
			for (int ashGrassX = 25; ashGrassX < Main.maxTilesX - 25; ashGrassX++)
			{
				// 无限世界中无固定边界，AshGrass 在整个 chunk 范围内生成
				for (int ashGrassY = Main.maxTilesY - 300; ashGrassY < Main.maxTilesY - 100 + ctx.HashRange(ashGrassX, 4627, -1, 2); ashGrassY++)
				{
					if (Main.tile[ashGrassX, ashGrassY].TileType == TileID.Ash && Main.tile[ashGrassX, ashGrassY].HasTile && (!Main.tile[ashGrassX - 1, ashGrassY - 1].HasTile || !Main.tile[ashGrassX, ashGrassY - 1].HasTile || !Main.tile[ashGrassX + 1, ashGrassY - 1].HasTile || !Main.tile[ashGrassX - 1, ashGrassY].HasTile || !Main.tile[ashGrassX + 1, ashGrassY].HasTile || !Main.tile[ashGrassX - 1, ashGrassY + 1].HasTile || !Main.tile[ashGrassX, ashGrassY + 1].HasTile || !Main.tile[ashGrassX + 1, ashGrassY + 1].HasTile))
					{
						Main.tile[ashGrassX, ashGrassY].TileType = TileID.AshGrass;
					}
				}
			}
			for (int ashTreeX = 25; ashTreeX < Main.maxTilesX - 25; ashTreeX++)
			{
				for (int ashTreeY = Main.maxTilesY - 200; ashTreeY < Main.maxTilesY - 50; ashTreeY++)
				{
					if (Main.tile[ashTreeX, ashTreeY].TileType == TileID.AshGrass && Main.tile[ashTreeX, ashTreeY].HasTile && !Main.tile[ashTreeX, ashTreeY - 1].HasTile && ctx.HashRange(ashTreeX, 4628, 0, 3) == 0)
					{
						TryGrowingTreeByType(634, ashTreeX, ashTreeY);
					}
				}
			}
		}
		AddHellHouses();
		if (drunkWorldGen)
		{
			for (int drunkGrassX = 25; drunkGrassX < Main.maxTilesX - 25; drunkGrassX++)
			{
				for (int drunkGrassY = Main.maxTilesY - 300; drunkGrassY < Main.maxTilesY - 100 + ctx.HashRange(drunkGrassX, 4629, -1, 2); drunkGrassY++)
				{
					if (Main.tile[drunkGrassX, drunkGrassY].TileType == TileID.Ash && Main.tile[drunkGrassX, drunkGrassY].HasTile && (!Main.tile[drunkGrassX - 1, drunkGrassY - 1].HasTile || !Main.tile[drunkGrassX, drunkGrassY - 1].HasTile || !Main.tile[drunkGrassX + 1, drunkGrassY - 1].HasTile || !Main.tile[drunkGrassX - 1, drunkGrassY].HasTile || !Main.tile[drunkGrassX + 1, drunkGrassY].HasTile || !Main.tile[drunkGrassX - 1, drunkGrassY + 1].HasTile || !Main.tile[drunkGrassX, drunkGrassY + 1].HasTile || !Main.tile[drunkGrassX + 1, drunkGrassY + 1].HasTile))
					{
						Main.tile[drunkGrassX, drunkGrassY].TileType = TileID.AshGrass;
					}
				}
			}
			for (int drunkTreeX = 25; drunkTreeX < Main.maxTilesX - 25; drunkTreeX++)
			{
				for (int drunkTreeY = Main.maxTilesY - 200; drunkTreeY < Main.maxTilesY - 50; drunkTreeY++)
				{
					if (Main.tile[drunkTreeX, drunkTreeY].TileType == TileID.AshGrass && Main.tile[drunkTreeX, drunkTreeY].HasTile && !Main.tile[drunkTreeX, drunkTreeY - 1].HasTile && ctx.HashRange(drunkTreeX, 4630, 0, 3) == 0)
					{
						TryGrowingTreeByType(634, drunkTreeX, drunkTreeY);
					}
				}
			}
		}
	}

	private void PassCorruption(ChunkGenContext ctx)
	{
		int jungleRightMost = Main.maxTilesX;
		int jungleLeftMost = 0;
		int snowRightMost = Main.maxTilesX;
		int snowLeftMost = 0;
		for (int i = 0; i < ctx.Geometry.Width; i++)
		{
			for (int j = 0; (double)j < Main.worldSurface; j++)
			{
				if (Main.tile[i, j].HasTile)
				{
					if (Main.tile[i, j].TileType == TileID.JungleGrass)
					{
						if (i < jungleRightMost)
						{
							jungleRightMost = i;
						}
						if (i > jungleLeftMost)
						{
							jungleLeftMost = i;
						}
					}
					else if (Main.tile[i, j].TileType == TileID.SnowBlock || Main.tile[i, j].TileType == TileID.IceBlock)
					{
						if (i < snowRightMost)
						{
							snowRightMost = i;
						}
						if (i > snowLeftMost)
						{
							snowLeftMost = i;
						}
					}
				}
			}
		}
		int biomeMargin = 10;
		jungleRightMost -= biomeMargin;
		jungleLeftMost += biomeMargin;
		snowRightMost -= biomeMargin;
		snowLeftMost += biomeMargin;
		int evilBeachAvoid = 500;
		int dungeonAvoid = 100;
		bool isCrimson = crimson;
		double evilPatchCount = (double)Main.maxTilesX * 0.00045;
		if (remixWorldGen)
		{
			evilPatchCount *= 2.0;
		}
		else if (tenthAnniversaryWorldGen)
		{
			evilBeachAvoid *= 2;
			dungeonAvoid *= 2;
		}
		if (drunkWorldGen)
		{
			isCrimson = true;
			evilPatchCount /= 2.0;
		}
		if (isCrimson)
		{
			for (int k = 0; k < evilPatchCount; k++)
			{
				int crimSnowLeft = snowRightMost;
				int crimSnowRight = snowLeftMost;
				int crimJungleLeft = jungleRightMost;
				int crimJungleRight = jungleLeftMost;
				double value = (double)k / evilPatchCount;
				bool crimPositionValid = false;
				int crimCenterX = 0;
				int crimLeftBound = 0;
				int crimRightBound = 0;
				int whileAttempt = 0;
				while (!crimPositionValid && whileAttempt < 100)
				{
					crimPositionValid = true;
					int worldCenterX = Main.maxTilesX / 2;
					int jungleAvoidRadius = 200;
					if (drunkWorldGen)
					{
						jungleAvoidRadius = 100;
						crimCenterX = ((!GenVars.crimsonLeft) ? ctx.HashRange(k * 1000 + whileAttempt, 4976, (int)((double)Main.maxTilesX * 0.5), Main.maxTilesX - evilBeachAvoid) : ctx.HashRange(k * 1000 + whileAttempt, 4977, evilBeachAvoid, (int)((double)Main.maxTilesX * 0.5)));
					}
					else
					{
						crimCenterX = ctx.HashRange(k * 1000 + whileAttempt, 4978, evilBeachAvoid, Main.maxTilesX - evilBeachAvoid);
					}
					crimLeftBound = crimCenterX - ctx.HashRange(k * 1000 + whileAttempt, 4979, 0, 200) - 100;
					crimRightBound = crimCenterX + ctx.HashRange(k * 1000 + whileAttempt, 4980, 0, 200) + 100;
					if (crimLeftBound < GenVars.evilBiomeBeachAvoidance)
					{
						crimLeftBound = GenVars.evilBiomeBeachAvoidance;
					}
					if (crimRightBound > Main.maxTilesX - GenVars.evilBiomeBeachAvoidance)
					{
						crimRightBound = Main.maxTilesX - GenVars.evilBiomeBeachAvoidance;
					}
					if (crimCenterX < crimLeftBound + GenVars.evilBiomeAvoidanceMidFixer)
					{
						crimCenterX = crimLeftBound + GenVars.evilBiomeAvoidanceMidFixer;
					}
					if (crimCenterX > crimRightBound - GenVars.evilBiomeAvoidanceMidFixer)
					{
						crimCenterX = crimRightBound - GenVars.evilBiomeAvoidanceMidFixer;
					}
					if (GenVars.dungeonSide < 0 && crimLeftBound < 400)
					{
						crimLeftBound = 400;
					}
					else if (GenVars.dungeonSide > 0 && crimLeftBound > Main.maxTilesX - 400)
					{
						crimLeftBound = Main.maxTilesX - 400;
					}
					if (crimLeftBound < GenVars.dungeonLocation + dungeonAvoid && crimRightBound > GenVars.dungeonLocation - dungeonAvoid)
					{
						crimPositionValid = false;
					}
					if (!remixWorldGen)
					{
						if (!tenthAnniversaryWorldGen)
						{
							if (crimCenterX > worldCenterX - jungleAvoidRadius && crimCenterX < worldCenterX + jungleAvoidRadius)
							{
								crimPositionValid = false;
							}
							if (crimLeftBound > worldCenterX - jungleAvoidRadius && crimLeftBound < worldCenterX + jungleAvoidRadius)
							{
								crimPositionValid = false;
							}
							if (crimRightBound > worldCenterX - jungleAvoidRadius && crimRightBound < worldCenterX + jungleAvoidRadius)
							{
								crimPositionValid = false;
							}
						}
						if (crimCenterX > GenVars.UndergroundDesertLocation.X && crimCenterX < GenVars.UndergroundDesertLocation.X + GenVars.UndergroundDesertLocation.Width)
						{
							crimPositionValid = false;
						}
						if (crimLeftBound > GenVars.UndergroundDesertLocation.X && crimLeftBound < GenVars.UndergroundDesertLocation.X + GenVars.UndergroundDesertLocation.Width)
						{
							crimPositionValid = false;
						}
						if (crimRightBound > GenVars.UndergroundDesertLocation.X && crimRightBound < GenVars.UndergroundDesertLocation.X + GenVars.UndergroundDesertLocation.Width)
						{
							crimPositionValid = false;
						}
						if (crimLeftBound < crimSnowRight && crimRightBound > crimSnowLeft)
						{
							crimSnowLeft++;
							crimSnowRight--;
							crimPositionValid = false;
						}
						if (crimLeftBound < crimJungleRight && crimRightBound > crimJungleLeft)
						{
							crimJungleLeft++;
							crimJungleRight--;
							crimPositionValid = false;
						}
					}
					if (!crimPositionValid) whileAttempt++;
				}
				// Skip CrimStart if crimCenterX is outside the chunk's active window.
				// CrimStart internally calls SolidTile without bounds checking, so it
				// can only safely run when its target X is within the active tile array.
				if (WorldGenHelper.IsInChunkX(ctx, crimCenterX))
				{
					CrimStart(crimCenterX, (int)GenVars.worldSurfaceLow - 10);
				}
				// Restrict tile conversion loops to the chunk's X range to avoid
				// accessing Main.tile with out-of-bounds world X coordinates.
				int crimLoopStart = Math.Max(crimLeftBound, (int)ctx.ChunkStartX);
				int crimLoopEnd = Math.Min(crimRightBound, (int)(ctx.ChunkStartX + ctx.Geometry.Width));
				for (int l = crimLoopStart; l < crimLoopEnd; l++)
				{
					for (int m = (int)GenVars.worldSurfaceLow; (double)m < Main.worldSurface - 1.0; m++)
					{
						if (Main.tile[l, m].HasTile)
						{
							int crimGrassEnd = m + ctx.HashRange(l * 100 + m, 4981, 10, 14);
							for (int n = m; n < crimGrassEnd; n++)
							{
								if (Main.tile[l, n].TileType == TileID.JungleGrass && l >= crimLeftBound + ctx.HashRange(l * 100 + n, 4982, 0, 5) && l < crimRightBound - ctx.HashRange(l * 100 + n, 4983, 0, 5))
								{
									Main.tile[l, n].TileType = TileID.CrimsonJungleGrass;
								}
							}
							break;
						}
					}
				}
				double crimSurfaceDepth = Main.worldSurface + 40.0;
				for (int crimX = crimLoopStart; crimX < crimLoopEnd; crimX++)
				{
					crimSurfaceDepth += (double)ctx.HashRange(crimX, 4984, -2, 3);
					if (crimSurfaceDepth < Main.worldSurface + 30.0)
					{
						crimSurfaceDepth = Main.worldSurface + 30.0;
					}
					if (crimSurfaceDepth > Main.worldSurface + 50.0)
					{
						crimSurfaceDepth = Main.worldSurface + 50.0;
					}
					bool foundSurface = false;
					for (int crimY = (int)GenVars.worldSurfaceLow; (double)crimY < crimSurfaceDepth; crimY++)
					{
						if (Main.tile[crimX, crimY].HasTile)
						{
							if (Main.tile[crimX, crimY].TileType == TileID.Sand && crimX >= crimLeftBound + ctx.HashRange(crimX, 4985, 0, 5) && crimX <= crimRightBound - ctx.HashRange(crimX, 4986, 0, 5))
							{
								Main.tile[crimX, crimY].TileType = TileID.Crimsand;
							}
							if ((double)crimY < Main.worldSurface - 1.0 && !foundSurface)
							{
								if (Main.tile[crimX, crimY].TileType == TileID.Dirt)
								{
									grassSpread = 0;
									WorldGenHelper.SpreadGrass(ctx, crimX, crimY, 0, 199);
								}
								else if (Main.tile[crimX, crimY].TileType == TileID.Mud)
								{
									grassSpread = 0;
									WorldGenHelper.SpreadGrass(ctx, crimX, crimY, 59, 662);
								}
							}
							foundSurface = true;
							if (Main.tile[crimX, crimY].WallType == WallID.HardenedSand)
							{
								Main.tile[crimX, crimY].WallType = WallID.CrimsonHardenedSand;
							}
							else if (Main.tile[crimX, crimY].WallType == WallID.Sandstone)
							{
								Main.tile[crimX, crimY].WallType = WallID.CrimsonSandstone;
							}
							if (Main.tile[crimX, crimY].TileType == TileID.Stone)
							{
								if (crimX >= crimLeftBound + ctx.HashRange(crimX, 4987, 0, 5) && crimX <= crimRightBound - ctx.HashRange(crimX, 4988, 0, 5))
								{
									Main.tile[crimX, crimY].TileType = TileID.Crimstone;
								}
							}
							else if (Main.tile[crimX, crimY].TileType == TileID.Grass)
							{
								Main.tile[crimX, crimY].TileType = TileID.CrimsonGrass;
							}
							else if (Main.tile[crimX, crimY].TileType == TileID.JungleGrass)
							{
								Main.tile[crimX, crimY].TileType = TileID.CrimsonJungleGrass;
							}
							else if (Main.tile[crimX, crimY].TileType == TileID.IceBlock)
							{
								Main.tile[crimX, crimY].TileType = TileID.FleshIce;
							}
							else if (Main.tile[crimX, crimY].TileType == TileID.Sandstone)
							{
								Main.tile[crimX, crimY].TileType = TileID.CrimsonSandstone;
							}
							else if (Main.tile[crimX, crimY].TileType == TileID.HardenedSand)
							{
								Main.tile[crimX, crimY].TileType = TileID.CrimsonHardenedSand;
							}
						}
					}
				}
				int altarCount = ctx.HashRange(k, 4989, 10, 15);
				for (int altarIdx = 0; altarIdx < altarCount; altarIdx++)
				{
					int altarAttempt = 0;
					bool altarPlaced = false;
					int altarExpand = 0;
					while (!altarPlaced)
					{
						altarAttempt++;
						int x = ctx.HashRange(altarIdx * 100 + altarAttempt, 4990, crimLeftBound - altarExpand, crimRightBound + altarExpand);
						// Skip if x is outside the chunk's active window —
						// Main.tile[x, ...] would be out of bounds.
						if (!WorldGenHelper.IsInChunkX(ctx, x))
						{
							if (altarExpand > 100) altarPlaced = true;
							else altarExpand++;
							continue;
						}
						int altarY = ctx.HashRange(altarIdx * 100 + altarAttempt, 4991, (int)(Main.worldSurface - (double)(altarExpand / 2)), (int)(Main.worldSurface + 100.0 + (double)altarExpand));
						// 原版 while(oceanDepths) 拒绝采样 → EnsureNonOcean 坐标修正
						WorldGenHelper.EnsureNonOcean(ctx, ref x, altarY);
						if (altarAttempt > 100)
						{
							altarExpand++;
							altarAttempt = 0;
						}
						if (!Main.tile[x, altarY].HasTile)
						{
							for (; altarY < Main.maxTilesY && !Main.tile[x, altarY].HasTile; altarY++)
							{
							}
							altarY--;
						}
						else
						{
							while (Main.tile[x, altarY].HasTile && (double)altarY > Main.worldSurface)
							{
								altarY--;
							}
						}
						if ((altarExpand > 10 || (Main.tile[x, altarY + 1].HasTile && Main.tile[x, altarY + 1].TileType == TileID.Crimstone)) && !IsTileNearby(x, altarY, 26, 3))
						{
							WorldGenHelper.Place3x2(ctx, x, altarY, 26, 1);
							if (Main.tile[x, altarY].TileType == TileID.DemonAltar)
							{
								altarPlaced = true;
							}
						}
						if (altarExpand > 100)
						{
							altarPlaced = true;
						}
					}
				}
			}
			CrimPlaceHearts();
		}
		if (drunkWorldGen)
		{
			isCrimson = false;
		}
		if (!isCrimson)
		{
			for (int corruptIdx = 0; corruptIdx < evilPatchCount; corruptIdx++)
			{
				int corruptSnowLeft = snowRightMost;
				int corruptSnowRight = snowLeftMost;
				int corruptJungleLeft = jungleRightMost;
				int corruptJungleRight = jungleLeftMost;
				double value2 = (double)corruptIdx / evilPatchCount;
				bool corruptPositionValid = false;
				int corruptCenterX = 0;
				int corruptLeftBound = 0;
				int corruptRightBound = 0;
				int whileAttempt2 = 0;
				while (!corruptPositionValid && whileAttempt2 < 100)
				{
					corruptPositionValid = true;
					int corruptWorldCenterX = Main.maxTilesX / 2;
					int corruptJungleAvoidRadius = 200;
					corruptCenterX = ((!drunkWorldGen) ? ctx.HashRange(corruptIdx * 1000 + whileAttempt2, 4994, evilBeachAvoid, Main.maxTilesX - evilBeachAvoid) : (GenVars.crimsonLeft ? ctx.HashRange(corruptIdx * 1000 + whileAttempt2, 4995, (int)((double)Main.maxTilesX * 0.5), Main.maxTilesX - evilBeachAvoid) : ctx.HashRange(corruptIdx * 1000 + whileAttempt2, 4996, evilBeachAvoid, (int)((double)Main.maxTilesX * 0.5))));
					corruptLeftBound = corruptCenterX - ctx.HashRange(corruptIdx * 1000 + whileAttempt2, 4997, 0, 200) - 100;
					corruptRightBound = corruptCenterX + ctx.HashRange(corruptIdx * 1000 + whileAttempt2, 4998, 0, 200) + 100;
					if (corruptLeftBound < GenVars.evilBiomeBeachAvoidance)
					{
						corruptLeftBound = GenVars.evilBiomeBeachAvoidance;
					}
					if (corruptRightBound > Main.maxTilesX - GenVars.evilBiomeBeachAvoidance)
					{
						corruptRightBound = Main.maxTilesX - GenVars.evilBiomeBeachAvoidance;
					}
					if (corruptCenterX < corruptLeftBound + GenVars.evilBiomeAvoidanceMidFixer)
					{
						corruptCenterX = corruptLeftBound + GenVars.evilBiomeAvoidanceMidFixer;
					}
					if (corruptCenterX > corruptRightBound - GenVars.evilBiomeAvoidanceMidFixer)
					{
						corruptCenterX = corruptRightBound - GenVars.evilBiomeAvoidanceMidFixer;
					}
					if (corruptLeftBound < GenVars.dungeonLocation + dungeonAvoid && corruptRightBound > GenVars.dungeonLocation - dungeonAvoid)
					{
						corruptPositionValid = false;
					}
					if (!remixWorldGen)
					{
						if (!tenthAnniversaryWorldGen)
						{
							if (corruptCenterX > corruptWorldCenterX - corruptJungleAvoidRadius && corruptCenterX < corruptWorldCenterX + corruptJungleAvoidRadius)
							{
								corruptPositionValid = false;
							}
							if (corruptLeftBound > corruptWorldCenterX - corruptJungleAvoidRadius && corruptLeftBound < corruptWorldCenterX + corruptJungleAvoidRadius)
							{
								corruptPositionValid = false;
							}
							if (corruptRightBound > corruptWorldCenterX - corruptJungleAvoidRadius && corruptRightBound < corruptWorldCenterX + corruptJungleAvoidRadius)
							{
								corruptPositionValid = false;
							}
						}
						if (corruptCenterX > GenVars.UndergroundDesertLocation.X && corruptCenterX < GenVars.UndergroundDesertLocation.X + GenVars.UndergroundDesertLocation.Width)
						{
							corruptPositionValid = false;
						}
						if (corruptLeftBound > GenVars.UndergroundDesertLocation.X && corruptLeftBound < GenVars.UndergroundDesertLocation.X + GenVars.UndergroundDesertLocation.Width)
						{
							corruptPositionValid = false;
						}
						if (corruptRightBound > GenVars.UndergroundDesertLocation.X && corruptRightBound < GenVars.UndergroundDesertLocation.X + GenVars.UndergroundDesertLocation.Width)
						{
							corruptPositionValid = false;
						}
						if (corruptLeftBound < corruptSnowRight && corruptRightBound > corruptSnowLeft)
						{
							corruptSnowLeft++;
							corruptSnowRight--;
							corruptPositionValid = false;
						}
						if (corruptLeftBound < corruptJungleRight && corruptRightBound > corruptJungleLeft)
						{
							corruptJungleLeft++;
							corruptJungleRight--;
							corruptPositionValid = false;
						}
					}
					if (!corruptPositionValid) whileAttempt2++;
				}
				int chasmCooldown = 0;
				// Restrict chasm and tile conversion loops to the chunk's X range.
				int corruptLoopStart = Math.Max(corruptLeftBound, (int)ctx.ChunkStartX);
				int corruptLoopEnd = Math.Min(corruptRightBound, (int)(ctx.ChunkStartX + ctx.Geometry.Width));
				for (int chasmX = corruptLoopStart; chasmX < corruptLoopEnd; chasmX++)
				{
					if (chasmCooldown > 0)
					{
						chasmCooldown--;
					}
					if (chasmX == corruptCenterX || chasmCooldown == 0)
					{
						for (int chasmY = (int)GenVars.worldSurfaceLow; (double)chasmY < Main.worldSurface - 1.0; chasmY++)
						{
							if (Main.tile[chasmX, chasmY].HasTile || Main.tile[chasmX, chasmY].WallType > WallID.None)
							{
								if (chasmX == corruptCenterX)
								{
									chasmCooldown = 20;
									WorldGenHelper.ChasmRunner(ctx, chasmX, chasmY, ctx.HashRange(chasmX, 4999, 0, 150) + 150, makeOrb: true);
								}
								else if (ctx.HashRange(chasmX, 5000, 0, 35) == 0 && chasmCooldown == 0)
								{
									chasmCooldown = 30;
									bool makeOrb = true;
									WorldGenHelper.ChasmRunner(ctx, chasmX, chasmY, ctx.HashRange(chasmX, 5001, 0, 50) + 50, makeOrb);
								}
								break;
							}
						}
					}
					for (int corruptSurfY = (int)GenVars.worldSurfaceLow; (double)corruptSurfY < Main.worldSurface - 1.0; corruptSurfY++)
					{
						if (Main.tile[chasmX, corruptSurfY].HasTile)
						{
							int corruptGrassEnd = corruptSurfY + ctx.HashRange(chasmX, 5002, 10, 14);
							for (int grassScanY = corruptSurfY; grassScanY < corruptGrassEnd; grassScanY++)
							{
								if (Main.tile[chasmX, grassScanY].TileType == TileID.JungleGrass && chasmX >= corruptLeftBound + ctx.HashRange(chasmX, 5003, 0, 5) && chasmX < corruptRightBound - ctx.HashRange(chasmX, 5004, 0, 5))
								{
									Main.tile[chasmX, grassScanY].TileType = TileID.CorruptJungleGrass;
								}
							}
							break;
						}
					}
				}
				double corruptSurfaceDepth = Main.worldSurface + 40.0;
				for (int corruptX = corruptLoopStart; corruptX < corruptLoopEnd; corruptX++)
				{
					corruptSurfaceDepth += (double)ctx.HashRange(corruptX, 5005, -2, 3);
					if (corruptSurfaceDepth < Main.worldSurface + 30.0)
					{
						corruptSurfaceDepth = Main.worldSurface + 30.0;
					}
					if (corruptSurfaceDepth > Main.worldSurface + 50.0)
					{
						corruptSurfaceDepth = Main.worldSurface + 50.0;
					}
					bool corruptFoundSurface = false;
					for (int corruptY = (int)GenVars.worldSurfaceLow; (double)corruptY < corruptSurfaceDepth; corruptY++)
					{
						if (Main.tile[corruptX, corruptY].HasTile)
						{
							if (Main.tile[corruptX, corruptY].TileType == TileID.Sand && corruptX >= corruptLeftBound + ctx.HashRange(corruptX, 5006, 0, 5) && corruptX <= corruptRightBound - ctx.HashRange(corruptX, 5007, 0, 5))
							{
								Main.tile[corruptX, corruptY].TileType = TileID.Ebonsand;
							}
							if ((double)corruptY < Main.worldSurface - 1.0 && !corruptFoundSurface)
							{
								if (Main.tile[corruptX, corruptY].TileType == TileID.Dirt)
								{
									grassSpread = 0;
									WorldGenHelper.SpreadGrass(ctx, corruptX, corruptY, 0, 23);
								}
								else if (Main.tile[corruptX, corruptY].TileType == TileID.Mud)
								{
									grassSpread = 0;
									WorldGenHelper.SpreadGrass(ctx, corruptX, corruptY, 59, 661);
								}
							}
							corruptFoundSurface = true;
							if (Main.tile[corruptX, corruptY].WallType == WallID.HardenedSand)
							{
								Main.tile[corruptX, corruptY].WallType = WallID.CorruptHardenedSand;
							}
							else if (Main.tile[corruptX, corruptY].WallType == WallID.Sandstone)
							{
								Main.tile[corruptX, corruptY].WallType = WallID.CorruptSandstone;
							}
							if (Main.tile[corruptX, corruptY].TileType == TileID.Stone)
							{
								if (corruptX >= corruptLeftBound + ctx.HashRange(corruptX, 5008, 0, 5) && corruptX <= corruptRightBound - ctx.HashRange(corruptX, 5009, 0, 5))
								{
									Main.tile[corruptX, corruptY].TileType = TileID.Ebonstone;
								}
							}
							else if (Main.tile[corruptX, corruptY].TileType == TileID.Grass)
							{
								Main.tile[corruptX, corruptY].TileType = TileID.CorruptGrass;
							}
							else if (Main.tile[corruptX, corruptY].TileType == TileID.JungleGrass)
							{
								Main.tile[corruptX, corruptY].TileType = TileID.CorruptJungleGrass;
							}
							else if (Main.tile[corruptX, corruptY].TileType == TileID.IceBlock)
							{
								Main.tile[corruptX, corruptY].TileType = TileID.CorruptIce;
							}
							else if (Main.tile[corruptX, corruptY].TileType == TileID.Sandstone)
							{
								Main.tile[corruptX, corruptY].TileType = TileID.CorruptSandstone;
							}
							else if (Main.tile[corruptX, corruptY].TileType == TileID.HardenedSand)
							{
								Main.tile[corruptX, corruptY].TileType = TileID.CorruptHardenedSand;
							}
						}
					}
				}
				for (int orbScanX = corruptLoopStart; orbScanX < corruptLoopEnd; orbScanX++)
				{
					for (int orbScanY = 0; orbScanY < Main.maxTilesY - 50; orbScanY++)
					{
						if (Main.tile[orbScanX, orbScanY].HasTile && Main.tile[orbScanX, orbScanY].TileType == TileID.ShadowOrbs)
						{
							int orbClearLeft = orbScanX - 13;
							int orbClearRight = orbScanX + 13;
							int orbClearTop = orbScanY - 13;
							int orbClearBottom = orbScanY + 13;
							for (int orbX = orbClearLeft; orbX < orbClearRight; orbX++)
							{
								if (orbX > 10 && orbX < Main.maxTilesX - 10)
								{
									for (int orbY = orbClearTop; orbY < orbClearBottom; orbY++)
									{
										if (Math.Abs(orbX - orbScanX) + Math.Abs(orbY - orbScanY) < 9 + ctx.HashRange(orbX * 100 + orbY, 5010, 0, 11) && ctx.HashRange(orbX * 100 + orbY, 5011, 0, 3) != 0 && Main.tile[orbX, orbY].TileType != TileID.ShadowOrbs)
										{
											Tile t7 = Main.tile[orbX,  orbY];
											t7.HasTile = true;
											t7.TileType = TileID.Ebonstone;
											if (Math.Abs(orbX - orbScanX) <= 1 && Math.Abs(orbY - orbScanY) <= 1)
											{
												Tile t8 = Main.tile[orbX,  orbY];
												t8.HasTile = false;
											}
										}
										if (Main.tile[orbX, orbY].TileType != TileID.ShadowOrbs && Math.Abs(orbX - orbScanX) <= 2 + ctx.HashRange(orbX * 100 + orbY, 5012, 0, 3) && Math.Abs(orbY - orbScanY) <= 2 + ctx.HashRange(orbX * 100 + orbY, 5013, 0, 3))
										{
											Tile t9 = Main.tile[orbX,  orbY];
											t9.HasTile = false;
										}
									}
								}
							}
						}
					}
				}
			}
		}
	}

	private void PassLakes(ChunkGenContext ctx)
	{
		double worldScale = (double)Main.maxTilesX / 4200.0;
		int lakeCount = ctx.HashRange(0, 5014, (int)(worldScale * 3.0), (int)(worldScale * 6.0));

		long chunkMinX = ctx.ChunkStartX;
		long chunkMaxX = ctx.ChunkStartX + ctx.Geometry.Width;

		for (int i = 0; i < lakeCount; i++)
		{
			int searchAttempt = Main.maxTilesX / 4;
			if (GenVars.numLakes >= GenVars.maxLakes - 1)
			{
				break;
			}
			while (searchAttempt > 0)
			{
				bool lakeRejected = false;
				searchAttempt--;
				int lakeX = ctx.HashRange(i * 100 + searchAttempt, 5015, GenVars.lakesBeachAvoidance, Main.maxTilesX - GenVars.lakesBeachAvoidance);
				if (tenthAnniversaryWorldGen && !remixWorldGen)
				{
					lakeX = ctx.HashRange(i * 100 + searchAttempt, 5016, (int)((double)Main.maxTilesX * 0.15), (int)((double)Main.maxTilesX * 0.85));
				}
				else
				{
					// 原版拒绝采样 → HashRangeSplit
					lakeX = ctx.HashRangeSplit(i * 100 + searchAttempt, 5017, GenVars.lakesBeachAvoidance, Main.maxTilesX - GenVars.lakesBeachAvoidance, (int)(Main.maxTilesX * 0.45) + 1, (int)(Main.maxTilesX * 0.55));
				}
				for (int j = 0; j < GenVars.numLakes; j++)
				{
					if (Math.Abs(lakeX - GenVars.LakeX[j]) < 150)
					{
						lakeRejected = true;
						break;
					}
				}
				for (int k = 0; k < GenVars.numMCaves; k++)
				{
					if (Math.Abs(lakeX - GenVars.mCaveX[k]) < 100)
					{
						lakeRejected = true;
						break;
					}
				}
				for (int l = 0; l < GenVars.numTunnels; l++)
				{
					if (Math.Abs(lakeX - GenVars.tunnelX[l]) < 100)
					{
						lakeRejected = true;
						break;
					}
				}
				if (!lakeRejected)
				{
					// 用 GetWorldSurface 替代扫描 Main.tile 查找地表 Y
					int lakeY = (int)ctx.GetWorldSurface(lakeX);
					if (lakeY <= 0 || lakeY >= Main.maxTilesY)
					{
						lakeRejected = true;
					}
					// 原版检查：地表 Y 不能太高（有墙壁意味着在地下）
					if (!lakeRejected && lakeY < (int)GenVars.worldSurfaceLow - 20)
					{
						lakeY = (int)GenVars.worldSurfaceLow - 20;
					}

					// 注册世界级特征（湖泊约 60-120 格宽）
					const int lakeBoundingRadius = 120;
					FeatureRegistry.Register(new WorldFeature("Lakes", lakeX, lakeBoundingRadius));

					// chunk 过滤：只对与当前 chunk 重叠的湖泊执行 Place
					long featureMinX = lakeX - lakeBoundingRadius;
					long featureMaxX = lakeX + lakeBoundingRadius;
					bool overlapsChunk = featureMinX <= chunkMaxX && featureMaxX >= chunkMinX;

					if (!lakeRejected && overlapsChunk)
					{
						// 检查邪恶生物群系（仍需扫描 Main.tile，因为这是 Place 前的验证）
						int evilCheckRadius = 50;
						for (int m = Math.Max(0, lakeX - evilCheckRadius); m <= Math.Min(Main.maxTilesX - 1, lakeX + evilCheckRadius); m++)
						{
							for (int n = Math.Max(0, lakeY - evilCheckRadius); n <= Math.Min(Main.maxTilesY - 1, lakeY + evilCheckRadius); n++)
							{
								if (Main.tile[m, n].TileType == TileID.Crimstone || Main.tile[m, n].TileType == TileID.Ebonstone)
								{
									lakeRejected = true;
									break;
								}
							}
						}
						if (!lakeRejected)
						{
							int lakeStartY = lakeY;
							int wallCheckRadius = 20;
							while (!WorldGenHelper.SolidTile(ctx, lakeX - wallCheckRadius, lakeY) || !WorldGenHelper.SolidTile(ctx, lakeX + wallCheckRadius, lakeY))
							{
								lakeY++;
								if ((double)lakeY > Main.worldSurface - 50.0)
								{
									lakeRejected = true;
									break;
								}
							}
							if (!lakeRejected && lakeY - lakeStartY <= 10)
							{
								int surfaceCheckRadius = 60;
								for (int surfaceCheckX = lakeX - surfaceCheckRadius; surfaceCheckX <= lakeX + surfaceCheckRadius; surfaceCheckX++)
								{
									int y = lakeY - 20;
									if (surfaceCheckX >= 0 && surfaceCheckX < Main.maxTilesX && y >= 0 && y < Main.maxTilesY
										&& (Main.tile[surfaceCheckX, y].HasTile || Main.tile[surfaceCheckX, y].WallType > WallID.None))
									{
										lakeRejected = true;
										break;
									}
								}
								if (!lakeRejected)
								{
									int solidTileCount = 0;
									for (int countX = lakeX - surfaceCheckRadius; countX <= lakeX + surfaceCheckRadius; countX++)
									{
										for (int countY = lakeY; countY <= lakeY + surfaceCheckRadius * 2; countY++)
										{
											if (WorldGenHelper.SolidTile(ctx, countX, countY))
											{
												solidTileCount++;
											}
										}
									}
									int totalTiles = (surfaceCheckRadius * 2 + 1) * (surfaceCheckRadius * 2 + 1);
									if (!((double)solidTileCount < (double)totalTiles * 0.8) && !GenVars.UndergroundDesertLocation.Intersects(new Rectangle(lakeX - 8, lakeY - 8, 16, 16)))
									{
										SonOfLakinater(lakeX, lakeY);
										GenVars.LakeX[GenVars.numLakes] = lakeX;
										GenVars.numLakes++;
										break;
									}
								}
							}
						}
					}
				}
			}
		}
	}

	private void PassDungeon(ChunkGenContext ctx)
	{
		int dungeonLocation = GenVars.dungeonLocation;
		int dungeonY = (int)((Main.worldSurface + Main.rockLayer) / 2.0) + ctx.HashRange(0, 5142, -200, 200);
		int dungeonYMax = (int)((Main.worldSurface + Main.rockLayer) / 2.0) + 200;
		int i = dungeonY;
		bool foundSolid = false;
		for (int j = 0; j < 10; j++)
		{
			if (WorldGenHelper.SolidTile(ctx, dungeonLocation, i + j))
			{
				foundSolid = true;
				break;
			}
		}
		if (!foundSolid)
		{
			for (; i < dungeonYMax && !WorldGenHelper.SolidTile(ctx, dungeonLocation, i + 10); i++)
			{
			}
		}
		if (drunkWorldGen)
		{
			i = (int)Main.worldSurface + 70;
		}

		// 注册世界级特征（地牢约 100-200 格宽）
		FeatureRegistry.Register(new WorldFeature("Dungeon", dungeonLocation, 200));

		// chunk 过滤：只对与当前 chunk 重叠的地牢执行 MakeDungeon
		long chunkMinX = ctx.ChunkStartX;
		long chunkMaxX = ctx.ChunkStartX + ctx.Geometry.Width;
		if (dungeonLocation - 200 <= chunkMaxX && dungeonLocation + 200 >= chunkMinX)
		{
			MakeDungeon(dungeonLocation, i);
		}
	}

	private void PassSlush(ChunkGenContext ctx)
	{
		for (int i = GenVars.snowTop; i < GenVars.snowBottom; i++)
		{
			for (int j = GenVars.snowMinX[i]; j < GenVars.snowMaxX[i]; j++)
			{
				switch (Main.tile[j, i].TileType)
				{
				case TileID.Silt:
					Main.tile[j, i].TileType = TileID.Slush;
					break;
				case TileID.Mud:
				{
					bool flag = true;
					int scanRadius = 3;
					for (int k = j - scanRadius; k <= j + scanRadius; k++)
					{
						for (int l = i - scanRadius; l <= i + scanRadius; l++)
						{
							if (Main.tile[k, l].TileType == TileID.JungleGrass || Main.tile[k, l].TileType == TileID.MushroomGrass || Main.tile[k, l].TileType == TileID.MushroomPlants || Main.tile[k, l].TileType == TileID.MushroomTrees)
							{
								flag = false;
								break;
							}
						}
					}
					if (flag)
					{
						Main.tile[j, i].TileType = TileID.Slush;
					}
					break;
				}
				case TileID.Stone:
					Main.tile[j, i].TileType = TileID.IceBlock;
					break;
				}
			}
		}
	}

	private void PassMountainCaves(ChunkGenContext ctx)
	{
		for (int i = 0; i < GenVars.numMCaves; i++)
		{
			int i2 = GenVars.mCaveX[i];
			int j = GenVars.mCaveY[i];
			CaveOpenater(i2, j);
			Cavinator(i2, j, ctx.HashRange(i, 4640, 40, 50));
		}
	}

	private void PassBeaches(ChunkGenContext ctx)
	{
		// 原版 Beaches 遍历世界最左端和最右端的海洋区域。
		// 无限世界改造：通过 GetBiome 判断 Ocean 群系区域，海洋像其他群系一样随机出现。
		// Ocean 群系区域内部：中心最深，两侧为海滩过渡。
		bool floridaStyle = false;
		bool floridaStyle2 = false;
		if (ctx.HashRange(0, 5018, 0, 4) == 0)
		{
			if (ctx.HashRange(0, 5019, 0, 2) == 0)
			{
				floridaStyle = true;
			}
			else
			{
				floridaStyle2 = true;
			}
		}

		for (int x = 0; x < ctx.Geometry.Width; x++)
		{
			long globalX = ctx.ChunkStartX + x;

			// 只处理 Ocean 群系的列
			if (GetBiome(globalX) != BiomeType.Ocean)
				continue;

			// 计算当前列在 Ocean 区域内的深度
			long regionIdx = GetBiomeRegionIndex(globalX);
			long regionStart = GetBiomeRegionStartX(regionIdx);
			long regionEnd = GetBiomeRegionStartX(regionIdx + 1);
			long distFromStart = globalX - regionStart;
			long distFromEnd = regionEnd - 1 - globalX;

			// depthCounter = 距离区域最近边缘的距离（越靠近中心越深）
			// 原版：左海洋 depthCounter = leftOceanEnd - globalX，右海洋 depthCounter = globalX - rightOceanStart
			// 这里取两侧距离的最小值，模拟"中心深两侧浅"的完整海洋
			int depthCounter = (int)Math.Min(distFromStart, distFromEnd);

			// 确定性计算该列的地表 Y
			double ws = ctx.GetWorldSurface(globalX);
			int surfaceY = (int)ws;
			if (surfaceY <= 0 || surfaceY >= Main.maxTilesY)
				continue;

			// 用区域索引做 hash seed，使同一 Ocean 区域使用一致的 florida 风格
			bool useFloridaLeft = floridaStyle;
			bool useFloridaRight = floridaStyle2;

			// 选择该侧的 florida 风格
			bool useFlorida = (distFromStart <= distFromEnd) ? useFloridaLeft : useFloridaRight;

			surfaceY += ctx.HashRange(globalX, 5021, 1, 5);

			// 累积 oceanDepth，与原版逻辑一致
			double oceanDepth = 1.0;
			for (int dc = 0; dc < depthCounter; dc++)
			{
				// 原版在 depthCounter > 30 时使用递减系数，否则直接 +1
				// 无限世界海洋区域宽度可能不同，用区域宽度代替原版的固定 30
				long regionWidth = regionEnd - regionStart;
				long edgeThreshold = Math.Max(regionWidth / 7, 30);
				long distFromEdge = (distFromStart <= distFromEnd) ? distFromStart - dc : distFromEnd - dc;
				if (distFromEdge > edgeThreshold - 30)
				{
					double increment = ctx.HashRange(dc, 9902, 10, 20);
					if (!useFlorida)
					{
						if (dc < 3) oceanDepth += increment * 0.2;
						else if (dc < 6) oceanDepth += increment * 0.15;
						else if (dc < 9) oceanDepth += increment * 0.1;
						else if (dc < 15) oceanDepth += increment * 0.07;
						else if (dc < 50) oceanDepth += increment * 0.05;
						else if (dc < 75) oceanDepth += increment * 0.04;
						else if (dc < 100) oceanDepth += increment * 0.03;
						else if (dc < 125) oceanDepth += increment * 0.02;
						else if (dc < 150) oceanDepth += increment * 0.01;
						else if (dc < 175) oceanDepth += increment * 0.005;
						else if (dc < 200) oceanDepth += increment * 0.001;
						else if (dc < 230) oceanDepth += increment * 0.01;
						else if (dc < 235) oceanDepth += increment * 0.05;
						else if (dc < 240) oceanDepth += increment * 0.1;
						else if (dc < 245) oceanDepth += increment * 0.05;
						else if (dc < 255) oceanDepth += increment * 0.01;
					}
					else
					{
						if (dc < 3) oceanDepth += increment * 0.001;
						else if (dc < 6) oceanDepth += increment * 0.002;
						else if (dc < 9) oceanDepth += increment * 0.004;
						else if (dc < 15) oceanDepth += increment * 0.007;
						else if (dc < 50) oceanDepth += increment * 0.01;
						else if (dc < 75) oceanDepth += increment * 0.014;
						else if (dc < 100) oceanDepth += increment * 0.019;
						else if (dc < 125) oceanDepth += increment * 0.027;
						else if (dc < 150) oceanDepth += increment * 0.038;
						else if (dc < 175) oceanDepth += increment * 0.052;
						else if (dc < 200) oceanDepth += increment * 0.08;
						else if (dc < 230) oceanDepth += increment * 0.12;
						else if (dc < 235) oceanDepth += increment * 0.16;
						else if (dc < 240) oceanDepth += increment * 0.27;
						else if (dc < 245) oceanDepth += increment * 0.43;
						else if (dc < 255) oceanDepth += increment * 0.6;
					}
				}
				else
				{
					oceanDepth += 1.0;
				}
			}

			int depthVariation = ctx.HashRange(globalX, 5022, 15, 20);
			for (int k = 0; k < Main.maxTilesY && (double)k < (double)surfaceY + oceanDepth + (double)depthVariation; k++)
			{
				Tile t = Main.tile[x, k];
				if ((double)k < (double)surfaceY + oceanDepth * 0.75 - 3.0)
				{
					t.HasTile = false;
					if (k > surfaceY)
					{
						t.LiquidAmount = byte.MaxValue;
						t.LiquidType = LiquidID.Water;
					}
					else if (k == surfaceY)
					{
						t.LiquidAmount = 127;
					}
				}
				else if (k > surfaceY)
				{
					t.TileType = TileID.Sand;
					t.HasTile = true;
				}
				t.WallType = WallID.None;
			}
		}
	}

	private void PassGems(ChunkGenContext ctx)
	{
		Main.tileSolid[484] = false;
		int chunkWorldXStart = Math.Max(0, (int)ctx.ChunkStartX);
		int chunkWorldXEnd = Math.Min(Main.maxTilesX, (int)(ctx.ChunkStartX + ctx.Geometry.Width));
		int chunkWorldYStart = Math.Max(0, ctx.ChunkStartY);
		int chunkWorldYEnd = Math.Min(Main.maxTilesY, ctx.ChunkStartY + ctx.Geometry.Height);
		for (int i = 63; i <= 68; i++)
		{
			double value = (double)(i - 63) / 6.0;
			double gemCount = 0.0;
			switch (i)
			{
			case 67:
				gemCount = (double)Main.maxTilesX * 0.5;
				break;
			case 66:
				gemCount = (double)Main.maxTilesX * 0.45;
				break;
			case 63:
				gemCount = (double)Main.maxTilesX * 0.3;
				break;
			case 65:
				gemCount = (double)Main.maxTilesX * 0.25;
				break;
			case 64:
				gemCount = (double)Main.maxTilesX * 0.1;
				break;
			case 68:
				gemCount = (double)Main.maxTilesX * 0.05;
				break;
			}
			gemCount *= 0.2;
			for (int j = 0; (double)j < gemCount; j++)
			{
				int gemX = ctx.HashRange(i * 10000 + j, 4641, 0, Main.maxTilesX);
				int gemY = ctx.HashRange(i * 10000 + j, 4642, (int)Main.worldSurface, Main.maxTilesY);
				if (gemX < chunkWorldXStart || gemX >= chunkWorldXEnd || gemY < chunkWorldYStart || gemY >= chunkWorldYEnd)
				{
					continue;
				}

				int attempts = 0;
				int gemLocalX = gemX - (int)ctx.ChunkStartX;
				int gemLocalY = gemY - ctx.ChunkStartY;
				while ((!ctx.Chunk[gemLocalX, gemLocalY].HasTile || ctx.Chunk[gemLocalX, gemLocalY].TileType != TileID.Stone) && attempts < 50)
				{
					gemX = ctx.HashRange(i * 10000 + j + attempts, 4643, 0, Main.maxTilesX);
					gemY = ctx.HashRange(i * 10000 + j + attempts, 4644, (int)Main.worldSurface, Main.maxTilesY);
					attempts++;
					if (gemX < chunkWorldXStart || gemX >= chunkWorldXEnd || gemY < chunkWorldYStart || gemY >= chunkWorldYEnd)
					{
						continue;
					}

					gemLocalX = gemX - (int)ctx.ChunkStartX;
					gemLocalY = gemY - ctx.ChunkStartY;
				}
				if (attempts < 50 && gemX >= chunkWorldXStart && gemX < chunkWorldXEnd && gemY >= chunkWorldYStart && gemY < chunkWorldYEnd)
				{
					double runnerX = gemX;
					double runnerY = gemY;
					double currentStrength = ctx.HashRange(i * 10000 + j, 4645, 2, 6);
					int steps = ctx.HashRange(i * 10000 + j, 4646, 3, 7);
					for (int step = 0; step < steps; step++)
					{
						double dirX = ctx.HashRange((long)gemX * 100 + step, 700, -100, 101) / 100.0;
						double dirY = ctx.HashRange((long)gemY * 100 + step, 701, -100, 101) / 100.0;
						runnerX += dirX * 2.0;
						runnerY += dirY * 2.0;

						int ix = (int)runnerX;
						int iy = (int)runnerY;
						int radius = (int)(currentStrength / 2.0);
						for (int dx = -radius; dx <= radius; dx++)
						{
							for (int dy = -radius; dy <= radius; dy++)
							{
								if (dx * dx + dy * dy > radius * radius)
								{
									continue;
								}

								int worldX = ix + dx;
								int worldY = iy + dy;
								if (worldX < chunkWorldXStart || worldX >= chunkWorldXEnd || worldY < chunkWorldYStart || worldY >= chunkWorldYEnd)
								{
									continue;
								}

								int localX = worldX - (int)ctx.ChunkStartX;
								int localY = worldY - ctx.ChunkStartY;
								TileSnapshot tile = ctx.Chunk[localX, localY];
								if (tile.HasTile && tile.TileType != i)
								{
									tile.HasTile = true;
									tile.TileType = (ushort)i;
									ctx.Chunk[localX, localY] = tile;
								}
							}
						}

						currentStrength += ctx.HashRange((long)gemX * 100 + step, 702, -1, 2);
						if (currentStrength < 1.0)
						{
							currentStrength = 1.0;
						}
					}
				}
			}
		}

		int slideWorldStart = Math.Max(5, chunkWorldXStart);
		int slideWorldEnd = Math.Min(Main.maxTilesX - 5, chunkWorldXEnd);
		int slideYWorldStart = Math.Max(10, chunkWorldYStart);
		int slideYWorldEnd = Math.Min(Main.maxTilesY - 10, chunkWorldYEnd);
		for (int k = 0; k < 2; k++)
		{
			int slideDir = 1;
			int slideStart = slideWorldStart;
			int slideEnd = slideWorldEnd;
			if (k == 1)
			{
				slideDir = -1;
				slideStart = slideWorldEnd - 1;
				slideEnd = slideWorldStart - 1;
			}
			if (slideWorldStart >= slideWorldEnd)
			{
				continue;
			}

			for (int l = slideStart; l != slideEnd; l += slideDir)
			{
				if (l <= GenVars.UndergroundDesertLocation.Left || l >= GenVars.UndergroundDesertLocation.Right)
				{
					int localL = l - (int)ctx.ChunkStartX;
					for (int m = slideYWorldStart; m < slideYWorldEnd; m++)
					{
						int localM = m - ctx.ChunkStartY;
						if (ctx.Chunk[localL, localM].HasTile
							&& ctx.Chunk[localL, localM + 1].HasTile
							&& Main.tileSand[ctx.Chunk[localL, localM].TileType]
							&& Main.tileSand[ctx.Chunk[localL, localM + 1].TileType])
						{
							ushort type = ctx.Chunk[localL, localM].TileType;
							int x = l + slideDir;
							int n = m + 1;
							if (x < chunkWorldXStart || x >= chunkWorldXEnd)
							{
								continue;
							}

							int localX = x - (int)ctx.ChunkStartX;
							if (!ctx.Chunk[localX, localM].HasTile && !ctx.Chunk[localX, n - ctx.ChunkStartY].HasTile)
							{
								for (; n < chunkWorldYEnd && !ctx.Chunk[localX, n - ctx.ChunkStartY].HasTile; n++)
								{
								}
								if (n >= chunkWorldYEnd)
								{
									continue;
								}

								n--;
								TileSnapshot source = ctx.Chunk[localL, localM];
								source.HasTile = false;
								ctx.Chunk[localL, localM] = source;
								TileSnapshot destination = ctx.Chunk[localX, n - ctx.ChunkStartY];
								destination.HasTile = true;
								destination.TileType = type;
								ctx.Chunk[localX, n - ctx.ChunkStartY] = destination;
							}
						}
					}
				}
			}
		}
	}

	private void PassGravitatingSand(ChunkGenContext ctx)
	{
		for (int i = 0; i < ctx.Geometry.Width; i++)
		{
			bool foundSolid = false;
			int lastSolidY = 0;
			for (int y = Main.maxTilesY - 1; y > 0; y--)
			{
				if (WorldGenHelper.SolidOrSlopedTile(ctx, i, y))
				{
					ushort type = Main.tile[i, y].TileType;
					if (foundSolid && y < (int)Main.worldSurface && y != lastSolidY - 1 && TileID.Sets.Falling[type])
					{
						for (int j = y; j < lastSolidY; j++)
						{
							Main.tile[i, j].ResetToType(type);
						}
					}
					foundSolid = true;
					lastSolidY = y;
				}
			}
		}
	}

	private void PassCreateOceanCaves(ChunkGenContext ctx)
	{
		int maxValue = 3;
		if (remixWorldGen)
		{
			maxValue = 2;
		}
		for (int i = 0; i < 2; i++)
		{
			if ((i != 0 || GenVars.dungeonSide <= 0) && (i != 1 || GenVars.dungeonSide >= 0) && (ctx.HashRange(i, 4647, 0, maxValue) == 0 || drunkWorldGen || tenthAnniversaryWorldGen))
			{
				int oceanCaveX = ctx.HashRange(i, 4648, 55, 95);
				if (i == 1)
				{
					oceanCaveX = ctx.HashRange(i, 4649, Main.maxTilesX - 95, Main.maxTilesX - 55);
				}
				int surfaceY;
				for (surfaceY = 0; !Main.tile[oceanCaveX, surfaceY].HasTile; surfaceY++)
				{
				}
				oceanCave(oceanCaveX, surfaceY);
			}
		}
	}

	private void PassShimmer(ChunkGenContext ctx)
	{
		int shimmerOffset = 50;
		int shimmerYMin = (int)(Main.worldSurface + Main.rockLayer) / 2 + shimmerOffset;
		int shimmerYMax = (int)((double)((Main.maxTilesY - 250) * 2) + Main.rockLayer) / 3;
		if (shimmerYMax > Main.maxTilesY - 330 - 100 - 30)
		{
			shimmerYMax = Main.maxTilesY - 330 - 100 - 30;
		}
		if (shimmerYMax <= shimmerYMin)
		{
			shimmerYMax = shimmerYMin + 50;
		}
		int shimmerY = ctx.HashRange(0, 5040, shimmerYMin, shimmerYMax);
		int shimmerX = ((GenVars.dungeonSide < 0) ? ctx.HashRange(0, 5041, (int)((double)Main.maxTilesX * 0.89), Main.maxTilesX - 200) : ctx.HashRange(0, 5042, 200, (int)((double)Main.maxTilesX * 0.11)));
		int tenthYMin = (int)Main.worldSurface + 150;
		int tenthYMax = (int)(Main.rockLayer + Main.worldSurface + 200.0) / 2;
		if (tenthYMax <= tenthYMin)
		{
			tenthYMax = tenthYMin + 50;
		}
		if (tenthAnniversaryWorldGen)
		{
			shimmerY = ctx.HashRange(1, 5043, tenthYMin, tenthYMax);
		}
		int attempt = 0;
		while (!ShimmerMakeBiome(shimmerX, shimmerY))
		{
			attempt++;
			if (tenthAnniversaryWorldGen && attempt < 10000)
			{
				shimmerY = ctx.HashRange(attempt * 2, 5044, tenthYMin, tenthYMax);
				shimmerX = ((GenVars.dungeonSide < 0) ? ctx.HashRange(attempt * 2, 5045, (int)((double)Main.maxTilesX * 0.89), Main.maxTilesX - 200) : ctx.HashRange(attempt * 2, 5046, 200, (int)((double)Main.maxTilesX * 0.11)));
			}
			else if (attempt > 20000)
			{
				shimmerY = ctx.HashRange(attempt * 2 + 1, 5047, (int)Main.worldSurface + 100 + 20, shimmerYMax);
				shimmerX = ((GenVars.dungeonSide < 0) ? ctx.HashRange(attempt * 2 + 1, 5048, (int)((double)Main.maxTilesX * 0.8), Main.maxTilesX - 200) : ctx.HashRange(attempt * 2 + 1, 5049, 200, (int)((double)Main.maxTilesX * 0.2)));
			}
			else
			{
				shimmerY = ctx.HashRange(attempt * 2 + 2, 5050, (int)(Main.worldSurface + Main.rockLayer) / 2 + 20, shimmerYMax);
				shimmerX = ((GenVars.dungeonSide < 0) ? ctx.HashRange(attempt * 2 + 2, 5051, (int)((double)Main.maxTilesX * 0.89), Main.maxTilesX - 200) : ctx.HashRange(attempt * 2 + 2, 5052, 200, (int)((double)Main.maxTilesX * 0.11)));
			}
		}
		GenVars.shimmerPosition = new Vector2D((double)shimmerX, (double)shimmerY);
		int protectRadius = 200;
		GenVars.structures.AddProtectedStructure(new Rectangle(shimmerX - protectRadius / 2, shimmerY - protectRadius / 2, protectRadius, protectRadius));
	}

	private void PassCleanUpDirt(ChunkGenContext ctx)
	{
		// 正向扫描：从左到右清除地表附近的泥土墙
		for (int x = 0; x < ctx.Geometry.Width; x++)
		{
			long globalX = ctx.ChunkStartX + x;
			// 需要访问 x-3..x+3 邻居，跳过边界
			if (x < 3 || x >= Main.maxTilesX - 3)
				continue;
			bool flag = true;
			for (int j = 0; (double)j < Main.worldSurface; j++)
			{
				if (flag)
				{
					if (Main.tile[x, j].WallType == WallID.DirtUnsafe || Main.tile[x, j].WallType == WallID.SnowWallUnsafe || Main.tile[x, j].WallType == WallID.JungleUnsafe || Main.tile[x, j].WallType == WallID.HiveUnsafe)
					{
						Main.tile[x, j].WallType = WallID.None;
					}
					if (Main.tile[x, j].TileType != TileID.Sand && Main.tile[x, j].TileType != TileID.Ebonsand && Main.tile[x, j].TileType != TileID.Crimsand)
					{
						if (Main.tile[x - 1, j].WallType == WallID.DirtUnsafe || Main.tile[x - 1, j].WallType == WallID.SnowWallUnsafe || Main.tile[x - 1, j].WallType == WallID.SnowWallUnsafe)
						{
							Main.tile[x - 1, j].WallType = WallID.None;
						}
						if ((Main.tile[x - 2, j].WallType == WallID.DirtUnsafe || Main.tile[x - 2, j].WallType == WallID.SnowWallUnsafe || Main.tile[x - 2, j].WallType == WallID.SnowWallUnsafe) && ctx.HashRange(globalX * 1000 + j, 3500, 0, 2) == 0)
						{
							Main.tile[x - 2, j].WallType = WallID.None;
						}
						if ((Main.tile[x - 3, j].WallType == WallID.DirtUnsafe || Main.tile[x - 3, j].WallType == WallID.SnowWallUnsafe || Main.tile[x - 3, j].WallType == WallID.SnowWallUnsafe) && ctx.HashRange(globalX * 1000 + j, 3501, 0, 2) == 0)
						{
							Main.tile[x - 3, j].WallType = WallID.None;
						}
						if (Main.tile[x + 1, j].WallType == WallID.DirtUnsafe || Main.tile[x + 1, j].WallType == WallID.SnowWallUnsafe || Main.tile[x + 1, j].WallType == WallID.SnowWallUnsafe)
						{
							Main.tile[x + 1, j].WallType = WallID.None;
						}
						if ((Main.tile[x + 2, j].WallType == WallID.DirtUnsafe || Main.tile[x + 2, j].WallType == WallID.SnowWallUnsafe || Main.tile[x + 2, j].WallType == WallID.SnowWallUnsafe) && ctx.HashRange(globalX * 1000 + j, 3502, 0, 2) == 0)
						{
							Main.tile[x + 2, j].WallType = WallID.None;
						}
						if ((Main.tile[x + 3, j].WallType == WallID.DirtUnsafe || Main.tile[x + 3, j].WallType == WallID.SnowWallUnsafe || Main.tile[x + 3, j].WallType == WallID.SnowWallUnsafe) && ctx.HashRange(globalX * 1000 + j, 3503, 0, 2) == 0)
						{
							Main.tile[x + 3, j].WallType = WallID.None;
						}
						if (Main.tile[x, j].HasTile)
						{
							flag = false;
						}
					}
				}
				else if (Main.tile[x, j].WallType == WallID.None && Main.tile[x, j + 1].WallType == WallID.None && Main.tile[x, j + 2].WallType == WallID.None && Main.tile[x, j + 3].WallType == WallID.None && Main.tile[x, j + 4].WallType == WallID.None && Main.tile[x - 1, j].WallType == WallID.None && Main.tile[x + 1, j].WallType == WallID.None && Main.tile[x - 2, j].WallType == WallID.None && Main.tile[x + 2, j].WallType == WallID.None && !Main.tile[x, j].HasTile && !Main.tile[x, j + 1].HasTile && !Main.tile[x, j + 2].HasTile && !Main.tile[x, j + 3].HasTile)
				{
					flag = true;
				}
			}
		}
		// 反向扫描：从右到左
		for (int x = Main.maxTilesX - 5; x >= 5; x--)
		{
			long globalX = ctx.ChunkStartX + x;
			if (x < 5 || x >= Main.maxTilesX - 5)
				continue;
			bool flag2 = true;
			for (int k = 0; (double)k < Main.worldSurface; k++)
			{
				if (flag2)
				{
					if (Main.tile[x, k].WallType == WallID.DirtUnsafe || Main.tile[x, k].WallType == WallID.SnowWallUnsafe || Main.tile[x, k].WallType == WallID.JungleUnsafe)
					{
						Main.tile[x, k].WallType = WallID.None;
					}
					if (Main.tile[x, k].TileType != TileID.Sand)
					{
						if (Main.tile[x - 1, k].WallType == WallID.DirtUnsafe || Main.tile[x - 1, k].WallType == WallID.SnowWallUnsafe || Main.tile[x - 1, k].WallType == WallID.SnowWallUnsafe)
						{
							Main.tile[x - 1, k].WallType = WallID.None;
						}
						if ((Main.tile[x - 2, k].WallType == WallID.DirtUnsafe || Main.tile[x - 2, k].WallType == WallID.SnowWallUnsafe || Main.tile[x - 2, k].WallType == WallID.SnowWallUnsafe) && ctx.HashRange(globalX * 1000 + k, 3504, 0, 2) == 0)
						{
							Main.tile[x - 2, k].WallType = WallID.None;
						}
						if ((Main.tile[x - 3, k].WallType == WallID.DirtUnsafe || Main.tile[x - 3, k].WallType == WallID.SnowWallUnsafe || Main.tile[x - 3, k].WallType == WallID.SnowWallUnsafe) && ctx.HashRange(globalX * 1000 + k, 3505, 0, 2) == 0)
						{
							Main.tile[x - 3, k].WallType = WallID.None;
						}
						if (Main.tile[x + 1, k].WallType == WallID.DirtUnsafe || Main.tile[x + 1, k].WallType == WallID.SnowWallUnsafe || Main.tile[x + 1, k].WallType == WallID.SnowWallUnsafe)
						{
							Main.tile[x + 1, k].WallType = WallID.None;
						}
						if ((Main.tile[x + 2, k].WallType == WallID.DirtUnsafe || Main.tile[x + 2, k].WallType == WallID.SnowWallUnsafe || Main.tile[x + 2, k].WallType == WallID.SnowWallUnsafe) && ctx.HashRange(globalX * 1000 + k, 3506, 0, 2) == 0)
						{
							Main.tile[x + 2, k].WallType = WallID.None;
						}
						if ((Main.tile[x + 3, k].WallType == WallID.DirtUnsafe || Main.tile[x + 3, k].WallType == WallID.SnowWallUnsafe || Main.tile[x + 3, k].WallType == WallID.SnowWallUnsafe) && ctx.HashRange(globalX * 1000 + k, 3507, 0, 2) == 0)
						{
							Main.tile[x + 3, k].WallType = WallID.None;
						}
						if (Main.tile[x, k].HasTile)
						{
							flag2 = false;
						}
					}
				}
				else if (Main.tile[x, k].WallType == WallID.None && Main.tile[x, k + 1].WallType == WallID.None && Main.tile[x, k + 2].WallType == WallID.None && Main.tile[x, k + 3].WallType == WallID.None && Main.tile[x, k + 4].WallType == WallID.None && Main.tile[x - 1, k].WallType == WallID.None && Main.tile[x + 1, k].WallType == WallID.None && Main.tile[x - 2, k].WallType == WallID.None && Main.tile[x + 2, k].WallType == WallID.None && !Main.tile[x, k].HasTile && !Main.tile[x, k + 1].HasTile && !Main.tile[x, k + 2].HasTile && !Main.tile[x, k + 3].HasTile)
				{
					flag2 = true;
				}
			}
		}
	}

	private void PassPyramids(ChunkGenContext ctx)
	{
		Rectangle undergroundDesertLocation = GenVars.UndergroundDesertLocation;

		long chunkMinX = ctx.ChunkStartX;
		long chunkMaxX = ctx.ChunkStartX + ctx.Geometry.Width;

		if (Main.tenthAnniversaryWorld)
		{
			int x = undergroundDesertLocation.Center.X;
			int j = undergroundDesertLocation.Top - 10;

			// 注册世界级特征
			FeatureRegistry.Register(new WorldFeature("Pyramids", x, 100));

			// chunk 过滤
			if (x - 100 <= chunkMaxX && x + 100 >= chunkMinX)
			{
				Pyramid(x, j);
			}
		}
		for (int i = 0; i < GenVars.numPyr; i++)
		{
			int pyrX = GenVars.PyrX[i];
			int k = GenVars.PyrY[i];
			if (pyrX > 300 && pyrX < Main.maxTilesX - 300 && (GenVars.dungeonSide >= 0 || !((double)pyrX < (double)GenVars.dungeonX + (double)Main.maxTilesX * 0.15)) && (GenVars.dungeonSide <= 0 || !((double)pyrX > (double)GenVars.dungeonX - (double)Main.maxTilesX * 0.15)) && (!Main.tenthAnniversaryWorld || !undergroundDesertLocation.Contains(pyrX, k)))
			{
				// 用 GetWorldSurface 替代扫描 Main.tile 查找地表 Y
				int surfaceY = (int)ctx.GetWorldSurface(pyrX);
				if (surfaceY > 0 && surfaceY < Main.maxTilesY)
				{
					k = surfaceY;
				}
				if (!((double)k >= Main.worldSurface))
				{
					// 检查沙子：仍需读 Main.tile，因为这是 Place 前验证
					if (k >= 0 && k < Main.maxTilesY && Main.tile[pyrX, k].TileType == TileID.Sand)
					{
						int minDistToOtherPyr = Main.maxTilesX;
						for (int l = 0; l < i; l++)
						{
							int dist = Math.Abs(pyrX - GenVars.PyrX[l]);
							if (dist < minDistToOtherPyr)
							{
								minDistToOtherPyr = dist;
							}
						}
						int minSpacing = 220;
						if (drunkWorldGen)
						{
							minSpacing /= 2;
						}
						if (minDistToOtherPyr >= minSpacing)
						{
							// 注册世界级特征
							FeatureRegistry.Register(new WorldFeature("Pyramids", pyrX, 100));

							// chunk 过滤
							if (pyrX - 100 <= chunkMaxX && pyrX + 100 >= chunkMinX)
							{
								k--;
								Pyramid(pyrX, k);
							}
						}
					}
				}
			}
		}
	}

	private void PassDirtRockWallRunner(ChunkGenContext ctx)
	{
		for (int i = 0; i < ctx.Geometry.Width; i++)
		{
			int dirtX = ctx.HashRange(i, 5053, 10, Main.maxTilesX - 10);
			int dirtY = ctx.HashRange(i, 5054, 10, (int)Main.worldSurface);
			if (Main.tile[dirtX, dirtY].WallType == WallID.DirtUnsafe)
			{
				DirtyRockRunner(dirtX, dirtY);
			}
		}
	}

	private void PassLivingTrees(ChunkGenContext ctx)
	{
		int jungleAvoidRadius = 200;
		double worldScaleFactor = (double)Main.maxTilesX / 4200.0;
		int treeCount = ctx.HashRange(0, 5055, 0, (int)(2.0 * worldScaleFactor) + 1);
		if (treeCount == 0 && ctx.HashRange(0, 5056, 0, 2) == 0)
		{
			treeCount++;
		}
		if (drunkWorldGen)
		{
			treeCount += (int)(2.0 * worldScaleFactor);
		}
		else if (Main.tenthAnniversaryWorld)
		{
			treeCount += (int)(3.0 * worldScaleFactor);
		}
		else if (remixWorldGen)
		{
			treeCount += (int)(2.0 * worldScaleFactor);
		}
		for (int i = 0; i < treeCount; i++)
		{
			bool placed = false;
			int attempt = 0;
			while (!placed)
			{
				attempt++;
				if (attempt > Main.maxTilesX / 2)
				{
					placed = true;
				}
				int treeX = ctx.HashRange(i * 1000 + attempt, 5057, beachDistance, Main.maxTilesX - beachDistance);
				if (tenthAnniversaryWorldGen && !remixWorldGen)
				{
					treeX = ctx.HashRange(i * 1000 + attempt, 5058, (int)((double)Main.maxTilesX * 0.15), (int)((float)Main.maxTilesX * 0.85f));
				}
				if (treeX <= Main.maxTilesX / 2 - jungleAvoidRadius || treeX >= Main.maxTilesX / 2 + jungleAvoidRadius)
				{
					int j;
					for (j = 0; !Main.tile[treeX, j].HasTile && (double)j < Main.worldSurface; j++)
					{
					}
					if (Main.tile[treeX, j].TileType == TileID.Dirt)
					{
						j--;
						if (j > 150)
						{
							bool safeToPlace = true;
							for (int k = treeX - 50; k < treeX + 50; k++)
							{
								for (int l = j - 50; l < j + 50; l++)
								{
									if (Main.tile[k, l].HasTile)
									{
										switch (Main.tile[k, l].TileType)
										{
										case TileID.BlueDungeonBrick:
										case TileID.GreenDungeonBrick:
										case TileID.PinkDungeonBrick:
										case TileID.Cloud:
										case TileID.RainCloud:
										case TileID.SnowCloud:
										case TileID.CrackedBlueDungeonBrick:
										case TileID.CrackedGreenDungeonBrick:
										case TileID.CrackedPinkDungeonBrick:
											safeToPlace = false;
											break;
										}
									}
								}
							}
							for (int m = 0; m < GenVars.numMCaves; m++)
							{
								if (treeX > GenVars.mCaveX[m] - 50 && treeX < GenVars.mCaveX[m] + 50)
								{
									safeToPlace = false;
									break;
								}
							}
							if (safeToPlace)
							{
								placed = GrowLivingTree(treeX, j);
								if (placed)
								{
									for (int n = -1; n <= 1; n++)
									{
										if (n != 0)
										{
											int patchX = treeX;
											int patchSteps = ctx.HashRange(i * 100 + n, 5057, 0, 4);
											if (drunkWorldGen || Main.tenthAnniversaryWorld)
											{
												patchSteps += ctx.HashRange(i * 100 + n, 5058, 2, 5);
											}
											else if (remixWorldGen)
											{
												patchSteps += ctx.HashRange(i * 100, 5059, 1, 6);
											}
											for (int step = 0; step < patchSteps; step++)
											{
												patchX += ctx.HashRange(i * 100 + step, 5060, 13, 31) * n;
												if (patchX <= Main.maxTilesX / 2 - jungleAvoidRadius || patchX >= Main.maxTilesX / 2 + jungleAvoidRadius)
												{
													int patchY = j;
													if (Main.tile[patchX, patchY].HasTile)
													{
														while (Main.tile[patchX, patchY].HasTile)
														{
															patchY--;
														}
													}
													else
													{
														for (; !Main.tile[patchX, patchY].HasTile; patchY++)
														{
														}
														patchY--;
													}
													safeToPlace = true;
													for (int ckX = treeX - 50; ckX < treeX + 50; ckX++)
													{
														for (int ckY = j - 50; ckY < j + 50; ckY++)
														{
															if (Main.tile[ckX, ckY].HasTile)
															{
																switch (Main.tile[ckX, ckY].TileType)
																{
																case TileID.BlueDungeonBrick:
																case TileID.GreenDungeonBrick:
																case TileID.PinkDungeonBrick:
																case TileID.Cloud:
																case TileID.RainCloud:
																case TileID.SnowCloud:
																case TileID.CrackedBlueDungeonBrick:
																case TileID.CrackedGreenDungeonBrick:
																case TileID.CrackedPinkDungeonBrick:
																	safeToPlace = false;
																	break;
																}
															}
														}
													}
													if (safeToPlace)
													{
														GrowLivingTree(patchX, patchY, patch: true);
													}
												}
											}
										}
									}
								}
							}
						}
					}
				}
			}
		}
		Main.tileSolid[192] = false;
	}

	private void PassWoodTreeWalls(ChunkGenContext ctx)
	{
		for (int i = 25; i < Main.maxTilesX - 25; i++)
		{
			for (int j = 25; (double)j < Main.worldSurface; j++)
			{
				if (Main.tile[i, j].TileType == TileID.LivingWood || Main.tile[i, j - 1].TileType == TileID.LivingWood || Main.tile[i - 1, j].TileType == TileID.LivingWood || Main.tile[i + 1, j].TileType == TileID.LivingWood || Main.tile[i, j + 1].TileType == TileID.LivingWood)
				{
					bool flag = true;
					for (int k = i - 1; k <= i + 1; k++)
					{
						for (int l = j - 1; l <= j + 1; l++)
						{
							if (k != i && l != j && Main.tile[k, l].TileType != TileID.LivingWood && Main.tile[k, l].WallType != WallID.LivingWoodUnsafe)
							{
								flag = false;
							}
						}
					}
					if (flag)
					{
						Main.tile[i, j].WallType = WallID.LivingWoodUnsafe;
					}
				}
			}
		}
	}

	private void PassAltars(ChunkGenContext ctx)
	{
		Main.tileSolid[484] = false;
		// 无限世界改造：altarCount 基于 chunk 宽度按原版密度比例缩放
		int altarCount = (int)((double)(ctx.Geometry.Width * Main.maxTilesY) * 3.3E-06);
		if (remixWorldGen)
		{
			altarCount *= 3;
		}
		if (altarCount < 1) altarCount = 1;
		for (int i = 0; i < altarCount; i++)
		{
			for (int j = 0; j < 1000; j++)
			{
				long altarGlobalX = ctx.ChunkStartX + ctx.HashRange(i * 10000 + j, 5061, 0, ctx.Geometry.Width);
				int altarX = (int)altarGlobalX;
				int altarY = ctx.HashRange(i * 10000 + j, 5063, (int)(Main.worldSurface * 2.0 + Main.rockLayer) / 3, (int)(Main.rockLayer + (double)((Main.maxTilesY - 350) * 2)) / 3);
				if (remixWorldGen)
				{
					altarY = ctx.HashRange(i * 10000 + j, 5064, 100, (int)((double)Main.maxTilesY * 0.9));
				}
				if (WorldGenHelper.OceanDepths(ctx, altarX, altarY) || Vector2D.Distance(new Vector2D((double)altarX, (double)altarY), GenVars.shimmerPosition) < (double)shimmerSafetyDistance)
				{
					continue;
				}
				int style = (crimson ? 1 : 0);
				if (drunkWorldGen)
				{
					style = ((GenVars.crimsonLeft ? (altarX < Main.maxTilesX / 2) : (altarX >= Main.maxTilesX / 2)) ? 1 : 0);
				}
				if (!IsTileNearby(altarX, altarY, 26, 3))
				{
					WorldGenHelper.Place3x2(ctx, altarX, altarY, 26, style);
				}
				if (Main.tile[altarX, altarY].TileType == TileID.DemonAltar)
				{
					break;
				}
			}
		}
	}

	private void PassWetJungle(ChunkGenContext ctx)
	{
		for (int i = 0; i < ctx.Geometry.Width; i++)
		{
			for (int j = (int)GenVars.worldSurfaceLow; (double)j < Main.worldSurface - 1.0; j++)
			{
				if (Main.tile[i, j].HasTile)
				{
					if (Main.tile[i, j].TileType == TileID.JungleGrass)
					{
						Main.tile[i, j - 1].LiquidAmount = byte.MaxValue;
						Main.tile[i, j - 2].LiquidAmount = byte.MaxValue;
					}
					break;
				}
			}
		}
	}

	private void PassJungleTemple(ChunkGenContext ctx)
	{
		int attempt = 0;
		long innerIter = 0L;
		double spreadFactor = 0.25;
		bool flag = false;
		int templeX = 0;
		int templeY = 0;

		long chunkMinX = ctx.ChunkStartX;
		long chunkMaxX = ctx.ChunkStartX + ctx.Geometry.Width;

		while (true)
		{
			int yMin = (int)Main.rockLayer;
			int yMax = Main.maxTilesY - 500;
			if (yMin > yMax - 1)
			{
				yMin = yMax - 1;
			}
			templeY = ctx.HashRange(attempt, 5069, yMin, yMax);
			templeX = (int)(((ctx.HashDouble(attempt, 5070) * spreadFactor + 0.1) * (double)(-GenVars.dungeonSide) + 0.5) * (double)Main.maxTilesX);
			if (remixWorldGen)
			{
				if (notTheBees)
				{
					templeX = ((GenVars.dungeonSide <= 0) ? ctx.HashRange(attempt, 5071, (int)((double)Main.maxTilesX * 0.6), (int)((double)Main.maxTilesX * 0.8)) : ctx.HashRange(attempt, 5072, (int)((double)Main.maxTilesX * 0.2), (int)((double)Main.maxTilesX * 0.4)));
				}
				else
				{
					// 原版拒绝采样 → HashRangeSplit
					templeX = ctx.HashRangeSplit(attempt, 5073, (int)(Main.maxTilesX * 0.2), (int)(Main.maxTilesX * 0.8) + 1, (int)(Main.maxTilesX * 0.4) + 1, (int)(Main.maxTilesX * 0.6));
				}
				while (Main.tile[templeX, templeY].HasTile || Main.tile[templeX, templeY].WallType > WallID.None || (double)templeY > Main.worldSurface - 5.0)
				{
					templeY--;
				}
				templeY++;
				if (Main.tile[templeX, templeY].HasTile && (Main.tile[templeX, templeY].TileType == TileID.JungleGrass || Main.tile[templeX, templeY].TileType == TileID.Mud))
				{
					int checkRadius = 10;
					bool flag2 = false;
					// 修复反编译器错误：原版 IL 中上界是 templeX + checkRadius
					for (int i = templeX - checkRadius; i <= templeX + checkRadius; i++)
					{
						// 修复反编译器错误：原版 IL 中上界是 templeY + checkRadius
						for (int j = templeY - checkRadius; j < templeY + checkRadius; j++)
						{
							if (i >= 0 && i < Main.maxTilesX && j >= 0 && j < Main.maxTilesY
								&& (Main.tile[i, j].TileType == TileID.LivingWood || Main.tileDungeon[Main.tile[i, j].TileType]))
							{
								flag2 = true;
							}
						}
					}
					if (!flag2)
					{
						flag = true;
						templeY -= 10 + ctx.HashRange(attempt, 5075, 0, 10);
						break;
					}
				}
			}
			else if (Main.tile[templeX, templeY].HasTile && Main.tile[templeX, templeY].TileType == TileID.JungleGrass)
			{
				flag = true;
				break;
			}
			if (innerIter++ > 2000000)
			{
				if (spreadFactor == 0.35)
				{
					attempt++;
					if (attempt > 10)
					{
						break;
					}
				}
				spreadFactor = Math.Min(0.35, spreadFactor + 0.05);
				innerIter = 0L;
			}
		}
		if (!flag)
		{
			templeX = Main.maxTilesX - GenVars.dungeonX;
			templeY = (int)Main.rockLayer + 100;
			if (remixWorldGen)
			{
				templeX = (notTheBees ? ((GenVars.dungeonSide > 0) ? ((int)((double)Main.maxTilesX * 0.3)) : ((int)((double)Main.maxTilesX * 0.7))) : ((GenVars.dungeonSide > 0) ? ((int)((double)Main.maxTilesX * 0.4)) : ((int)((double)Main.maxTilesX * 0.6))));
			}
		}

		// 注册世界级特征（丛林神庙约 60x40 格）
		const int templeBoundingRadius = 60;
		FeatureRegistry.Register(new WorldFeature("JungleTemple", templeX, templeBoundingRadius));

		// chunk 过滤：只对与当前 chunk 重叠的神庙执行 makeTemple
		if (templeX - templeBoundingRadius <= chunkMaxX && templeX + templeBoundingRadius >= chunkMinX)
		{
			makeTemple(templeX, templeY);
		}
	}

	private void PassHives(ChunkGenContext ctx)
	{
		double worldScale = (double)Main.maxTilesX / 4200.0;
		double hiveQuota = 1 + ctx.HashRange(0, 5100, (int)(5.0 * worldScale), (int)(8.0 * worldScale));
		if (drunkWorldGen)
		{
			hiveQuota *= 0.667;
		}
		int attemptsLeft = 10000;
		// TODO: 原版 Biome.Place 内部用 GenBase._tiles 无边界检查，需要制作无限世界版本
		HiveBiome hiveBiome = GenVars.configuration.CreateBiome<HiveBiome>();
		HoneyPatchBiome honeyPatchBiome = GenVars.configuration.CreateBiome<HoneyPatchBiome>();
		while (hiveQuota > 0.0 && attemptsLeft > 0)
		{
			attemptsLeft--;
			Point val = RandomWorldPoint((int)(Main.worldSurface + Main.rockLayer) >> 1, 20, 300, 20);
			if (drunkWorldGen)
			{
				RandomWorldPoint((int)Main.worldSurface, 20, 300, 20);
			}
			if (hiveBiome.Place(val, GenVars.structures))
			{
				hiveQuota -= 1.0;
				int patchTarget = ctx.HashRange(attemptsLeft, 5101, 0, 5);
				int patchesPlaced = 0;
				int patchAttempts = 10000;
				while (patchesPlaced < patchTarget && patchAttempts > 0)
				{
					double dist = ctx.HashRange(patchesPlaced * 100 + patchAttempts, 5102, 30, 91);
					double angle = ctx.HashRange(patchesPlaced * 100 + patchAttempts, 5103, 0, 6283) / 1000.0;
					int patchX = (int)(Math.Cos(angle) * dist) + val.X;
					int patchY = (int)(Math.Sin(angle) * dist) + val.Y;
					patchAttempts--;
					if (patchX > 50 && patchX < Main.maxTilesX - 50 && honeyPatchBiome.Place(new Point(patchX, patchY), GenVars.structures))
					{
						patchesPlaced++;
					}
				}
			}
		}
	}

	private void PassJungleChests(ChunkGenContext ctx)
	{
		int chestX = ctx.HashRange(0, 5110, 40, Main.maxTilesX - 40);
		int chestY = ctx.HashRange(0, 5111, (int)(Main.worldSurface + Main.rockLayer) / 2, Main.maxTilesY - 400);
		double chestCount = ctx.HashRange(0, 5112, 7, 12);
		chestCount *= (double)Main.maxTilesX / 4200.0;
		int attempt = 0;
		Rectangle area = default(Rectangle);
		for (int i = 0; (double)i < chestCount; i++)
		{
			bool flag = true;
			while (flag)
			{
				attempt++;
				chestX = ctx.HashRange(i * 100 + attempt, 5083, 40, Main.maxTilesX / 2 - 40);
				if (GenVars.dungeonSide < 0)
				{
					chestX += Main.maxTilesX / 2;
				}
				chestY = ctx.HashRange(i * 100 + attempt, 5084, (int)(Main.worldSurface + Main.rockLayer) / 2, Main.maxTilesY - 400);
				int halfW = ctx.HashRange(i * 100 + attempt, 5085, 2, 4);
				int halfH = ctx.HashRange(i * 100 + attempt, 5086, 2, 4);
				area = new Rectangle(chestX - halfW - 1, chestY - halfH - 1, halfW + 1, halfH + 1);
				if (Main.tile[chestX, chestY].TileType == TileID.JungleGrass)
				{
					int scanRadius = 30;
					flag = false;
					for (int j = chestX - scanRadius; j < chestX + scanRadius; j += 3)
					{
						for (int k = chestY - scanRadius; k < chestY + scanRadius; k += 3)
						{
							if (Main.tile[j, k].HasTile && (Main.tile[j, k].TileType == TileID.Hive || Main.tile[j, k].TileType == TileID.HoneyBlock || Main.tile[j, k].TileType == TileID.LihzahrdBrick || Main.tile[j, k].TileType == TileID.IridescentBrick || Main.tile[j, k].TileType == TileID.Mudstone))
							{
								flag = true;
							}
							if (Main.tile[j, k].WallType == WallID.HiveUnsafe || Main.tile[j, k].WallType == WallID.LihzahrdBrickUnsafe)
							{
								flag = true;
							}
						}
					}
					if (!GenVars.structures.CanPlace(area, 1))
					{
						flag = true;
					}
				}
				if (!flag)
				{
					ushort wallType = 0;
					if (GenVars.jungleHut == 119)
					{
						wallType = 23;
					}
					else if (GenVars.jungleHut == 120)
					{
						wallType = 24;
					}
					else if (GenVars.jungleHut == 158)
					{
						wallType = 42;
					}
					else if (GenVars.jungleHut == 175)
					{
						wallType = 45;
					}
					else if (GenVars.jungleHut == 45)
					{
						wallType = 10;
					}
					for (int l = chestX - halfW - 1; l <= chestX + halfW + 1; l++)
					{
						for (int m = chestY - halfH - 1; m <= chestY + halfH + 1; m++)
						{
							Tile t18 = Main.tile[l,  m];
							t18.HasTile = true;
							t18.TileType = GenVars.jungleHut;
							t18.LiquidAmount = 0;
							t18.LiquidType = LiquidID.Water;
						}
					}
					for (int n = chestX - halfW; n <= chestX + halfW; n++)
					{
						for (int innerY = chestY - halfH; innerY <= chestY + halfH; innerY++)
						{
							Tile t19 = Main.tile[n,  innerY];
							t19.HasTile = false;
							t19.WallType = wallType;
						}
					}
					bool torchPlaced = false;
					int torchAttempt = 0;
					while (!torchPlaced && torchAttempt < 100)
					{
						torchAttempt++;
						int torchX = ctx.HashRange(i * 100 + torchAttempt, 5087, chestX - halfW, chestX + halfW + 1);
						int torchY = ctx.HashRange(i * 100 + torchAttempt, 5088, chestY - halfH, chestY + halfH - 2);
						WorldGenHelper.PlaceTile(ctx, torchX, torchY, 4, mute: true, forced: false, -1, 3);
						if (TileID.Sets.Torch[Main.tile[torchX, torchY].TileType])
						{
							torchPlaced = true;
						}
					}
					for (int doorX = chestX - halfW - 1; doorX <= chestX + halfW + 1; doorX++)
					{
						for (int doorY = chestY + halfH - 2; doorY <= chestY + halfH; doorY++)
						{
							Tile t20 = Main.tile[doorX,  doorY];
							t20.HasTile = false;
						}
					}
					for (int clearX = chestX - halfW - 1; clearX <= chestX + halfW + 1; clearX++)
					{
						for (int clearY = chestY + halfH - 2; clearY <= chestY + halfH - 1; clearY++)
						{
							Tile t21 = Main.tile[clearX,  clearY];
							t21.HasTile = false;
						}
					}
					for (int fillX = chestX - halfW - 1; fillX <= chestX + halfW + 1; fillX++)
					{
						int fillDepth = 4;
						int fillY = chestY + halfH + 2;
						while (!Main.tile[fillX, fillY].HasTile && fillY < Main.maxTilesY && fillDepth > 0)
						{
							Tile t22 = Main.tile[fillX,  fillY];
							t22.HasTile = true;
							t22.TileType = TileID.Mud;
							fillY++;
							fillDepth--;
						}
					}
					halfW -= ctx.HashRange(i * 100, 5089, 1, 3);
					int roofY = chestY - halfH - 2;
					while (halfW > -1)
					{
						for (int roofX = chestX - halfW - 1; roofX <= chestX + halfW + 1; roofX++)
						{
							Tile t23 = Main.tile[roofX,  roofY];
							t23.HasTile = true;
							t23.TileType = GenVars.jungleHut;
						}
						halfW -= ctx.HashRange(i * 100 + roofY, 5090, 1, 3);
						roofY--;
					}
					GenVars.JChestX[GenVars.numJChests] = chestX;
					GenVars.JChestY[GenVars.numJChests] = chestY;
					GenVars.structures.AddProtectedStructure(area);
					GenVars.numJChests++;
					attempt = 0;
				}
				else if (attempt > Main.maxTilesX * 10)
				{
					i++;
					attempt = 0;
					break;
				}
			}
		}
		Main.tileSolid[137] = false;
	}

	private void PassSettleLiquids(ChunkGenContext ctx)
	{
		if (notTheBees)
		{
			WorldGenHelper.NotTheBees(ctx);
		}
		Liquid.worldGenTilesIgnoreWater(ignoreSolids: true);
		WorldGenHelper.QuickWater(ctx, 3);
		WaterCheck();
		int settlePass = 0;
		Liquid.quickSettle = true;
		int maxSettlePasses = 10;
		while (settlePass < maxSettlePasses)
		{
			int initialLiquidCount = Liquid.numLiquid + LiquidBuffer.numLiquidBuffer;
			settlePass++;
			double bestProgress = 0.0;
			int stepBudget = initialLiquidCount * 5;
			while (Liquid.numLiquid > 0)
			{
				stepBudget--;
				if (stepBudget < 0)
				{
					break;
				}
				double currentProgress = (double)(initialLiquidCount - (Liquid.numLiquid + LiquidBuffer.numLiquidBuffer)) / (double)initialLiquidCount;
				if (Liquid.numLiquid + LiquidBuffer.numLiquidBuffer > initialLiquidCount)
				{
					initialLiquidCount = Liquid.numLiquid + LiquidBuffer.numLiquidBuffer;
				}
				if (currentProgress > bestProgress)
				{
					bestProgress = currentProgress;
				}
				else
				{
					currentProgress = bestProgress;
				}
				if (settlePass == 1)
				{
				}
				int threshold = 10;
				if (settlePass > threshold)
				{
					threshold = settlePass;
				}
				Liquid.UpdateLiquid();
			}
			WaterCheck();
		}
		Liquid.quickSettle = false;
		Liquid.worldGenTilesIgnoreWater(ignoreSolids: false);
		Main.tileSolid[484] = false;
	}

	private void PassRemoveWaterFromSand(ChunkGenContext ctx)
	{
		for (int x = 0; x < ctx.Geometry.Width; x++)
		{
			long globalX = ctx.ChunkStartX + x;
			// 跳过世界边缘附近（原版 400 格缓冲区）
			if (globalX < 400 || globalX >= 4200 - 400)
				continue;
			for (int j = 100; (double)j < Main.worldSurface - 1.0; j++)
			{
				if (Main.tile[x, j].HasTile)
				{
					ushort type = Main.tile[x, j].TileType;
					if (type == 53 || type == 396 || type == 397 || type == 404 || type == 407 || type == 151)
					{
						int scanY = j;
						while (scanY > 100)
						{
							scanY--;
							if (Main.tile[x, scanY].HasTile)
							{
								break;
							}
							Main.tile[x, scanY].LiquidAmount = 0;
						}
					}
					break;
				}
			}
		}
		Main.tileSolid[192] = true;
	}

	private void PassOasis(ChunkGenContext ctx)
	{
		if (!notTheBees)
		{
			int oasisCount = Main.maxTilesX / 2100;
			oasisCount += ctx.HashRange(0, 4650, 0, 2);
			for (int i = 0; i < oasisCount; i++)
			{
				int oasisMinX = beachDistance + 300;
				int oasisAttempts = Main.maxTilesX * 2;
				while (oasisAttempts > 0)
				{
					oasisAttempts--;
					int x = ctx.HashRange(i * 1000 + oasisAttempts, 4651, oasisMinX, Main.maxTilesX - oasisMinX);
					int y = ctx.HashRange(i * 1000 + oasisAttempts, 4652, 100, (int)Main.worldSurface);
					if (PlaceOasis(x, y))
					{
						oasisAttempts = -1;
					}
				}
			}
		}
	}

	private void PassShellPiles(ChunkGenContext ctx)
	{
		if (dontStarveWorldGen)
		{
			int targetPiles = (int)(5.0 * ((double)ctx.Geometry.Width / 4200.0));
			int pilesPlaced = 0;
			for (int i = 0; i < 80; i++)
			{
				long pileGlobalX = ctx.ChunkStartX + ctx.HashRange(i, 4653, 0, ctx.Geometry.Width);
				// 无限世界改造：用 GetBiome 排除 Jungle 区域，替代原版固定坐标范围
				if (ctx.GetBiome(pileGlobalX) == BiomeType.Jungle)
				{
					continue;
				}
				int pileX = (int)pileGlobalX;
				int y = (int)Main.worldSurface / 2;
				if (WorldGenHelper.InWorld(ctx, pileX, y) && MarblePileWithStatues(pileX, y))
				{
					pilesPlaced++;
					if (pilesPlaced >= targetPiles)
					{
						break;
					}
				}
			}
		}
		if (!notTheBees)
		{
			// 无限世界改造：在当前 chunk 的 Beach 区域内搜索 shell 起始点，
			// 替代原版依赖 GenVars.shellStartXLeft/Right 固定坐标的方式
			int shellStartX = -1;
			int shellStartY = -1;
			for (int i = 0; i < ctx.Geometry.Width; i++)
			{
				long globalX = ctx.ChunkStartX + i;
				if (ctx.GetBiome(globalX) == BiomeType.Beach)
				{
					// 在 Beach 区域搜索水面交界处的沙子
					for (int y = (int)Main.worldSurface - 20; y < (int)Main.worldSurface + 20; y++)
					{
						if (y > 0 && y < Main.maxTilesY - 1
							&& Main.tile[i, y].HasTile && Main.tile[i, y].TileType == TileID.Sand
							&& !Main.tile[i, y - 1].HasTile && Main.tile[i, y - 1].LiquidAmount == 0
							&& !Main.tile[i - 1, y].HasTile && Main.tile[i - 1, y].LiquidAmount > 0)
						{
							shellStartX = i;
							shellStartY = y;
							break;
						}
					}
					if (shellStartX >= 0) break;
				}
			}
			if (shellStartX < 0)
				return;

			if (ctx.HashRange(0, 4655, 0, 2) == 0)
			{
				shellStartY -= 50;
				shellStartX -= ctx.HashRange(0, 4656, 0, 5);
				if (ctx.HashRange(0, 4657, 0, 2) == 0)
				{
					shellStartX -= ctx.HashRange(0, 4658, 0, 10);
				}
				if (ctx.HashRange(0, 4659, 0, 3) == 0)
				{
					shellStartX -= ctx.HashRange(0, 4660, 0, 15);
				}
				if (ctx.HashRange(0, 4661, 0, 4) != 0)
				{
					ShellPile(shellStartX, shellStartY);
				}
				int maxValue = ctx.HashRange(0, 4662, 2, 4);
				if (ctx.HashRange(0, 4663, 0, maxValue) == 0)
				{
					ShellPile(shellStartX - ctx.HashRange(0, 4664, 10, 35), shellStartY);
				}
				if (ctx.HashRange(0, 4665, 0, maxValue) == 0)
				{
					ShellPile(shellStartX - ctx.HashRange(0, 4666, 40, 65), shellStartY);
				}
				if (ctx.HashRange(0, 4667, 0, maxValue) == 0)
				{
					ShellPile(shellStartX - ctx.HashRange(0, 4668, 70, 95), shellStartY);
				}
				if (ctx.HashRange(0, 4669, 0, maxValue) == 0)
				{
					ShellPile(shellStartX - ctx.HashRange(0, 4670, 100, 125), shellStartY);
				}
				if (ctx.HashRange(0, 4671, 0, maxValue) == 0)
				{
					ShellPile(shellStartX + ctx.HashRange(0, 4672, 10, 25), shellStartY);
				}
			}
			if (ctx.HashRange(1, 4673, 0, 2) == 0)
			{
				// 搜索第二个 Beach 区域的 shell 起始点
				int shellStartX2 = -1;
				int shellStartY2 = -1;
				for (int i = ctx.Geometry.Width - 1; i >= 0; i--)
				{
					long globalX = ctx.ChunkStartX + i;
					if (ctx.GetBiome(globalX) == BiomeType.Beach && i != shellStartX)
					{
						for (int y = (int)Main.worldSurface - 20; y < (int)Main.worldSurface + 20; y++)
						{
							if (y > 0 && y < Main.maxTilesY - 1
								&& Main.tile[i, y].HasTile && Main.tile[i, y].TileType == TileID.Sand
								&& !Main.tile[i, y - 1].HasTile && Main.tile[i, y - 1].LiquidAmount == 0
								&& !Main.tile[i + 1, y].HasTile && Main.tile[i + 1, y].LiquidAmount > 0)
							{
								shellStartX2 = i;
								shellStartY2 = y;
								break;
							}
						}
						if (shellStartX2 >= 0) break;
					}
				}
				if (shellStartX2 < 0)
					return;

				shellStartY2 -= 50;
				shellStartX2 += ctx.HashRange(1, 4674, 0, 5);
				if (ctx.HashRange(1, 4675, 0, 2) == 0)
				{
					shellStartX2 += ctx.HashRange(1, 4676, 0, 10);
				}
				if (ctx.HashRange(1, 4677, 0, 3) == 0)
				{
					shellStartX2 += ctx.HashRange(1, 4678, 0, 15);
				}
				if (ctx.HashRange(1, 4679, 0, 4) != 0)
				{
					ShellPile(shellStartX2, shellStartY2);
				}
				int maxValue2 = ctx.HashRange(1, 4680, 2, 4);
				if (ctx.HashRange(1, 4681, 0, maxValue2) == 0)
				{
					ShellPile(shellStartX2 + ctx.HashRange(1, 4682, 10, 35), shellStartY2);
				}
				if (ctx.HashRange(1, 4683, 0, maxValue2) == 0)
				{
					ShellPile(shellStartX2 + ctx.HashRange(1, 4684, 40, 65), shellStartY2);
				}
				if (ctx.HashRange(1, 4685, 0, maxValue2) == 0)
				{
					ShellPile(shellStartX2 + ctx.HashRange(1, 4686, 70, 95), shellStartY2);
				}
				if (ctx.HashRange(1, 4687, 0, maxValue2) == 0)
				{
					ShellPile(shellStartX2 + ctx.HashRange(1, 4688, 100, 125), shellStartY2);
				}
				if (ctx.HashRange(1, 4689, 0, maxValue2) == 0)
				{
					ShellPile(shellStartX2 - ctx.HashRange(1, 4690, 10, 25), shellStartY2);
				}
			}
		}
	}

	private void PassSmoothWorld(ChunkGenContext ctx)
	{
		Main.tileSolid[GenVars.crackedType] = true;
		for (int x = 0; x < ctx.Geometry.Width; x++)
		{
			long globalX = ctx.ChunkStartX + x;
			if (x < 20 || x >= Main.maxTilesX - 20)
				continue;
			for (int j = 20; j < Main.maxTilesY - 20; j++)
			{
				if (Main.tile[x, j].TileType != TileID.Spikes && Main.tile[x, j].TileType != TileID.Traps && Main.tile[x, j].TileType != TileID.WoodenSpikes && Main.tile[x, j].TileType != TileID.LivingWood && Main.tile[x, j].TileType != TileID.SandstoneBrick && Main.tile[x, j].TileType != TileID.SandStoneSlab)
				{
					if (!Main.tile[x, j - 1].HasTile && Main.tile[x - 1, j].TileType != TileID.Switches && Main.tile[x + 1, j].TileType != TileID.Switches)
					{
						if (WorldGenHelper.SolidTile(ctx, x, j) && TileID.Sets.CanBeClearedDuringGeneration[Main.tile[x, j].TileType])
						{
							Tile t24 = Main.tile[x - 1,  j];
							if (!t24.IsHalfBlock && !Main.tile[x + 1, j].IsHalfBlock && t24.Slope == SlopeType.Solid && Main.tile[x + 1, j].Slope == SlopeType.Solid)
							{
								if (WorldGenHelper.SolidTile(ctx, x, j + 1))
								{
									if (!WorldGenHelper.SolidTile(ctx, x - 1, j) && !Main.tile[x - 1, j + 1].IsHalfBlock && WorldGenHelper.SolidTile(ctx, x - 1, j + 1) && WorldGenHelper.SolidTile(ctx, x + 1, j) && !Main.tile[x + 1, j - 1].HasTile)
									{
										if (ctx.HashRange(globalX * 10000 + j, 3600, 0, 2) == 0)
										{
											SlopeTile(x, j, 2);
										}
										else
										{
											PoundTile(x, j);
										}
									}
									else if (!WorldGenHelper.SolidTile(ctx, x + 1, j) && !Main.tile[x + 1, j + 1].IsHalfBlock && WorldGenHelper.SolidTile(ctx, x + 1, j + 1) && WorldGenHelper.SolidTile(ctx, x - 1, j) && !Main.tile[x - 1, j - 1].HasTile)
									{
										if (ctx.HashRange(globalX * 10000 + j, 3601, 0, 2) == 0)
										{
											SlopeTile(x, j, 1);
										}
										else
										{
											PoundTile(x, j);
										}
									}
									else if (WorldGenHelper.SolidTile(ctx, x + 1, j + 1) && WorldGenHelper.SolidTile(ctx, x - 1, j + 1) && !Main.tile[x + 1, j].HasTile && !Main.tile[x - 1, j].HasTile)
									{
										PoundTile(x, j);
									}
									if (WorldGenHelper.SolidTile(ctx, x, j))
									{
										if (WorldGenHelper.SolidTile(ctx, x - 1, j) && WorldGenHelper.SolidTile(ctx, x + 1, j + 2) && !Main.tile[x + 1, j].HasTile && !Main.tile[x + 1, j + 1].HasTile && !Main.tile[x - 1, j - 1].HasTile)
										{
											WorldGenHelper.KillTile(ctx, x, j);
										}
										else if (WorldGenHelper.SolidTile(ctx, x + 1, j) && WorldGenHelper.SolidTile(ctx, x - 1, j + 2) && !Main.tile[x - 1, j].HasTile && !Main.tile[x - 1, j + 1].HasTile && !Main.tile[x + 1, j - 1].HasTile)
										{
											WorldGenHelper.KillTile(ctx, x, j);
										}
										else if (!Main.tile[x - 1, j + 1].HasTile && !Main.tile[x - 1, j].HasTile && WorldGenHelper.SolidTile(ctx, x + 1, j) && WorldGenHelper.SolidTile(ctx, x, j + 2))
										{
											int smoothRand = ctx.HashRange(globalX * 10000 + j, 3602, 0, 5);
											if (smoothRand == 0)
											{
												WorldGenHelper.KillTile(ctx, x, j);
											}
											else if (smoothRand == 1)
											{
												PoundTile(x, j);
											}
											else
											{
												SlopeTile(x, j, 2);
											}
										}
										else if (!Main.tile[x + 1, j + 1].HasTile && !Main.tile[x + 1, j].HasTile && WorldGenHelper.SolidTile(ctx, x - 1, j) && WorldGenHelper.SolidTile(ctx, x, j + 2))
										{
											int smoothRand = ctx.HashRange(globalX * 10000 + j, 3603, 0, 5);
											if (smoothRand == 0)
											{
												WorldGenHelper.KillTile(ctx, x, j);
											}
											else if (smoothRand == 1)
											{
												PoundTile(x, j);
											}
											else
											{
												SlopeTile(x, j, 1);
											}
										}
									}
								}
								if (WorldGenHelper.SolidTile(ctx, x, j) && !Main.tile[x - 1, j].HasTile && !Main.tile[x + 1, j].HasTile)
								{
									WorldGenHelper.KillTile(ctx, x, j);
								}
							}
						}
						else if (!Main.tile[x, j].HasTile && Main.tile[x, j + 1].TileType != TileID.SandstoneBrick && Main.tile[x, j + 1].TileType != TileID.SandStoneSlab)
						{
							if (Main.tile[x + 1, j].TileType != TileID.MushroomBlock && Main.tile[x + 1, j].TileType != TileID.Spikes && Main.tile[x + 1, j].TileType != TileID.WoodenSpikes && WorldGenHelper.SolidTile(ctx, x - 1, j + 1) && WorldGenHelper.SolidTile(ctx, x + 1, j) && !Main.tile[x - 1, j].HasTile && !Main.tile[x + 1, j - 1].HasTile)
							{
								if (Main.tile[x + 1, j].TileType == TileID.ShellPile)
								{
									WorldGenHelper.PlaceTile(ctx, x, j, Main.tile[x + 1, j].TileType);
								}
								else
								{
									WorldGenHelper.PlaceTile(ctx, x, j, Main.tile[x, j + 1].TileType);
								}
								if (ctx.HashRange(globalX * 10000 + j, 3604, 0, 2) == 0)
								{
									SlopeTile(x, j, 2);
								}
								else
								{
									PoundTile(x, j);
								}
							}
							if (Main.tile[x - 1, j].TileType != TileID.MushroomBlock && Main.tile[x - 1, j].TileType != TileID.Spikes && Main.tile[x - 1, j].TileType != TileID.WoodenSpikes && WorldGenHelper.SolidTile(ctx, x + 1, j + 1) && WorldGenHelper.SolidTile(ctx, x - 1, j) && !Main.tile[x + 1, j].HasTile && !Main.tile[x - 1, j - 1].HasTile)
							{
								if (Main.tile[x - 1, j].TileType == TileID.ShellPile)
								{
									WorldGenHelper.PlaceTile(ctx, x, j, Main.tile[x - 1, j].TileType);
								}
								else
								{
									WorldGenHelper.PlaceTile(ctx, x, j, Main.tile[x, j + 1].TileType);
								}
								if (ctx.HashRange(globalX * 10000 + j, 3605, 0, 2) == 0)
								{
									SlopeTile(x, j, 1);
								}
								else
								{
									PoundTile(x, j);
								}
							}
						}
					}
					else if (!Main.tile[x, j + 1].HasTile && ctx.HashRange(globalX * 10000 + j, 3606, 0, 2) == 0 && WorldGenHelper.SolidTile(ctx, x, j) && !Main.tile[x - 1, j].IsHalfBlock && !Main.tile[x + 1, j].IsHalfBlock && Main.tile[x - 1, j].Slope == SlopeType.Solid && Main.tile[x + 1, j].Slope == SlopeType.Solid && WorldGenHelper.SolidTile(ctx, x, j - 1))
					{
						if (WorldGenHelper.SolidTile(ctx, x - 1, j) && !WorldGenHelper.SolidTile(ctx, x + 1, j) && WorldGenHelper.SolidTile(ctx, x - 1, j - 1))
						{
							SlopeTile(x, j, 3);
						}
						else if (WorldGenHelper.SolidTile(ctx, x + 1, j) && !WorldGenHelper.SolidTile(ctx, x - 1, j) && WorldGenHelper.SolidTile(ctx, x + 1, j - 1))
						{
							SlopeTile(x, j, 4);
						}
					}
					if (TileID.Sets.Conversion.Sand[Main.tile[x, j].TileType])
					{
						Tile.SmoothSlope(x, j, applyToNeighbors: false);
					}
				}
			}
		}
		for (int x2 = 20; x2 < Main.maxTilesX - 20; x2++)
		{
			long globalX2 = ctx.ChunkStartX + x2;
			for (int l = 20; l < Main.maxTilesY - 20; l++)
			{
				if (ctx.HashRange(globalX2 * 10000 + l, 3607, 0, 2) == 0 && !Main.tile[x2, l - 1].HasTile && Main.tile[x2, l].TileType != TileID.Traps && Main.tile[x2, l].TileType != TileID.Spikes && Main.tile[x2, l].TileType != TileID.WoodenSpikes && Main.tile[x2, l].TileType != TileID.LivingWood && Main.tile[x2, l].TileType != TileID.SandstoneBrick && Main.tile[x2, l].TileType != TileID.SandStoneSlab && Main.tile[x2, l].TileType != TileID.ObsidianBrick && Main.tile[x2, l].TileType != TileID.HellstoneBrick && WorldGenHelper.SolidTile(ctx, x2, l) && Main.tile[x2 - 1, l].TileType != TileID.Traps && Main.tile[x2 + 1, l].TileType != TileID.Traps)
				{
					if (WorldGenHelper.SolidTile(ctx, x2, l + 1) && WorldGenHelper.SolidTile(ctx, x2 + 1, l) && !Main.tile[x2 - 1, l].HasTile)
					{
						SlopeTile(x2, l, 2);
					}
					if (WorldGenHelper.SolidTile(ctx, x2, l + 1) && WorldGenHelper.SolidTile(ctx, x2 - 1, l) && !Main.tile[x2 + 1, l].HasTile)
					{
						SlopeTile(x2, l, 1);
					}
				}
				Tile t26 = Main.tile[x2,  l];
				if (t26.Slope == SlopeType.SlopeDownRight && !WorldGenHelper.SolidTile(ctx, x2 - 1, l))
				{
					SlopeTile(x2, l);
					PoundTile(x2, l);
				}
				Tile t27 = Main.tile[x2,  l];
				if (t27.Slope == SlopeType.SlopeDownLeft && !WorldGenHelper.SolidTile(ctx, x2 + 1, l))
				{
					SlopeTile(x2, l);
					PoundTile(x2, l);
				}
			}
		}
		Main.tileSolid[137] = true;
		Main.tileSolid[190] = false;
		Main.tileSolid[192] = false;
		Main.tileSolid[GenVars.crackedType] = false;
	}

	private void PassWaterfalls(ChunkGenContext ctx)
	{
		Main.tileSolid[191] = false;
		for (int i = 20; i < Main.maxTilesX - 20; i++)
		{
			double xRatio = (double)i / (double)ctx.Geometry.Width;
			for (int j = 20; j < Main.maxTilesY - 20; j++)
			{
				if (WorldGenHelper.SolidTile(ctx, i, j) && !Main.tile[i - 1, j].HasTile && WorldGenHelper.SolidTile(ctx, i, j + 1) && !Main.tile[i + 1, j].HasTile && (Main.tile[i - 1, j].LiquidAmount > 0 || Main.tile[i + 1, j].LiquidAmount > 0))
				{
					bool flag = true;
					int waterfallTop = ctx.HashRange(i * 100 + j, 5091, 8, 20);
					int waterfallBot = ctx.HashRange(i * 100 + j, 5092, 8, 20);
					waterfallTop = j - waterfallTop;
					waterfallBot += j;
					for (int k = waterfallTop; k <= waterfallBot; k++)
					{
						if (Main.tile[i, k].IsHalfBlock)
						{
							flag = false;
						}
					}
					if ((Main.tile[i, j].TileType == TileID.ObsidianBrick || Main.tile[i, j].TileType == TileID.HellstoneBrick) && ctx.HashRange(i * 100 + j, 5093, 0, 10) != 0)
					{
						flag = false;
					}
					if (flag)
					{
						PoundTile(i, j);
					}
				}
			}
		}
		for (int l = 20; l < Main.maxTilesX - 20; l++)
		{
			double xRatio2 = (double)l / (double)ctx.Geometry.Width;
			for (int m = 20; m < Main.maxTilesY - 20; m++)
			{
				if (Main.tile[l, m].TileType != TileID.Spikes && Main.tile[l, m].TileType != TileID.WoodenSpikes && WorldGenHelper.SolidTile(ctx, l, m) && WorldGenHelper.SolidTile(ctx, l, m + 1))
				{
					if (!WorldGenHelper.SolidTile(ctx, l + 1, m) && Main.tile[l - 1, m].IsHalfBlock && Main.tile[l - 2, m].LiquidAmount > 0)
					{
						PoundTile(l, m);
					}
					if (!WorldGenHelper.SolidTile(ctx, l - 1, m) && Main.tile[l + 1, m].IsHalfBlock && Main.tile[l + 2, m].LiquidAmount > 0)
					{
						PoundTile(l, m);
					}
				}
			}
		}
		Main.tileSolid[191] = true;
	}

	private void PassIce(ChunkGenContext ctx)
	{
		if (notTheBees)
		{
			WorldGenHelper.NotTheBees(ctx);
		}
		for (int x = 0; x < ctx.Geometry.Width; x++)
		{
			long globalX = ctx.ChunkStartX + x;
			if (globalX < 10 || globalX >= 4200 - 10)
				continue;
			for (int j = (int)Main.worldSurface; j < Main.maxTilesY - 100; j++)
			{
				if (Main.tile[x, j].LiquidAmount > 0 && (Main.tile[x, j].LiquidType != LiquidID.Lava || remixWorldGen))
				{
					MakeWateryIceThing(x, j);
				}
			}
		}
		Main.tileSolid[226] = false;
		Main.tileSolid[162] = false;
	}

	private void PassWallVariety(ChunkGenContext ctx)
	{
		double worldAreaScale = (double)(Main.maxTilesX * Main.maxTilesY) / 5040000.0;
		int remainingQuota = (int)(300.0 * worldAreaScale);
		int maxAttempts = remainingQuota;
		ShapeData shapeData = new ShapeData();
		int attemptIdx = 0;
		while (remainingQuota > 0 && attemptIdx < maxAttempts * 10)
		{
			attemptIdx++;
			// 无限世界改造：用 HashRange 替代 genRand，确保坐标在 Main.tile 范围内
			int valX = ctx.HashRange(attemptIdx * 2, 4690, 2, Main.maxTilesX - 2);
			int valY = ctx.HashRange(attemptIdx * 2 + 1, 4690, (int)GenVars.worldSurface, Main.maxTilesY - 190);
			Point val = new Point(valX, valY);
			int shimmerAvoid = 0;
			while (shimmerAvoid < 20 && Vector2D.Distance(new Vector2D((double)val.X, (double)val.Y), GenVars.shimmerPosition) < (double)shimmerSafetyDistance)
			{
				shimmerAvoid++;
				valX = ctx.HashRange(attemptIdx * 2 + shimmerAvoid * 3, 4690, 2, Main.maxTilesX - 2);
				valY = ctx.HashRange(attemptIdx * 2 + shimmerAvoid * 3 + 1, 4690, (int)GenVars.worldSurface, Main.maxTilesY - 190);
				val = new Point(valX, valY);
			}
			if (val.X < 1 || val.X >= Main.maxTilesX - 1 || val.Y < 1 || val.Y >= Main.maxTilesY - 1)
				continue;
			Tile tile = Main.tile[val.X, val.Y];
			Tile tile2 = Main.tile[val.X, val.Y - 1];
			ushort mossWallType = 0;
			if (tile.TileType == TileID.JungleGrass)
			{
				mossWallType = (ushort)(204 + ctx.HashRange(attemptIdx, 4691, 0, 4));
			}
			else if (tile.TileType == TileID.Stone && tile2.WallType == WallID.None)
			{
				mossWallType = ((!remixWorldGen) ? (((double)val.Y < GenVars.rockLayer) ? ((ushort)(196 + ctx.HashRange(attemptIdx, 4692, 0, 4))) : ((val.Y >= GenVars.lavaLine) ? ((ushort)(208 + ctx.HashRange(attemptIdx, 4693, 0, 4))) : ((ushort)(212 + ctx.HashRange(attemptIdx, 4694, 0, 4))))) : (((double)val.Y > GenVars.rockLayer) ? ((ushort)(196 + ctx.HashRange(attemptIdx, 4695, 0, 4))) : ((val.Y <= GenVars.lavaLine || ctx.HashRange(attemptIdx, 4696, 0, 2) != 0) ? ((ushort)(212 + ctx.HashRange(attemptIdx, 4697, 0, 4))) : ((ushort)(208 + ctx.HashRange(attemptIdx, 4698, 0, 4))))));
			}
			if (tile.HasTile && mossWallType != 0 && !tile2.HasTile)
			{
				bool foundInvalidTile = false;
				// 无限世界改造：用 RectangleMask 限制 flood fill 在 Main.tile 边界内，防止越界
				Modifiers.RectangleMask boundsMask = new Modifiers.RectangleMask(1, Main.maxTilesX - 1, 1, Main.maxTilesY - 1);
				bool flag = ((tile.TileType != TileID.JungleGrass) ? WorldUtils.Gen(new Point(val.X, val.Y - 1), new ShapeFloodFill(1000), Actions.Chain(boundsMask, new Modifiers.IsNotSolid(), new Actions.Blank().Output(shapeData), new Actions.ContinueWrapper(Actions.Chain(new Modifiers.IsTouching(true, 60, 147, 161, 396, 397, 70, 191), new Modifiers.IsTouching(true, 147, 161, 396, 397, 70, 191), new Actions.Custom(delegate
				{
					foundInvalidTile = true;
					return true;
				}))))) : WorldUtils.Gen(new Point(val.X, val.Y - 1), new ShapeFloodFill(1000), Actions.Chain(boundsMask, new Modifiers.IsNotSolid(), new Actions.Blank().Output(shapeData), new Actions.ContinueWrapper(Actions.Chain(new Modifiers.IsTouching(true, 147, 161, 396, 397, 70, 191), new Actions.Custom(delegate
				{
					foundInvalidTile = true;
					return true;
				}))))));
				if (shapeData.Count > 50 && flag && !foundInvalidTile)
				{
					WorldUtils.Gen(new Point(val.X, val.Y), new ModShapes.OuterOutline(shapeData, useDiagonals: true, useInterior: true), Actions.Chain(new Modifiers.SkipWalls(87), new Actions.PlaceWall(mossWallType)));
					remainingQuota--;
				}
				shapeData.Clear();
			}
		}
	}

	private void PassLifeCrystals(ChunkGenContext ctx)
	{
		if (getGoodWorldGen)
		{
			Main.tileSolid[56] = false;
		}
		if (notTheBees)
		{
			WorldGenHelper.NotTheBees(ctx);
		}
		double crystalTarget = (double)(Main.maxTilesX * Main.maxTilesY) * 2E-05;
		if (tenthAnniversaryWorldGen)
		{
			crystalTarget *= 1.2;
		}
		if (Main.starGame)
		{
			crystalTarget *= Main.starGameMath(0.2);
		}
		for (int i = 0; i < (int)crystalTarget; i++)
		{
			bool placed = false;
			int attempt = 0;
			while (!placed)
			{
				int j = ctx.HashRange(i * 100 + attempt, 4699, (int)(Main.worldSurface * 2.0 + Main.rockLayer) / 3, Main.maxTilesY - 300);
				if (remixWorldGen)
				{
					j = ctx.HashRange(i * 100 + attempt, 4700, (int)Main.worldSurface, Main.maxTilesY - 400);
				}
				if (AddLifeCrystal(ctx.HashRange(i * 100 + attempt, 4701, Main.offLimitBorderTiles, Main.maxTilesX - Main.offLimitBorderTiles), j))
				{
					placed = true;
				}
				else
				{
					attempt++;
					if (attempt >= 10000)
					{
						placed = true;
					}
				}
			}
		}
		Main.tileSolid[225] = false;
	}

	private void PassStatues(ChunkGenContext ctx)
	{
		int statueIdx = 0;
		double worldScale = (double)Main.maxTilesX / 4200.0;
		int statueCount = (int)((double)(GenVars.statueList.Length * 2) * worldScale);
		int chunkWorldXStart = Math.Max(0, (int)ctx.ChunkStartX);
		int chunkWorldXEnd = Math.Min(Main.maxTilesX, (int)(ctx.ChunkStartX + ctx.Geometry.Width));
		int chunkWorldYStart = Math.Max(0, ctx.ChunkStartY);
		int chunkWorldYEnd = Math.Min(Main.maxTilesY, ctx.ChunkStartY + ctx.Geometry.Height);
		if (noTrapsWorldGen)
		{
			statueCount *= 15;
			if (tenthAnniversaryWorldGen || notTheBees)
			{
				statueCount /= 5;
			}
		}
		if (Main.starGame)
		{
			statueCount = (int)((double)statueCount * Main.starGameMath(0.2));
		}
		for (int i = 0; i < statueCount; i++)
		{
			if (statueIdx >= GenVars.statueList.Length)
			{
				statueIdx = 0;
			}
			int x = GenVars.statueList[statueIdx].X;
			int y = GenVars.statueList[statueIdx].Y;
			bool placed = false;
			int attempt = 0;
			while (!placed)
			{
				int statueX = ctx.HashRange(i * 100 + attempt, 4702, 20, Main.maxTilesX - 20);
				int statueY = ctx.HashRange(i * 100 + attempt, 4703, (int)(Main.worldSurface * 2.0 + Main.rockLayer) / 3, Main.maxTilesY - 300);
				if (remixWorldGen)
				{
					statueY = ctx.HashRange(i * 100 + attempt, 4704, (int)Main.worldSurface, Main.maxTilesY - 400);
				}
				// 原版 while(oceanDepths) 拒绝采样 → EnsureNonOcean 坐标修正
				WorldGenHelper.EnsureNonOcean(ctx, ref statueX, statueY);
				if (statueX < chunkWorldXStart || statueX >= chunkWorldXEnd || statueY < chunkWorldYStart || statueY >= chunkWorldYEnd)
				{
					attempt++;
					if (attempt >= 10000)
					{
						placed = true;
					}
					continue;
				}
				int statueLocalX = statueX - (int)ctx.ChunkStartX;
				int statueLocalY = statueY - ctx.ChunkStartY;
				while (!ctx.Chunk[statueLocalX, statueLocalY].HasTile)
				{
					statueY++;
					statueLocalY++;
					if (statueY >= Main.maxTilesY || statueY >= chunkWorldYEnd)
					{
						break;
					}
				}
				if (statueY < Main.maxTilesY && statueY < chunkWorldYEnd)
				{
					statueY--;
					statueLocalY--;
					if (statueLocalY >= 2
						&& statueLocalX + 1 < ctx.Geometry.Width
						&& ctx.Chunk[statueLocalX, statueLocalY].LiquidKind != LiquidKind.Shimmer)
					{
						WorldGenHelper.Place2xX(ctx, statueX, statueY, (ushort)x, y);
						if (ctx.Chunk[statueLocalX, statueLocalY].HasTile && ctx.Chunk[statueLocalX, statueLocalY].TileType == x)
						{
							placed = true;
							if (GenVars.StatuesWithTraps.Contains(statueIdx))
							{
								WorldGenHelper.PlaceStatueTrap(ctx, statueX, statueY);
							}
							statueIdx++;
						}
						else
						{
							attempt++;
							if (attempt >= 10000)
							{
								placed = true;
							}
						}
					}
					else
					{
						attempt++;
						if (attempt >= 10000)
						{
							placed = true;
						}
					}
				}
				else
				{
					attempt++;
					if (attempt >= 10000)
					{
						placed = true;
					}
				}
			}
		}
	}

	private void PassBuriedChests(ChunkGenContext ctx)
	{
		Main.tileSolid[226] = true;
		Main.tileSolid[162] = true;
		Main.tileSolid[225] = true;
		// TODO: 原版 Biome.Place 内部用 GenBase._tiles 无边界检查，需要制作无限世界版本
		CaveHouseBiome caveHouseBiome = GenVars.configuration.CreateBiome<CaveHouseBiome>();
		// TODO: 原版使用 passConfig 获取各 WorldGenRange，按 WorldArea/WorldWidth 缩放
		// CaveHouseCount: Min=35, Max=40 (WorldArea)
		int random = ctx.HashRange(0, 5503, 35, 41);
		// UnderworldChestCount: Min=10, Max=15 (WorldWidth)
		int random2 = ctx.HashRange(0, 5504, 10, 16);
		// CaveChestCount: Min=35, Max=40 (WorldArea)
		int caveChestCount = ctx.HashRange(0, 5505, 35, 41);
		// AdditionalDesertHouseCount: Min=2, Max=2 (WorldArea)
		int random3 = ctx.HashRange(0, 5506, 2, 3);
		if (Main.starGame)
		{
			caveChestCount = (int)((double)caveChestCount * Main.starGameMath(0.2));
		}
		int totalChestTarget = random + random2 + caveChestCount + random3;
		int failBudget = 10000;
		for (int i = 0; i < caveChestCount; i++)
		{
			if (failBudget <= 0)
			{
				break;
			}
			int chestX = ctx.HashRange(i, 4708, 20, Main.maxTilesX - 20);
			int chestY = ctx.HashRange(i, 4709, (int)((GenVars.worldSurfaceHigh + 20.0 + Main.rockLayer) / 2.0), Main.maxTilesY - 230);
			if (remixWorldGen)
			{
				chestY = ctx.HashRange(i, 4710, (int)Main.worldSurface, Main.maxTilesY - 400);
			}
			ushort wall = Main.tile[chestX, chestY].WallType;
			if (Main.wallDungeon[wall] || wall == 87 || WorldGenHelper.OceanDepths(ctx, chestX, chestY) || !WorldGenHelper.AddBuriedChest(ctx, chestX, chestY, 0, notNearOtherChests: false, -1, trySlope: false, 0))
			{
				failBudget--;
				i--;
			}
		}
		failBudget = 10000;
		for (int j = 0; j < random2; j++)
		{
			if (failBudget <= 0)
			{
				break;
			}
			int underX = ctx.HashRange(j, 4711, 20, Main.maxTilesX - 20);
			int underY = ctx.HashRange(j, 4712, Main.UnderworldLayer, Main.maxTilesY - 50);
			if (Main.wallDungeon[Main.tile[underX, underY].WallType] || !WorldGenHelper.AddBuriedChest(ctx, underX, underY, 0, notNearOtherChests: false, -1, trySlope: false, 0))
			{
				failBudget--;
				j--;
			}
		}
		failBudget = 10000;
		for (int k = 0; k < random; k++)
		{
			if (failBudget <= 0)
			{
				break;
			}
			int houseX = ctx.HashRange(k, 4713, 80, Main.maxTilesX - 80);
			int houseY = ctx.HashRange(k, 4714, (int)(GenVars.worldSurfaceHigh + 20.0), Main.maxTilesY - 230);
			if (remixWorldGen)
			{
				houseY = ctx.HashRange(k, 4715, (int)Main.worldSurface, Main.maxTilesY - 400);
			}
			if (WorldGenHelper.OceanDepths(ctx, houseX, houseY) || !caveHouseBiome.Place(new Point(houseX, houseY), GenVars.structures))
			{
				failBudget--;
				k--;
			}
		}
		failBudget = 10000;
		Rectangle undergroundDesertHiveLocation = GenVars.UndergroundDesertHiveLocation;
		if ((double)undergroundDesertHiveLocation.Y < Main.worldSurface + 26.0)
		{
			int yOffset = (int)Main.worldSurface + 26 - undergroundDesertHiveLocation.Y;
			undergroundDesertHiveLocation.Y += yOffset;
			undergroundDesertHiveLocation.Height -= yOffset;
		}
		for (int l = 0; l < random3; l++)
		{
			if (failBudget <= 0)
			{
				break;
			}
			if (!caveHouseBiome.Place(RandomRectanglePoint(undergroundDesertHiveLocation), GenVars.structures))
			{
				failBudget--;
				l--;
			}
		}
		Main.tileSolid[226] = false;
		Main.tileSolid[162] = false;
		Main.tileSolid[225] = false;
	}

	private void PassSurfaceChests(ChunkGenContext ctx)
	{
		for (int i = 0; i < (int)((double)Main.maxTilesX * 0.005); i++)
		{
			bool placed = false;
			int attempt = 0;
			while (!placed)
			{
				int chestX = ctx.HashRange(i * 100 + attempt, 4716, 200, Main.maxTilesX - 200);
				int chestY = ctx.HashRange(i * 100 + attempt, 4717, (int)GenVars.worldSurfaceLow, (int)Main.worldSurface);
				if (remixWorldGen)
				{
					chestY = ctx.HashRange(i * 100 + attempt, 4718, Main.maxTilesY - 400, Main.maxTilesY - 150);
				}
				else
				{
					// 原版 while(oceanDepths) 拒绝采样 → EnsureNonOcean 坐标修正
					WorldGenHelper.EnsureNonOcean(ctx, ref chestX, chestY);
				}
				bool validSpot = false;
				if (!Main.tile[chestX, chestY].HasTile)
				{
					if (Main.tile[chestX, chestY].WallType == WallID.DirtUnsafe || Main.tile[chestX, chestY].WallType == WallID.Cave6Unsafe || Main.tile[chestX, chestY].WallType == WallID.LivingWoodUnsafe || remixWorldGen)
					{
						validSpot = true;
					}
				}
				else
				{
					int searchRadius = 50;
					int bestX = chestX;
					int bestY = chestY;
					int selectionWeight = 1;
					for (int j = bestX - searchRadius; j <= bestX + searchRadius; j += 2)
					{
						for (int k = bestY - searchRadius; k <= bestY + searchRadius; k += 2)
						{
							if ((double)k < Main.worldSurface && !Main.tile[j, k].HasTile && Main.tile[j, k].WallType == WallID.LivingWoodUnsafe && ctx.HashRange(j * 1000 + k, 4721, 0, selectionWeight) == 0)
							{
								selectionWeight++;
								validSpot = true;
								chestX = j;
								chestY = k;
							}
						}
					}
				}
				if (validSpot && WorldGenHelper.AddBuriedChest(ctx, chestX, chestY, 0, notNearOtherChests: true, -1, trySlope: false, 0))
				{
					placed = true;
				}
				else
				{
					attempt++;
					if (attempt >= 2000)
					{
						placed = true;
					}
				}
			}
		}
	}

	private void PassJungleChestsPlacement(ChunkGenContext ctx)
	{
		for (int i = 0; i < GenVars.numJChests; i++)
		{
			int nextJungleChestItem = GetNextJungleChestItem();
			if (!WorldGenHelper.AddBuriedChest(ctx, GenVars.JChestX[i] + ctx.HashRange(i, 4722, 0, 2), GenVars.JChestY[i], nextJungleChestItem, notNearOtherChests: false, 10, trySlope: false, 0))
			{
				for (int j = GenVars.JChestX[i] - 1; j <= GenVars.JChestX[i] + 1; j++)
				{
					for (int k = GenVars.JChestY[i]; k <= GenVars.JChestY[i] + 2; k++)
					{
						WorldGenHelper.KillTile(ctx, j, k);
					}
				}
				for (int l = GenVars.JChestX[i] - 1; l <= GenVars.JChestX[i] + 1; l++)
				{
					for (int m = GenVars.JChestY[i]; m <= GenVars.JChestY[i] + 3; m++)
					{
						if (m < Main.maxTilesY)
						{
							Tile t28 = Main.tile[l,  m];
							t28.Slope = (SlopeType)0;
							t28.IsHalfBlock = false;
						}
					}
				}
				WorldGenHelper.AddBuriedChest(ctx, GenVars.JChestX[i], GenVars.JChestY[i], nextJungleChestItem, notNearOtherChests: false, 10, trySlope: false, 0);
			}
		}
	}

	private void PassWaterChests(ChunkGenContext ctx)
	{
		for (int i = 0; i < GenVars.numOceanCaveTreasure; i++)
		{
			int contain = ctx.HashRange(i, 5120, 0, 5) switch { 0 => 863, 1 => 186, 2 => 277, 3 => 187, _ => 4404 };
			bool flag = false;
			double searchRadius = 2.0;
			while (!flag && searchRadius < 50.0)
			{
				searchRadius += 0.1;
				int searchX = ctx.HashRange(i * 100 + (int)searchRadius, 5121, GenVars.oceanCaveTreasure[i].X - (int)searchRadius, GenVars.oceanCaveTreasure[i].X + (int)searchRadius + 1);
				int searchY = ctx.HashRange(i * 100 + (int)searchRadius, 5122, GenVars.oceanCaveTreasure[i].Y - (int)searchRadius / 2, GenVars.oceanCaveTreasure[i].Y + (int)searchRadius / 2 + 1);
				searchX = ((searchX >= Main.maxTilesX) ? ((int)((double)searchX + searchRadius / 2.0)) : ((int)((double)searchX - searchRadius / 2.0)));
				Tile t29 = Main.tile[searchX,  searchY];
				if (t29.LiquidAmount > 250 && (t29.LiquidType == LiquidID.Water || notTheBees || remixWorldGen))
				{
					flag = WorldGenHelper.AddBuriedChest(ctx, searchX, searchY, contain, notNearOtherChests: false, 17, trySlope: true, 0);
				}
			}
		}
		int lootCycleIdx = 0;
		double worldScale = (double)Main.maxTilesX / 4200.0;
		for (int j = 0; (double)j < 9.0 * worldScale; j++)
		{
			int lootType = 0;
			lootCycleIdx++;
			int maxValue = 10;
			if (tenthAnniversaryWorldGen)
			{
				maxValue = 7;
			}
			if (ctx.HashRange(j, 4723, 0, maxValue) == 0)
			{
				lootType = 863;
			}
			else
			{
				switch (lootCycleIdx)
				{
				case 1:
					lootType = 186;
					break;
				case 2:
					lootType = 4404;
					break;
				case 3:
					lootType = 277;
					break;
				default:
					lootType = 187;
					lootCycleIdx = 0;
					break;
				}
			}
			bool placed = false;
			int attempt = 0;
			while (!placed)
			{
				if (!WorldGenHelper.TryFindWaterChestLocation(ctx, j, 4724, 4725, 4726, 4727, 1, Main.UnderworldLayer, allowRemixWater: remixWorldGen, out int waterX, out int waterY, ref attempt))
				{
					break;
				}

				placed = WorldGenHelper.AddBuriedChest(ctx, waterX, waterY, lootType, notNearOtherChests: false, 17, waterX < beachDistance || waterX > Main.maxTilesX - beachDistance, 0);
				attempt++;
				if (attempt > 10000)
				{
					break;
				}
			}
			placed = false;
			attempt = 0;
			while (!placed)
			{
				if (!WorldGenHelper.TryFindWaterChestLocation(ctx, j, 4728, 4729, 4730, 4731, (int)Main.worldSurface, Main.UnderworldLayer, allowRemixWater: false, out int waterX2, out int waterY2, ref attempt))
				{
					break;
				}

				placed = WorldGenHelper.AddBuriedChest(ctx, waterX2, waterY2, lootType, notNearOtherChests: false, 17, waterX2 < beachDistance || waterX2 > Main.maxTilesX - beachDistance, 0);
				attempt++;
				if (attempt > 10000)
				{
					break;
				}
			}
		}
	}

	private void PassSpiderCaves(ChunkGenContext ctx)
	{
		maxTileCount = 3500;
		int maxAttempts = Main.maxTilesX / 2;
		int caveCount = (int)((double)Main.maxTilesX * 0.005);
		if (getGoodWorldGen)
		{
			caveCount *= 3;
		}
		if (notTheBees)
		{
			Main.tileSolid[225] = true;
		}
		for (int i = 0; i < caveCount; i++)
		{
			int attempt = 0;
			int x = ctx.HashRange(i, 4732, 200, Main.maxTilesX - 200);
			int y = ctx.HashRange(i, 4733, (int)(Main.worldSurface + Main.rockLayer) / 2, Main.maxTilesY - 230);
			if (remixWorldGen)
			{
				y = ctx.HashRange(i, 4734, (int)Main.worldSurface, (int)Main.rockLayer);
			}
			int tileCount = countTiles(x, y, jungle: false, lavaOk: true);
			while ((tileCount >= 3500 || tileCount < 500) && attempt < maxAttempts)
			{
				attempt++;
				x = ctx.HashRange(i * 100 + attempt, 4735, 200, Main.maxTilesX - 200);
				y = ctx.HashRange(i * 100 + attempt, 4736, (int)Main.rockLayer + 30, Main.maxTilesY - 230);
				if (remixWorldGen)
				{
					y = ctx.HashRange(i * 100 + attempt, 4737, (int)Main.worldSurface, (int)Main.rockLayer);
				}
				tileCount = countTiles(x, y, jungle: false, lavaOk: true);
				if (shroomCount > 1)
				{
					tileCount = 0;
				}
			}
			if (attempt < maxAttempts)
			{
				Spread.Spider(x, y);
			}
		}
		if (notTheBees)
		{
			Main.tileSolid[225] = false;
		}
		Main.tileSolid[162] = true;
	}

	private void PassGemCaves(ChunkGenContext ctx)
	{
		if (!notTheBees)
		{
			maxTileCount = 300;
			double caveCount = (double)Main.maxTilesX * 0.003;
			if (tenthAnniversaryWorldGen)
			{
				caveCount *= 1.5;
			}
			if (Main.starGame)
			{
				caveCount *= Main.starGameMath(0.2);
			}
			for (int i = 0; (double)i < caveCount; i++)
			{
				int attempt = 0;
				int x = ctx.HashRange(i, 4738, 200, Main.maxTilesX - 200);
				int y = ctx.HashRange(i, 4739, (int)Main.rockLayer + 30, Main.maxTilesY - 230);
				if (remixWorldGen)
				{
					y = ctx.HashRange(i, 4740, (int)Main.worldSurface + 30, (int)Main.rockLayer - 30);
				}
				int tileCount = countTiles(x, y);
				while ((tileCount >= 300 || tileCount < 50 || lavaCount > 0 || iceCount > 0 || rockCount == 0) && attempt < 1000)
				{
					attempt++;
					x = ctx.HashRange(i * 100 + attempt, 4741, 200, Main.maxTilesX - 200);
					y = ctx.HashRange(i * 100 + attempt, 4742, (int)Main.rockLayer + 30, Main.maxTilesY - 230);
					if (remixWorldGen)
					{
						y = ctx.HashRange(i * 100 + attempt, 4743, (int)Main.worldSurface + 30, (int)Main.rockLayer - 30);
					}
					tileCount = countTiles(x, y);
				}
				if (attempt < 1000)
				{
					gemCave(x, y);
				}
			}
		}
	}

	private void PassMoss(ChunkGenContext ctx)
	{
		if (!notTheBees || remixWorldGen)
		{
			randMoss();
			int neonMossCount = Main.maxTilesX / 2100;
			if (remixWorldGen)
			{
				neonMossCount = (int)((double)neonMossCount * 1.5);
			}
			else if (tenthAnniversaryWorldGen)
			{
				neonMossCount *= 2;
			}
			int consecutiveFails = 0;
			int placedCount = 0;
			while (placedCount < neonMossCount)
			{
				int mossX = ctx.HashRange(placedCount, 4744, 100, Main.maxTilesX - 100);
				if (remixWorldGen)
				{
					mossX = ctx.HashRange(placedCount, 4745, (int)((double)Main.maxTilesX * 0.3), (int)((double)Main.maxTilesX * 0.7));
				}
				else if (tenthAnniversaryWorldGen)
				{
					if (ctx.HashRange(placedCount, 4746, 0, 2) == 0)
					{
						randMoss(justNeon: true);
					}
				}
				else if (getGoodWorldGen)
				{
					// 原版拒绝采样 → HashRangeSplit，排除 (0.42, 0.48)
					mossX = ctx.HashRangeSplit(placedCount * 100 + consecutiveFails, 4747, 100, Main.maxTilesX - 100, (int)(Main.maxTilesX * 0.42) + 1, (int)(Main.maxTilesX * 0.48));
				}
				else if (!drunkWorldGen)
				{
					// 原版拒绝采样 → HashRangeSplit，排除 (0.38, 0.62)
					mossX = ctx.HashRangeSplit(placedCount * 100 + consecutiveFails, 4748, 100, Main.maxTilesX - 100, (int)(Main.maxTilesX * 0.38) + 1, (int)(Main.maxTilesX * 0.62));
				}
				int mossY = ((!remixWorldGen) ? ctx.HashRange(placedCount, 4749, (int)Main.rockLayer + 40, GenVars.lavaLine - 40) : ctx.HashRange(placedCount, 4750, (int)Main.worldSurface + 50, (int)Main.rockLayer - 50));
				bool hasConflict = false;
				int checkRadius = 50;
				for (int i = mossX - checkRadius; i <= mossX + checkRadius; i++)
				{
					for (int j = mossY - checkRadius; j <= mossY + checkRadius; j++)
					{
						if (Main.tile[i, j].HasTile)
						{
							int type = Main.tile[i, j].TileType;
							if (remixWorldGen)
							{
								if (type == 60 || type == 161 || type == 147 || Main.tileDungeon[type] || type == 25 || type == 203)
								{
									hasConflict = true;
									i = mossX + checkRadius + 1;
									break;
								}
							}
							else if (type == 70 || type == 60 || type == 367 || type == 368 || type == 161 || type == 147 || type == 396 || type == 397 || Main.tileDungeon[type])
							{
								hasConflict = true;
								i = mossX + checkRadius + 1;
								break;
							}
						}
					}
				}
				if (hasConflict)
				{
					consecutiveFails++;
					if (consecutiveFails > Main.maxTilesX) // REVIEW: world-scale comparison (vanilla: PassMoss)
					{
						placedCount++;
					}
				}
				else
				{
					consecutiveFails = 0;
					placedCount++;
					int maxY = GenVars.lavaLine;
					if (remixWorldGen)
					{
						maxY = (int)Main.rockLayer + 50;
					}
					neonMossBiome(mossX, mossY, maxY);
				}
			}
			maxTileCount = 2500;
			for (int k = 0; k < (int)((double)Main.maxTilesX * 0.01); k++)
			{
				int attempt = 0;
				int mossX2 = ctx.HashRange(k, 4751, 200, Main.maxTilesX - 200);
				int mossY2 = ctx.HashRange(k, 4752, (int)(Main.worldSurface + Main.rockLayer) / 2, GenVars.waterLine);
				if (remixWorldGen)
				{
					mossY2 = ctx.HashRange(k, 4753, (int)Main.worldSurface, (int)Main.rockLayer);
				}
				if (!(Vector2D.Distance(new Vector2D((double)mossX2, (double)mossY2), GenVars.shimmerPosition) < (double)shimmerSafetyDistance))
				{
					int tileCount = countTiles(mossX2, mossY2);
					while ((tileCount >= 2500 || tileCount < 10 || lavaCount > 0 || iceCount > 0 || rockCount == 0 || shroomCount > 0) && attempt < 1000)
					{
						attempt++;
						mossX2 = ctx.HashRange(k * 100 + attempt, 4754, 200, Main.maxTilesX - 200);
						mossY2 = ctx.HashRange(k * 100 + attempt, 4755, (int)Main.rockLayer + 30, Main.maxTilesY - 230);
						tileCount = countTiles(mossX2, mossY2);
					}
					if (attempt < 1000)
					{
						setMoss(mossX2, mossY2);
						Spread.Moss(mossX2, mossY2);
					}
				}
			}
			for (int l = 0; l < ctx.Geometry.Width; l++)
			{
				int scatterX = ctx.HashRange(l, 4756, 50, Main.maxTilesX - 50);
				int scatterY = ((!remixWorldGen) ? ctx.HashRange(l, 4757, (int)(Main.worldSurface + Main.rockLayer) / 2, GenVars.lavaLine) : ctx.HashRange(l, 4758, (int)Main.worldSurface, Main.maxTilesY - 300));
				if (!(Vector2D.Distance(new Vector2D((double)scatterX, (double)scatterY), GenVars.shimmerPosition) < (double)shimmerSafetyDistance) && Main.tile[scatterX, scatterY].TileType == TileID.Stone)
				{
					setMoss(scatterX, scatterY);
					Main.tile[scatterX, scatterY].TileType = GenVars.mossTile;
				}
			}
			double edgeMossBudget = (double)Main.maxTilesX * 0.05;
			while (edgeMossBudget > 0.0)
			{
				int edgeX = ctx.HashRange((int)(edgeMossBudget * 1000), 4759, 50, Main.maxTilesX - 50);
				int edgeY = ((!remixWorldGen) ? ctx.HashRange((int)(edgeMossBudget * 1000), 4760, (int)(Main.worldSurface + Main.rockLayer) / 2, GenVars.lavaLine) : ctx.HashRange((int)(edgeMossBudget * 1000), 4761, (int)Main.worldSurface, Main.maxTilesY - 300));
				if (!(Vector2D.Distance(new Vector2D((double)edgeX, (double)edgeY), GenVars.shimmerPosition) < (double)shimmerSafetyDistance) && Main.tile[edgeX, edgeY].TileType == TileID.Stone && (!Main.tile[edgeX - 1, edgeY].HasTile || !Main.tile[edgeX + 1, edgeY].HasTile || !Main.tile[edgeX, edgeY - 1].HasTile || !Main.tile[edgeX, edgeY + 1].HasTile))
				{
					setMoss(edgeX, edgeY);
					Main.tile[edgeX, edgeY].TileType = GenVars.mossTile;
					edgeMossBudget -= 1.0;
				}
			}
			edgeMossBudget = (double)Main.maxTilesX * 0.065;
			if (remixWorldGen)
			{
				edgeMossBudget *= 2.0;
			}
			while (edgeMossBudget > 0.0)
			{
				int lavaX = ctx.HashRange((int)(edgeMossBudget * 1000), 4762, 50, Main.maxTilesX - 50);
				int lavaY = ((!remixWorldGen) ? ctx.HashRange((int)(edgeMossBudget * 1000), 4763, GenVars.waterLine, Main.UnderworldLayer) : ctx.HashRange((int)(edgeMossBudget * 1000), 4764, GenVars.lavaLine, (int)Main.rockLayer + 50));
				if (Main.tile[lavaX, lavaY].TileType == TileID.Stone && (!Main.tile[lavaX - 1, lavaY].HasTile || !Main.tile[lavaX + 1, lavaY].HasTile || !Main.tile[lavaX, lavaY - 1].HasTile || !Main.tile[lavaX, lavaY + 1].HasTile))
				{
					int lavaCheckRadius = 25;
					int lavaNeighborCount = 0;
					for (int m = lavaX - lavaCheckRadius; m < lavaX + lavaCheckRadius; m++)
					{
						for (int n = lavaY - lavaCheckRadius; n < lavaY + lavaCheckRadius; n++)
						{
							Tile t30 = Main.tile[m,  n];
							if (t30.LiquidAmount > 0 && t30.LiquidType == LiquidID.Lava)
							{
								lavaNeighborCount++;
							}
						}
					}
					if (lavaNeighborCount > 20)
					{
						Main.tile[lavaX, lavaY].TileType = TileID.LavaMoss;
						edgeMossBudget -= 1.0;
					}
					else
					{
						edgeMossBudget -= 0.002;
					}
				}
				edgeMossBudget -= 0.001;
			}
			for (int localX = 0; localX < ctx.Geometry.Width; localX++)
			{
				for (int tileY = 0; tileY < Main.maxTilesY; tileY++)
				{
					if (Main.tile[localX, tileY].HasTile && Main.tileMoss[Main.tile[localX, tileY].TileType])
					{
						for (int dir = 0; dir < 4; dir++)
						{
							int neighborX = localX;
							int neighborY = tileY;
							if (dir == 0)
							{
								neighborX--;
							}
							if (dir == 1)
							{
								neighborX++;
							}
							if (dir == 2)
							{
								neighborY--;
							}
							if (dir == 3)
							{
								neighborY++;
							}
							try
							{
								grassSpread = 0;
								WorldGenHelper.SpreadGrass(ctx, neighborX, neighborY, 1, Main.tile[localX, tileY].TileType);
							}
							catch
							{
								grassSpread = 0;
								WorldGenHelper.SpreadGrass(ctx, neighborX, neighborY, 1, Main.tile[localX, tileY].TileType, repeat: false);
							}
						}
					}
				}
			}
		}
	}

	private void PassTemple(ChunkGenContext ctx)
	{
		Main.tileSolid[162] = false;
		Main.tileSolid[226] = true;

		// templePart2 操作的是 makeTemple 已创建的神庙区域，与 JungleTemple 相同的 chunk 过滤逻辑
		WorldFeature jungleTempleFeature = FeatureRegistry.Find("JungleTemple");
		if (jungleTempleFeature != null)
		{
			long chunkMinX = ctx.ChunkStartX;
			long chunkMaxX = ctx.ChunkStartX + ctx.Geometry.Width;
			if (jungleTempleFeature.CenterGlobalX - jungleTempleFeature.BoundingRadius <= chunkMaxX
				&& jungleTempleFeature.CenterGlobalX + jungleTempleFeature.BoundingRadius >= chunkMinX)
			{
				templePart2();
			}
		}

		Main.tileSolid[232] = false;
	}

	private void PassCaveWalls(ChunkGenContext ctx)
	{
		maxTileCount = 1500;
		for (int i = 0; i < (int)((double)Main.maxTilesX * 0.04); i++)
		{
			int attempt = 0;
			int x = ctx.HashRange(i, 4765, 200, Main.maxTilesX - 200);
			int y = ctx.HashRange(i, 4766, (int)(Main.worldSurface + Main.rockLayer) / 2, Main.maxTilesY - 220);
			if (remixWorldGen)
			{
				y = ctx.HashRange(i, 4767, (int)Main.worldSurface + 25, (int)Main.rockLayer);
			}
			int tileCount = countTiles(x, y, jungle: false, lavaOk: true);
			while ((tileCount >= maxTileCount || tileCount < 10) && attempt < 500)
			{
				attempt++;
				x = ctx.HashRange(i * 100 + attempt, 4768, 200, Main.maxTilesX - 200);
				y = ctx.HashRange(i * 100 + attempt, 4769, (int)(Main.worldSurface + Main.rockLayer) / 2, Main.maxTilesY - 220);
				if (remixWorldGen)
				{
					y = ctx.HashRange(i * 100 + attempt, 4770, (int)Main.worldSurface + 25, (int)Main.rockLayer);
				}
				tileCount = countTiles(x, y, jungle: false, lavaOk: true);
			}
			if (attempt < 500)
			{
				int wallType = ctx.HashRange(i, 4771, 0, 2);
				if ((double)shroomCount > (double)rockCount * 0.75)
				{
					wallType = 80;
				}
				else if (iceCount > 0)
				{
					switch (wallType)
					{
					case 0:
						wallType = 40;
						break;
					case 1:
						wallType = 71;
						break;
					}
				}
				else if (lavaCount > 0)
				{
					wallType = 79;
				}
				else
				{
					wallType = ctx.HashRange(i, 4772, 0, 4);
					switch (wallType)
					{
					case 0:
						wallType = 59;
						break;
					case 1:
						wallType = 61;
						break;
					case 2:
						wallType = 170;
						break;
					case 3:
						wallType = 171;
						break;
					}
				}
				Spread.Wall(x, y, wallType);
			}
		}
		if (remixWorldGen)
		{
			maxTileCount = 1500;
			for (int j = 0; j < (int)((double)Main.maxTilesX * 0.04); j++)
			{
				int attempt2 = 0;
				int x2 = ctx.HashRange(j, 4773, 200, Main.maxTilesX - 200);
				int y2 = ctx.HashRange(j, 4774, (int)Main.rockLayer, Main.maxTilesY - 350);
				int tileCount2 = countTiles(x2, y2, jungle: false, lavaOk: true);
				while ((tileCount2 >= maxTileCount || tileCount2 < 10) && attempt2 < 500)
				{
					attempt2++;
					x2 = ctx.HashRange(j * 100 + attempt2, 4775, 200, Main.maxTilesX - 200);
					y2 = ctx.HashRange(j * 100 + attempt2, 4776, (int)Main.rockLayer, Main.maxTilesY - 350);
					tileCount2 = countTiles(x2, y2, jungle: false, lavaOk: true);
				}
				if (attempt2 < 500 && iceCount == 0 && lavaCount == 0 && sandCount == 0)
				{
					int wallType = ((ctx.HashRange(j, 4777, 0, 2) != 0) ? 63 : 2);
					Spread.Wall(x2, y2, wallType);
				}
			}
		}
		maxTileCount = 1500;
		double jungleWallCount = (double)Main.maxTilesX * 0.02;
		for (int k = 0; (double)k < jungleWallCount; k++)
		{
			int attempt3 = 0;
			int x3 = ctx.HashRange(k, 4778, 200, Main.maxTilesX - 200);
			int y3 = ctx.HashRange(k, 4779, (int)Main.worldSurface, GenVars.lavaLine);
			int jungleTileCount = 0;
			if (Main.tile[x3, y3].WallType == WallID.JungleUnsafe)
			{
				jungleTileCount = countTiles(x3, y3, jungle: true);
			}
			while ((jungleTileCount >= maxTileCount || jungleTileCount < 10) && attempt3 < 1000)
			{
				attempt3++;
				x3 = ctx.HashRange(k * 100 + attempt3, 4780, 200, Main.maxTilesX - 200);
				y3 = ctx.HashRange(k * 100 + attempt3, 4781, (int)Main.worldSurface, GenVars.lavaLine);
				if (!Main.wallHouse[Main.tile[x3, y3].WallType] && Main.tile[x3, y3].WallType != WallID.LivingWoodUnsafe)
				{
					jungleTileCount = ((Main.tile[x3, y3].WallType == WallID.JungleUnsafe) ? countTiles(x3, y3, jungle: true) : 0);
				}
			}
			if (attempt3 < 1000)
			{
				Spread.Wall2(x3, y3, 15);
			}
		}
	}

	private void PassJungleTrees(ChunkGenContext ctx)
	{
		for (int i = 0; i < ctx.Geometry.Width; i++)
		{
			long globalX = ctx.ChunkStartX + i;
			for (int j = (int)Main.worldSurface - 1; j < Main.maxTilesY - 350; j++)
			{
				if (ctx.HashRange(globalX * 10000 + j, 4782, 0, 10) == 0 || drunkWorldGen)
				{
					GrowUndergroundTree(i, j);
				}
			}
		}
	}

	private void PassFloatingIslandHouses(ChunkGenContext ctx)
	{
		long chunkMinX = ctx.ChunkStartX;
		long chunkMaxX = ctx.ChunkStartX + ctx.Geometry.Width;

		for (int i = 0; i < GenVars.numIslandHouses; i++)
		{
			if (!GenVars.skyLake[i])
			{
				int houseX = GenVars.floatingIslandHouseX[i];
				// chunk 过滤：浮空岛房屋约 20x15 格
				const int houseRadius = 20;
				if (houseX - houseRadius <= chunkMaxX && houseX + houseRadius >= chunkMinX)
				{
					IslandHouse(houseX, GenVars.floatingIslandHouseY[i], GenVars.floatingIslandStyle[i]);
				}
			}
		}
	}

	private void PassQuickCleanup(ChunkGenContext ctx)
	{
		if (notTheBees)
		{
			WorldGenHelper.NotTheBees(ctx);
		}
		Main.tileSolid[137] = false;
		Main.tileSolid[130] = false;
		for (int i = 20; i < Main.maxTilesX - 20; i++)
		{
			long globalX = ctx.ChunkStartX + i;
			for (int j = 20; j < Main.maxTilesY - 20; j++)
			{
				if ((double)j < Main.worldSurface && WorldGenHelper.OceanDepths(ctx, i, j) && Main.tile[i, j].TileType == TileID.Sand && Main.tile[i, j].HasTile)
				{
					if (Main.tile[i, j].BottomSlope)
					{
						Tile t31 = Main.tile[i,  j];
						t31.Slope = (SlopeType)0;
					}
					for (int k = j + 1; k < j + ctx.HashRange(globalX * 10000 + j, 4809, 4, 7) && (!Main.tile[i, k].HasTile || (Main.tile[i, k].TileType != TileID.HardenedSand && Main.tile[i, k].TileType != TileID.Sand)) && (!Main.tile[i, k + 1].HasTile || (Main.tile[i, k + 1].TileType != TileID.HardenedSand && Main.tile[i, k + 1].TileType != TileID.Sand && Main.tile[i, k + 1].TileType != TileID.ShellPile)) && (!Main.tile[i, k + 2].HasTile || (Main.tile[i, k + 2].TileType != TileID.HardenedSand && Main.tile[i, k + 2].TileType != TileID.Sand && Main.tile[i, k + 2].TileType != TileID.ShellPile)); k++)
					{
						Main.tile[i, k].TileType = TileID.Dirt;
						Tile t32 = Main.tile[i,  k];
						t32.HasTile = true;
						t32.IsHalfBlock = false;
						t32.Slope = (SlopeType)0;
					}
				}
				if (Main.tile[i, j].WallType == WallID.Sandstone || Main.tile[i, j].WallType == WallID.HardenedSand)
				{
					if (Main.tile[i, j].TileType == TileID.Mud || Main.tile[i, j].TileType == TileID.Silt || Main.tile[i, j].TileType == TileID.Slush)
					{
						Main.tile[i, j].TileType = TileID.HardenedSand;
					}
					if (Main.tile[i, j].TileType == TileID.Granite || Main.tile[i, j].TileType == TileID.Marble)
					{
						Main.tile[i, j].TileType = TileID.HardenedSand;
					}
					if ((double)j <= Main.rockLayer)
					{
						Main.tile[i, j].LiquidAmount = 0;
					}
					else if (Main.tile[i, j].LiquidAmount > 0)
					{
						Main.tile[i, j].LiquidAmount = byte.MaxValue;
						Tile t33 = Main.tile[i,  j];
						t33.LiquidType = LiquidID.Lava;
					}
				}
				if ((double)j < Main.worldSurface && Main.tile[i, j].HasTile && Main.tile[i, j].TileType == TileID.Sand && Main.tile[i, j + 1].WallType == WallID.None && !WorldGenHelper.SolidTile(ctx, i, j + 1))
				{
					ushort nearbyWall = 0;
					int wallSearchRadius = 3;
					for (int l = i - wallSearchRadius; l <= i + wallSearchRadius; l++)
					{
						for (int m = j - wallSearchRadius; m <= j + wallSearchRadius; m++)
						{
							if (Main.tile[l, m].WallType > WallID.None)
							{
								nearbyWall = Main.tile[l, m].WallType;
								break;
							}
						}
					}
					if (nearbyWall > 0)
					{
						Main.tile[i, j + 1].WallType = nearbyWall;
						if (Main.tile[i, j].WallType == WallID.None)
						{
							Main.tile[i, j].WallType = nearbyWall;
						}
					}
				}
				if (Main.tile[i, j].TileType != TileID.Platforms && TileID.Sets.CanBeClearedDuringGeneration[Main.tile[i, j].TileType])
				{
					if (Main.tile[i, j].TopSlope || Main.tile[i, j].IsHalfBlock)
					{
						if (Main.tile[i, j].TileType != TileID.Hive || !Main.tile[i, j].IsHalfBlock)
						{
							if (!WorldGenHelper.SolidTile(ctx, i, j + 1))
							{
								Tile t34 = Main.tile[i,  j];
								t34.HasTile = false;
							}
							if (Main.tile[i + 1, j].TileType == TileID.Traps || Main.tile[i - 1, j].TileType == TileID.Traps)
							{
								Tile t35 = Main.tile[i,  j];
								t35.HasTile = false;
							}
						}
					}
					else if (Main.tile[i, j].BottomSlope)
					{
						if (!WorldGenHelper.SolidTile(ctx, i, j - 1))
						{
							Tile t36 = Main.tile[i,  j];
							t36.HasTile = false;
						}
						if (Main.tile[i + 1, j].TileType == TileID.Traps || Main.tile[i - 1, j].TileType == TileID.Traps)
						{
							Tile t37 = Main.tile[i,  j];
							t37.HasTile = false;
						}
					}
				}
			}
		}
	}

	private void PassPots(ChunkGenContext ctx)
	{
		Main.tileSolid[137] = true;
		Main.tileSolid[130] = true;
		if (noTrapsWorldGen)
		{
			Main.tileSolid[138] = true;
			int trapCount = (int)((double)(Main.maxTilesX * Main.maxTilesY) * 0.0004);
			if (remixWorldGen)
			{
				trapCount /= 2;
			}
			for (int i = 0; i < trapCount; i++)
			{
				int trapX = ctx.HashRange(i, 4836, 50, Main.maxTilesX - 50);
				int j;
				for (j = ctx.HashRange(i, 4837, (int)Main.worldSurface, Main.maxTilesY - 250); !Main.tile[trapX, j].HasTile && j < Main.maxTilesY - 250; j++)
				{
				}
				j--;
				if (Main.tile[trapX, j].LiquidType != LiquidID.Shimmer)
				{
					WorldGenHelper.PlaceTile(ctx, trapX, j, 138, mute: true);
					WorldGenHelper.PlaceTile(ctx, trapX + 2, j, 138, mute: true);
					WorldGenHelper.PlaceTile(ctx, trapX + 1, j - 2, 138, mute: true);
				}
			}
			Main.tileSolid[138] = false;
		}
		double potCount = (double)(Main.maxTilesX * Main.maxTilesY) * 0.0008;
		if (Main.starGame)
		{
			potCount *= Main.starGameMath(0.2);
		}
		for (int k = 0; (double)k < potCount; k++)
		{
			double depthRatio = (double)k / potCount;
			bool placed = false;
			int attempt = 0;
			while (!placed)
			{
				int startY = ctx.HashRange(k * 100 + attempt, 4838, (int)GenVars.worldSurfaceHigh, Main.maxTilesY - 10);
				if (depthRatio > 0.93)
				{
					startY = Main.maxTilesY - 150;
				}
				else if (depthRatio > 0.75)
				{
					startY = (int)GenVars.worldSurfaceLow;
				}
				int x = ctx.HashRange(k * 100 + attempt, 4839, 20, Main.maxTilesX - 20);
				bool foundSurface = false;
				for (int l = startY; l < Main.maxTilesY - 20; l++)
				{
					if (!foundSurface)
					{
						if (Main.tile[x, l].HasTile && Main.tileSolid[Main.tile[x, l].TileType] && Main.tile[x, l - 1].LiquidType != LiquidID.Lava && Main.tile[x, l - 1].LiquidType != LiquidID.Shimmer)
						{
							foundSurface = true;
						}
					}
					else if (!((double)l < Main.worldSurface) || Main.tile[x, l].WallType != WallID.None)
					{
						int style = ctx.HashRange(k * 10000 + l, 4840, 0, 4);
						int belowTile = 0;
						int currentWall = 0;
						if (l < Main.maxTilesY - 5)
						{
							belowTile = Main.tile[x, l + 1].TileType;
							currentWall = Main.tile[x, l].WallType;
						}
						if (belowTile == 147 || belowTile == 161 || belowTile == 162)
						{
							style = ctx.HashRange(k * 10000 + l, 4841, 4, 7);
						}
						if (belowTile == 60)
						{
							style = ctx.HashRange(k * 10000 + l, 4842, 7, 10);
						}
						if (Main.wallDungeon[Main.tile[x, l].WallType])
						{
							style = ctx.HashRange(k * 10000 + l, 4843, 10, 13);
						}
						if (belowTile == 41 || belowTile == 43 || belowTile == 44 || belowTile == 481 || belowTile == 482 || belowTile == 483)
						{
							style = ctx.HashRange(k * 10000 + l, 4844, 10, 13);
						}
						if (belowTile == 22 || belowTile == 23 || belowTile == 25)
						{
							style = ctx.HashRange(k * 10000 + l, 4845, 16, 19);
						}
						if (belowTile == 199 || belowTile == 203 || belowTile == 204 || belowTile == 200)
						{
							style = ctx.HashRange(k * 10000 + l, 4865, 22, 25);
						}
						if (belowTile == 367)
						{
							style = ctx.HashRange(k * 10000 + l, 4854, 31, 34);
						}
						if (belowTile == 226)
						{
							style = ctx.HashRange(k * 10000 + l, 4855, 28, 31);
						}
						if (currentWall == 187 || currentWall == 216)
						{
							style = ctx.HashRange(k * 10000 + l, 4856, 34, 37);
						}
						if (l > Main.UnderworldLayer)
						{
							style = ctx.HashRange(k * 10000 + l, 4857, 13, 16);
						}
						if (!WorldGenHelper.OceanDepths(ctx, x, l) && Main.tile[x, l].LiquidType != LiquidID.Shimmer && WorldGenHelper.PlacePot(ctx, x, l, 28, style))
						{
							placed = true;
							break;
						}
						attempt++;
						if (attempt >= 10000)
						{
							placed = true;
							break;
						}
					}
				}
			}
		}
	}

	private void PassHellforge(ChunkGenContext ctx)
	{
		for (int i = 0; i < Main.maxTilesX / 200; i++)
		{
			double value = (double)i / (double)(Main.maxTilesX / 200);
			bool placed = false;
			int attempt = 0;
			while (!placed)
			{
				int forgeX = ctx.HashRange(i * 100 + attempt, 4852, 1, Main.maxTilesX); // REVIEW: world-scale position (vanilla: PassHellforge)
				int j = ctx.HashRange(i * 100 + attempt, 4853, Main.maxTilesY - 250, Main.maxTilesY - 30);
				try
				{
					if (Main.tile[forgeX, j].WallType == WallID.HellstoneBrickUnsafe || Main.tile[forgeX, j].WallType == WallID.ObsidianBrickUnsafe)
					{
						for (; !Main.tile[forgeX, j].HasTile && j < Main.maxTilesY - 20; j++)
						{
						}
						j--;
						WorldGenHelper.PlaceTile(ctx, forgeX, j, 77);
						if (Main.tile[forgeX, j].TileType == TileID.Hellforge)
						{
							placed = true;
						}
						else
						{
							attempt++;
							if (attempt >= 10000)
							{
								placed = true;
							}
						}
					}
				}
				catch
				{
					attempt++;
					if (attempt >= 10000)
					{
						placed = true;
					}
				}
			}
		}
	}

	private void PassSpreadingGrass(ChunkGenContext ctx)
	{
		if (!notTheBees || remixWorldGen)
		{
			for (int x = 0; x < ctx.Geometry.Width; x++)
			{
				long globalX = ctx.ChunkStartX + x;
				if (x < 50 || x >= Main.maxTilesX - 50)
					continue;
				for (int j = 50; (double)j <= Main.worldSurface; j++)
				{
					if (Main.tile[x, j].HasTile)
					{
						int type = Main.tile[x, j].TileType;
						if (Main.tile[x, j].HasTile && type == 60)
						{
							for (int k = x - 1; k <= x + 1; k++)
							{
								for (int l = j - 1; l <= j + 1; l++)
								{
									if (Main.tile[k, l].HasTile && Main.tile[k, l].TileType == TileID.Dirt)
									{
										if (!Main.tile[k, l - 1].HasTile)
										{
											Main.tile[k, l].TileType = TileID.JungleGrass;
										}
										else
										{
											Main.tile[k, l].TileType = TileID.Mud;
										}
									}
								}
							}
						}
						else if (type == 1 || type == 40 || TileID.Sets.Ore[type])
						{
							int searchRadius = 3;
							bool hasAirAbove = false;
							ushort dominantNeighbor = 0;
							for (int m = x - searchRadius; m <= x + searchRadius; m++)
							{
								for (int n = j - searchRadius; n <= j + searchRadius; n++)
								{
									if (Main.tile[m, n].HasTile)
									{
										if (Main.tile[m, n].TileType == TileID.Sand || dominantNeighbor == 53)
										{
											dominantNeighbor = 53;
										}
										else if (Main.tile[m, n].TileType == TileID.Mud || Main.tile[m, n].TileType == TileID.JungleGrass || Main.tile[m, n].TileType == TileID.SnowBlock || Main.tile[m, n].TileType == TileID.IceBlock || Main.tile[m, n].TileType == TileID.CrimsonGrass || Main.tile[m, n].TileType == TileID.CorruptGrass)
										{
											dominantNeighbor = Main.tile[m, n].TileType;
										}
									}
									else if (n < j && Main.tile[m, n].WallType == WallID.None)
									{
										hasAirAbove = true;
									}
								}
							}
							if (hasAirAbove)
							{
								switch (dominantNeighbor)
								{
								case 23:
								case 199:
									if (Main.tile[x, j - 1].HasTile)
									{
										dominantNeighbor = 0;
									}
									break;
								case 59:
								case 60:
									if (globalX >= GenVars.jungleMinX && globalX <= GenVars.jungleMaxX)
									{
										dominantNeighbor = (ushort)(Main.tile[x, j - 1].HasTile ? 59u : 60u);
									}
									break;
								}
								Main.tile[x, j].TileType = dominantNeighbor;
							}
						}
					}
				}
			}
			for (int x2 = 0; x2 < ctx.Geometry.Width; x2++)
			{
				long globalX2 = ctx.ChunkStartX + x2;
				if (x2 < 10 || x2 >= Main.maxTilesX - 10)
					continue;
				bool flag2 = true;
				for (int surfaceY = 0; (double)surfaceY < Main.worldSurface - 1.0; surfaceY++)
				{
					if (Main.tile[x2, surfaceY].HasTile)
					{
						if (flag2 && Main.tile[x2, surfaceY].TileType == TileID.Dirt)
						{
							try
							{
								grassSpread = 0;
								WorldGenHelper.SpreadGrass(ctx, x2, surfaceY);
							}
							catch
							{
								grassSpread = 0;
								WorldGenHelper.SpreadGrass(ctx, x2, surfaceY, 0, 2, repeat: false);
							}
						}
						if ((double)surfaceY > GenVars.worldSurfaceHigh)
						{
							break;
						}
						flag2 = false;
					}
					else if (Main.tile[x2, surfaceY].WallType == WallID.None)
					{
						flag2 = true;
					}
				}
			}
			if (remixWorldGen)
			{
				for (int x3 = 0; x3 < ctx.Geometry.Width; x3++)
				{
					long globalX3 = ctx.ChunkStartX + x3;
					if (x3 < 5 || x3 >= Main.maxTilesX - 5)
						continue;
					for (int dirtY = (int)GenVars.rockLayerLow + ctx.HashRange(globalX3, 3700, -1, 2); dirtY < Main.maxTilesY - 200; dirtY++)
					{
						if (Main.tile[x3, dirtY].TileType == TileID.Dirt && Main.tile[x3, dirtY].HasTile && (!Main.tile[x3 - 1, dirtY - 1].HasTile || !Main.tile[x3, dirtY - 1].HasTile || !Main.tile[x3 + 1, dirtY - 1].HasTile || !Main.tile[x3 - 1, dirtY].HasTile || !Main.tile[x3 + 1, dirtY].HasTile || !Main.tile[x3 - 1, dirtY + 1].HasTile || !Main.tile[x3, dirtY + 1].HasTile || !Main.tile[x3 + 1, dirtY + 1].HasTile))
						{
							Main.tile[x3, dirtY].TileType = TileID.Grass;
						}
					}
				}
				for (int x4 = 0; x4 < ctx.Geometry.Width; x4++)
				{
					long globalX4 = ctx.ChunkStartX + x4;
					if (x4 < 5 || x4 >= Main.maxTilesX - 5)
						continue;
					for (int grassY = (int)GenVars.rockLayerLow + ctx.HashRange(globalX4, 3701, -1, 2); grassY < Main.maxTilesY - 200; grassY++)
					{
						if (Main.tile[x4, grassY].TileType == TileID.Grass && !Main.tile[x4, grassY - 1].HasTile && ctx.HashRange(globalX4 * 10000 + grassY, 3702, 0, 20) == 0)
						{
							WorldGenHelper.PlaceTile(ctx, x4, grassY - 1, 27, mute: true);
						}
					}
				}
				int conversionType = 1;
				if (crimson)
				{
					conversionType = 4;
				}
				int beachWidth = 4200 / 7; // 固定世界宽度比例
				for (int x5 = 0; x5 < ctx.Geometry.Width; x5++)
				{
					long globalX5 = ctx.ChunkStartX + x5;
					if (x5 < 10 || x5 >= Main.maxTilesX - 10)
						continue;
					for (int convertY = 10; convertY < Main.maxTilesY - 10; convertY++)
					{
						if ((double)convertY < Main.worldSurface + (double)ctx.HashRange(globalX5 * 10000 + convertY, 3703, 0, 3) || globalX5 < beachWidth + ctx.HashRange(globalX5, 3704, 0, 3) || globalX5 >= 4200 - beachWidth - ctx.HashRange(globalX5, 3705, 0, 3))
						{
							if (drunkWorldGen)
							{
								if (GenVars.crimsonLeft)
								{
									if (globalX5 < 4200 / 2 + ctx.HashRange(globalX5 * 10000 + convertY, 3706, -2, 3))
									{
										WorldGenHelper.Convert(ctx, x5, convertY, 4, 1, tiles: true, walls: true);
									}
									else
									{
										WorldGenHelper.Convert(ctx, x5, convertY, 1, 1);
									}
								}
								else if (globalX5 < 4200 / 2 + ctx.HashRange(globalX5 * 10000 + convertY, 3707, -2, 3))
								{
									WorldGenHelper.Convert(ctx, x5, convertY, 1, 1);
								}
								else
								{
									WorldGenHelper.Convert(ctx, x5, convertY, 4, 1, tiles: true, walls: true);
								}
							}
							else
							{
								WorldGenHelper.Convert(ctx, x5, convertY, conversionType, 1);
							}
							Tile t38 = Main.tile[x5,  convertY];
							t38.TileColor = PaintID.None;
							t38.WallColor = PaintID.None;
						}
					}
				}
				if (remixWorldGen)
				{
					Main.tileSolid[225] = true;
					int desertLeft = (int)((double)4200 * 0.31);
					int desertRight = (int)((double)4200 * 0.69);
					_ = Main.maxTilesY;
					int desertBottom = Main.maxTilesY - 135;
					_ = Main.maxTilesY;
					WorldGenHelper.QuickWater(ctx, -2);
					for (int x6 = 0; x6 < ctx.Geometry.Width; x6++)
					{
						long globalX6 = ctx.ChunkStartX + x6;
						if (globalX6 < desertLeft || globalX6 >= desertRight + 15)
							continue;
						for (int clearY = Main.maxTilesY - 200; clearY < desertBottom; clearY++)
						{
							Main.tile[x6, clearY].LiquidAmount = 0;
						}
					}
					Main.tileSolid[225] = false;
					Main.tileSolid[484] = false;
				}
			}
		}
	}

	private void PassSurfaceOreAndStone(ChunkGenContext ctx)
	{
		int orePatchCount = ctx.HashRange(0, 5094, Main.maxTilesX * 5 / 4200, Main.maxTilesX * 10 / 4200);
		for (int i = 0; i < orePatchCount; i++)
		{
			int attempt = Main.maxTilesX / 420;
			while (attempt > 0)
			{
				attempt--;
				// 原版拒绝采样 → HashRangeSplit，排除 [0.48, 0.52]
				int patchX = ctx.HashRangeSplit(i * 100 + attempt, 5095, beachDistance, Main.maxTilesX - beachDistance, (int)(Main.maxTilesX * 0.48), (int)(Main.maxTilesX * 0.52) + 1);
				int y = ctx.HashRange(i * 100 + attempt, 5097, (int)GenVars.worldSurfaceLow, (int)GenVars.worldSurface);
				bool flag = false;
				for (int j = 0; j < GenVars.numOrePatch; j++)
				{
					if (Math.Abs(patchX - GenVars.orePatchX[j]) < 200)
					{
						flag = true;
					}
				}
				if (!flag && OrePatch(patchX, y))
				{
					if (GenVars.numOrePatch < GenVars.maxOrePatch - 1)
					{
						GenVars.orePatchX[GenVars.numOrePatch] = patchX;
						GenVars.numOrePatch++;
					}
					break;
				}
			}
		}
		int stonePatchCount = ctx.HashRange(1, 5098, 1, Main.maxTilesX * 7 / 4200);
		for (int k = 0; k < stonePatchCount; k++)
		{
			int stoneAttempt = Main.maxTilesX / 420;
			while (stoneAttempt > 0)
			{
				stoneAttempt--;
				// 原版拒绝采样 → HashRangeSplit，排除 [0.47, 0.53]
				int stoneX = ctx.HashRangeSplit(k * 100 + stoneAttempt, 5099, beachDistance, Main.maxTilesX - beachDistance, (int)(Main.maxTilesX * 0.47), (int)(Main.maxTilesX * 0.53) + 1);
				int y2 = ctx.HashRange(k * 100 + stoneAttempt, 5101, (int)GenVars.worldSurfaceLow, (int)GenVars.worldSurface);
				bool flag2 = false;
				for (int l = 0; l < GenVars.numOrePatch; l++)
				{
					if (Math.Abs(stoneX - GenVars.orePatchX[l]) < 100)
					{
						flag2 = true;
					}
				}
				if (!flag2 && StonePatch(stoneX, y2))
				{
					break;
				}
			}
		}
	}

	private void PassPlaceFallenLog(ChunkGenContext ctx)
	{
		int islandCount = Main.maxTilesX / 2100;
		islandCount = ((!remixWorldGen) ? (islandCount + ctx.HashRange(0, 5102, -1, 2)) : (islandCount + ctx.HashRange(0, 5103, 0, 2)));
		for (int i = 0; i < islandCount; i++)
		{
			int edgeBuffer = beachDistance + 20;
			int searchBudget = 50000;
			int earlyPhaseThreshold = 5000;
			while (searchBudget > 0)
			{
				searchBudget--;
				int islandX = ctx.HashRange(i * 1000 + searchBudget, 5104, edgeBuffer, Main.maxTilesX - edgeBuffer);
				int j = ctx.HashRange(i * 1000 + searchBudget, 5105, 10, (int)Main.worldSurface);
				if (remixWorldGen)
				{
					j = ctx.HashRange(i * 1000 + searchBudget, 5106, (int)GenVars.rockLayerLow, Main.maxTilesY - 350);
				}
				bool flag = false;
				if (searchBudget < earlyPhaseThreshold)
				{
					flag = true;
				}
				if (searchBudget > earlyPhaseThreshold / 2)
				{
					// 原版拒绝采样 → HashRangeSplit，排除 (0.4, 0.6)
					islandX = ctx.HashRangeSplit(i * 1000 + searchBudget, 5107, edgeBuffer, Main.maxTilesX - edgeBuffer, (int)(Main.maxTilesX * 0.4) + 1, (int)(Main.maxTilesX * 0.6));
				}
				var tile = Main.tile[islandX, j];
				if (!tile.HasTile && tile.WallType == WallID.None)
				{
					bool flag2 = true;
					if (remixWorldGen)
					{
						tile = Main.tile[islandX, j];
						for (; !tile.HasTile && tile.WallType == WallID.None && j <= Main.maxTilesY - 350; j++)
						{
							tile = Main.tile[islandX, j + 1];
						}
					}
					else
					{
						tile = Main.tile[islandX, j];
						for (; !tile.HasTile && tile.WallType == WallID.None && (double)j <= Main.worldSurface; j++)
						{
							tile = Main.tile[islandX, j + 1];
						}
					}
					if ((double)j > Main.worldSurface - 10.0 && !remixWorldGen)
					{
						flag2 = false;
					}
					else if (!flag)
					{
						int checkRadius = 50;
						for (int k = islandX - checkRadius; k < islandX + checkRadius; k++)
						{
							if (k > 10 && k < Main.maxTilesX - 10)
							{
								for (int l = j - checkRadius; l < j + checkRadius; l++)
								{
									if (l > 10 && l < Main.maxTilesY - 10)
									{
										int type = Main.tile[k, l].TileType;
										switch (type)
										{
										case 189:
											flag2 = false;
											break;
										case 53:
											flag2 = false;
											break;
										default:
											if (Main.tileDungeon[type])
											{
												flag2 = false;
											}
											else if (TileID.Sets.Crimson[type])
											{
												flag2 = false;
											}
											else if (TileID.Sets.Corrupt[type])
											{
												flag2 = false;
											}
											break;
										}
									}
								}
							}
						}
						if (flag2)
						{
							int surfaceCheckRadius = 10;
							int surfaceCheckDepth = 10;
							for (int m = islandX - surfaceCheckRadius; m < islandX + surfaceCheckRadius; m++)
							{
								for (int n = j - surfaceCheckDepth; n < j - 1; n++)
								{
									var checkTile = Main.tile[m, n];
									if (checkTile.HasTile && Main.tileSolid[checkTile.TileType])
									{
										flag2 = false;
									}
									if (checkTile.WallType != WallID.None)
									{
										flag2 = false;
									}
								}
							}
						}
					}
					tile = Main.tile[islandX, j];
					if (flag2 && (Main.tile[islandX, j - 1].LiquidAmount == 0 || searchBudget < earlyPhaseThreshold / 5) && (tile.TileType == TileID.Grass || (notTheBees && tile.TileType == TileID.JungleGrass)) && (Main.tile[islandX - 1, j].TileType == TileID.Grass || (notTheBees && Main.tile[islandX - 1, j].TileType == TileID.JungleGrass)) && (Main.tile[islandX + 1, j].TileType == TileID.Grass || (notTheBees && Main.tile[islandX + 1, j].TileType == TileID.JungleGrass)))
					{
						j--;
						WorldGenHelper.PlaceTile(ctx, islandX, j, 488);
						tile = Main.tile[islandX, j];
						if (tile.HasTile && tile.TileType == TileID.FallenLog)
						{
							if (ctx.HashRange(islandX * 100 + j, 5108, 0, 2) == 0)
							{
								GenVars.logX = islandX;
								GenVars.logY = j;
							}
							searchBudget = -1;
						}
					}
				}
			}
		}
	}

	private void PassTraps(ChunkGenContext ctx)
	{
		if (!notTheBees || noTrapsWorldGen || remixWorldGen)
		{
			placingTraps = true;
			if (noTrapsWorldGen)
			{
			}
			double trapDensity = (double)Main.maxTilesX * 0.05;
			if (noTrapsWorldGen)
			{
				trapDensity = ((!tenthAnniversaryWorldGen && !notTheBees) ? (trapDensity * 100.0) : (trapDensity * 5.0));
			}
			else if (getGoodWorldGen)
			{
				trapDensity *= 1.5;
			}
			if (Main.starGame)
			{
				trapDensity *= Main.starGameMath(0.2);
			}
			for (int i = 0; (double)i < trapDensity; i++)
			{
				for (int j = 0; j < 1150; j++)
				{
					if (noTrapsWorldGen)
					{
						int trapX = ctx.HashRange(i * 1000 + j, 5109, 50, Main.maxTilesX - 50);
						int trapY = ctx.HashRange(i * 1000 + j, 5110, 50, Main.maxTilesY - 50);
						if (remixWorldGen)
						{
							trapY = ctx.HashRange(i * 1000 + j, 5111, 50, Main.maxTilesY - 210);
						}
						if (((double)trapY > Main.worldSurface || Main.tile[trapX, trapY].WallType > WallID.None) && WorldGenHelper.PlaceTrap(ctx, trapX, trapY))
						{
							break;
						}
					}
					else
					{
						int oceanTrapX = ctx.HashRange(i * 1000 + j, 5112, 200, Main.maxTilesX - 200);
						int oceanTrapY = ctx.HashRange(i * 1000 + j, 5113, (int)Main.worldSurface, Main.maxTilesY - 210);
						// 原版 while(oceanDepths) 拒绝采样 → EnsureNonOcean 坐标修正
						WorldGenHelper.EnsureNonOcean(ctx, ref oceanTrapX, oceanTrapY);
						if (Main.tile[oceanTrapX, oceanTrapY].WallType == WallID.None && WorldGenHelper.PlaceTrap(ctx, oceanTrapX, oceanTrapY))
						{
							break;
						}
					}
				}
			}
			if (noTrapsWorldGen)
			{
				double tntBarrelCount = Main.maxTilesX * 3;
				if (Main.remixWorld)
				{
					tntBarrelCount = Main.maxTilesX / 3;
				}
				if (Main.starGame)
				{
					tntBarrelCount *= Main.starGameMath(0.2);
				}
				for (int k = 0; (double)k < tntBarrelCount; k++)
				{
					if (Main.remixWorld)
					{
						WorldGenHelper.PlaceTNTBarrel(ctx, ctx.HashRange(k, 5116, 50, Main.maxTilesX - 50), ctx.HashRange(k, 5117, (int)Main.worldSurface, (int)((double)(Main.maxTilesY - 350) + Main.rockLayer) / 2));
					}
					else
					{
						WorldGenHelper.PlaceTNTBarrel(ctx, ctx.HashRange(k, 5118, 50, Main.maxTilesX - 50), ctx.HashRange(k, 5119, (int)Main.rockLayer, Main.maxTilesY - 200));
					}
				}
			}
			double sandTrapDensity = (double)Main.maxTilesX * 0.003;
			if (noTrapsWorldGen)
			{
				sandTrapDensity *= 5.0;
			}
			else if (getGoodWorldGen)
			{
				sandTrapDensity *= 1.5;
			}
			for (int l = 0; (double)l < sandTrapDensity; l++)
			{
				for (int m = 0; m < 20000; m++)
				{
					int sandTrapX = ctx.HashRange(l * 100 + m, 5130, (int)((double)Main.maxTilesX * 0.15), (int)((double)Main.maxTilesX * 0.85));
					int sandTrapY = ctx.HashRange(l * 100 + m, 5131, (int)Main.worldSurface + 20, Main.maxTilesY - 210);
					if (Main.tile[sandTrapX, sandTrapY].WallType == WallID.Sandstone && PlaceSandTrap(sandTrapX, sandTrapY))
					{
						break;
					}
				}
			}
			if (drunkWorldGen && !noTrapsWorldGen && !notTheBees)
			{
				for (int n = 0; n < 8; n++)
				{
					double drunkSleepCount = 100.0;
					for (int sandTrapAttempt = 0; (double)sandTrapAttempt < drunkSleepCount; sandTrapAttempt++)
					{
						Thread.Sleep(10);
					}
				}
			}
			if (noTrapsWorldGen)
			{
				Main.tileSolid[138] = true;
			}
			placingTraps = false;
		}
	}

	private void PassPiles(ChunkGenContext ctx)
	{
		Main.tileSolid[229] = false;
		Main.tileSolid[190] = false;
		Main.tileSolid[196] = false;
		Main.tileSolid[189] = false;
		Main.tileSolid[202] = false;
		Main.tileSolid[460] = false;
		Main.tileSolid[484] = false;
		if (noTrapsWorldGen)
		{
			Main.tileSolid[138] = false;
		}
		for (int i = 0; (double)i < (double)Main.maxTilesX * 0.06; i++)
		{
			int searchBudget = Main.maxTilesX / 2;
			bool flag = false;
			while (!flag && searchBudget > 0)
			{
				searchBudget--;
				int statueX = ctx.HashRange(searchBudget, 5122, 25, Main.maxTilesX - 25);
				int j = ctx.HashRange(searchBudget, 5123, (int)Main.worldSurface, Main.maxTilesY - 300);
				// 原版 while(oceanDepths) 拒绝采样 → EnsureNonOcean 坐标修正
				WorldGenHelper.EnsureNonOcean(ctx, ref statueX, j);
				if (!Main.tile[statueX, j].HasTile)
				{
					int statueType = 186;
					for (; !Main.tile[statueX, j + 1].HasTile && j < Main.maxTilesY - 5; j++)
					{
					}
					int statueStyle = ctx.HashRange(searchBudget * 100 + statueX, 5126, 0, 22);
					if (statueStyle >= 16 && statueStyle <= 22)
					{
						statueStyle = ctx.HashRange(searchBudget * 100 + statueX, 5127, 0, 22);
					}
					Tile tileBelow = Main.tile[statueX, j + 1];
					Tile tileAt = Main.tile[statueX, j];
					if ((tileBelow.TileType == TileID.Dirt || tileBelow.TileType == TileID.Stone || Main.tileMoss[tileBelow.TileType]) && ctx.HashRange(searchBudget * 100 + statueX, 5128, 0, 5) == 0)
					{
						statueStyle = ctx.HashRange(searchBudget * 100 + statueX, 5129, 23, 29);
						statueType = 187;
					}
					if (j > Main.maxTilesY - 300 || Main.wallDungeon[tileAt.WallType] || tileBelow.TileType == TileID.WoodBlock || tileBelow.TileType == TileID.Platforms || tileBelow.TileType == TileID.Ebonstone || tileBelow.TileType == TileID.Crimstone)
					{
						statueStyle = ctx.HashRange(searchBudget * 100 + statueX, 5130, 0, 7);
						statueType = 186;
					}
					if (tileBelow.TileType == TileID.SnowBlock || tileBelow.TileType == TileID.IceBlock || tileBelow.TileType == TileID.BreakableIce)
					{
						statueStyle = ctx.HashRange(searchBudget * 100 + statueX, 5131, 26, 32);
						statueType = 186;
					}
					if (tileBelow.TileType == TileID.JungleGrass)
					{
						statueType = 187;
						statueStyle = ctx.HashRange(searchBudget * 100 + statueX, 5132, 0, 6);
					}
					if ((tileBelow.TileType == TileID.Ash || tileBelow.TileType == TileID.Hellstone) && ctx.HashRange(searchBudget * 100 + statueX, 5133, 0, 3) < 2)
					{
						statueType = 187;
						statueStyle = ctx.HashRange(searchBudget * 100 + statueX, 5134, 6, 9);
					}
					if (tileBelow.TileType == TileID.LihzahrdBrick)
					{
						statueType = 187;
						statueStyle = ctx.HashRange(searchBudget * 100 + statueX, 5135, 18, 23);
					}
					if (tileBelow.TileType == TileID.MushroomGrass)
					{
						statueStyle = ctx.HashRange(searchBudget * 100 + statueX, 5136, 32, 35);
						statueType = 186;
					}
					if (tileBelow.TileType == TileID.Sandstone || tileBelow.TileType == TileID.HardenedSand || tileBelow.TileType == TileID.DesertFossil)
					{
						statueStyle = ctx.HashRange(searchBudget * 100 + statueX, 5137, 29, 35);
						statueType = 187;
					}
					if (tileBelow.TileType == TileID.Granite)
					{
						statueStyle = ctx.HashRange(searchBudget * 100 + statueX, 5138, 35, 41);
						statueType = 187;
					}
					if (tileBelow.TileType == TileID.Marble)
					{
						statueStyle = ctx.HashRange(searchBudget * 100 + statueX, 5139, 41, 47);
						statueType = 187;
					}
					if (statueType == 186 && statueStyle >= 7 && statueStyle <= 15 && ctx.HashRange(searchBudget * 100 + statueX, 5140, 0, 75) == 0)
					{
						statueType = 187;
						statueStyle = 17;
					}
					if (Main.wallDungeon[tileAt.WallType] && ctx.HashRange(searchBudget * 100 + statueX, 5141, 0, 3) != 0)
					{
						flag = true;
					}
					else
					{
						if (tileAt.LiquidType != LiquidID.Shimmer)
						{
							WorldGenHelper.PlaceTile(ctx, statueX, j, statueType, mute: true, forced: false, -1, statueStyle);
						}
						if (Main.tile[statueX, j].TileType == TileID.LargePiles || Main.tile[statueX, j].TileType == TileID.LargePiles2)
						{
							flag = true;
						}
						if (flag && statueType == 186 && statueStyle <= 7)
						{
							int smallPileCount = ctx.HashRange(i * 100, 5200, 1, 5);
							for (int k = 0; k < smallPileCount; k++)
							{
								int smallPileX = statueX + ctx.HashRange(i * 100 + k, 5201, -10, 11);
								int l = j - ctx.HashRange(i * 100 + k, 5202, 0, 5);
								if (!Main.tile[smallPileX, l].HasTile)
								{
									for (; !Main.tile[smallPileX, l + 1].HasTile && l < Main.maxTilesY - 5; l++)
									{
									}
									int x = ctx.HashRange(i * 100 + k, 5203, 12, 36);
									WorldGenHelper.PlaceSmallPile(ctx, smallPileX, l, x, 0, 185);
								}
							}
						}
					}
				}
			}
		}
		for (int m = 0; (double)m < (double)Main.maxTilesX * 0.01; m++)
		{
			int searchBudget = Main.maxTilesX / 2;
			bool flag2 = false;
			while (!flag2 && searchBudget > 0)
			{
				searchBudget--;
				int pileX = ctx.HashRange(m * 100 + searchBudget, 5210, 25, Main.maxTilesX - 25);
				int n = ctx.HashRange(m * 100 + searchBudget, 5211, Main.maxTilesY - 300, Main.maxTilesY - 10);
				if (!Main.tile[pileX, n].HasTile)
				{
					int pileTileType = 186;
					for (; !Main.tile[pileX, n + 1].HasTile && n < Main.maxTilesY - 5; n++)
					{
					}
					ushort tileBelowType = Main.tile[pileX, n + 1].TileType;
					int pileStyle = ctx.HashRange(m * 100 + searchBudget, 5212, 0, 22);
					if (pileStyle >= 16 && pileStyle <= 22)
					{
						pileStyle = ctx.HashRange(m * 100 + searchBudget, 5213, 0, 22);
					}
					if (n > Main.maxTilesY - 300 || Main.wallDungeon[Main.tile[pileX, n].WallType] || tileBelowType == TileID.WoodBlock || tileBelowType == TileID.Platforms)
					{
						pileStyle = ctx.HashRange(m * 100 + searchBudget, 5214, 0, 7);
					}
					if ((tileBelowType == TileID.Ash || tileBelowType == TileID.Hellstone) && ctx.HashRange(m * 100 + searchBudget, 5215, 0, 3) < 2)
					{
						pileTileType = 187;
						pileStyle = ctx.HashRange(m * 100 + searchBudget, 5216, 6, 9);
					}
					if (tileBelowType == TileID.SnowBlock || tileBelowType == TileID.IceBlock || tileBelowType == TileID.BreakableIce)
					{
						pileStyle = ctx.HashRange(m * 100 + searchBudget, 5217, 26, 32);
					}
					WorldGenHelper.PlaceTile(ctx, pileX, n, pileTileType, mute: true, forced: false, -1, pileStyle);
					if (Main.tile[pileX, n].TileType == TileID.LargePiles || Main.tile[pileX, n].TileType == TileID.LargePiles2)
					{
						flag2 = true;
					}
					if (flag2 && pileTileType == 186 && pileStyle <= 7)
					{
						int smallPileCount = ctx.HashRange(m * 100 + searchBudget, 5218, 1, 5);
						for (int k = 0; k < smallPileCount; k++)
						{
							int smallPileX = pileX + ctx.HashRange(m * 100 + searchBudget + k, 5219, -10, 11);
							int smallPileY = n - ctx.HashRange(m * 100 + searchBudget + k, 5220, 0, 5);
							if (!Main.tile[smallPileX, smallPileY].HasTile)
							{
								for (; !Main.tile[smallPileX, smallPileY + 1].HasTile && smallPileY < Main.maxTilesY - 5; smallPileY++)
								{
								}
								int x2 = ctx.HashRange(m * 100 + searchBudget + k, 5221, 12, 36);
								WorldGenHelper.PlaceSmallPile(ctx, smallPileX, smallPileY, x2, 0, 185);
							}
						}
					}
				}
			}
		}
		for (int i = 0; (double)i < (double)Main.maxTilesX * 0.003; i++)
		{
			int searchBudget = Main.maxTilesX / 2;
			bool flag3 = false;
			while (!flag3 && searchBudget > 0)
			{
				searchBudget--;
				int pileTileType = 186;
				int pileX = ctx.HashRange(i * 100 + searchBudget, 5230, 25, Main.maxTilesX - 25);
				int pileY = ctx.HashRange(i * 100 + searchBudget, 5231, 10, (int)Main.worldSurface);
				// 原版 while(oceanDepths) 拒绝采样 → EnsureNonOcean 坐标修正
				WorldGenHelper.EnsureNonOcean(ctx, ref pileX, pileY);
				if (!Main.tile[pileX, pileY].HasTile)
				{
					for (; !Main.tile[pileX, pileY + 1].HasTile && pileY < Main.maxTilesY - 5; pileY++)
					{
					}
					ushort tileBelowType = Main.tile[pileX, pileY + 1].TileType;
					int pileStyle = ctx.HashRange(i * 100 + searchBudget, 5234, 7, 13);
					if (pileY > Main.maxTilesY - 300 || Main.wallDungeon[Main.tile[pileX, pileY].WallType] || tileBelowType == TileID.WoodBlock || tileBelowType == TileID.Platforms || tileBelowType == TileID.Ebonstone || tileBelowType == TileID.Crimstone || tileBelowType == TileID.Crimsand || tileBelowType == TileID.Ebonsand)
					{
						pileStyle = -1;
					}
					if (tileBelowType == TileID.SnowBlock || tileBelowType == TileID.IceBlock || tileBelowType == TileID.BreakableIce)
					{
						pileStyle = ctx.HashRange(i * 100 + searchBudget, 5235, 26, 32);
					}
					if (tileBelowType == TileID.Sand)
					{
						pileTileType = 187;
						pileStyle = ctx.HashRange(i * 100 + searchBudget, 5236, 52, 55);
					}
					if (tileBelowType == TileID.Grass || Main.tile[pileX - 1, pileY + 1].TileType == TileID.Grass || Main.tile[pileX + 1, pileY + 1].TileType == TileID.Grass)
					{
						pileTileType = 187;
						pileStyle = ctx.HashRange(i * 100 + searchBudget, 5237, 14, 17);
					}
					if (tileBelowType == TileID.SandstoneBrick || tileBelowType == TileID.SandStoneSlab)
					{
						pileTileType = 186;
						pileStyle = ctx.HashRange(i * 100 + searchBudget, 5238, 0, 7);
					}
					if (pileStyle >= 0)
					{
						WorldGenHelper.PlaceTile(ctx, pileX, pileY, pileTileType, mute: true, forced: false, -1, pileStyle);
					}
					if (Main.tile[pileX, pileY].TileType == pileTileType)
					{
						flag3 = true;
					}
				}
			}
		}
		for (int i = 0; (double)i < (double)Main.maxTilesX * 0.0035; i++)
		{
			int searchBudget = Main.maxTilesX / 2;
			bool flag4 = false;
			while (!flag4 && searchBudget > 0)
			{
				searchBudget--;
				int pileX = ctx.HashRange(i * 100 + searchBudget, 5240, 25, Main.maxTilesX - 25);
				int pileY = ctx.HashRange(i * 100 + searchBudget, 5241, 10, (int)Main.worldSurface);
				if (!Main.tile[pileX, pileY].HasTile && Main.tile[pileX, pileY].WallType > WallID.None)
				{
					int pileTileType = 186;
					for (; !Main.tile[pileX, pileY + 1].HasTile && pileY < Main.maxTilesY - 5; pileY++)
					{
					}
					ushort tileBelowType = Main.tile[pileX, pileY + 1].TileType;
					int pileStyle = ctx.HashRange(i * 100 + searchBudget, 5242, 7, 13);
					if (pileY > Main.maxTilesY - 300 || Main.wallDungeon[Main.tile[pileX, pileY].WallType] || tileBelowType == TileID.WoodBlock || tileBelowType == TileID.Platforms)
					{
						pileStyle = -1;
					}
					if (tileBelowType == TileID.Ebonstone)
					{
						pileStyle = ctx.HashRange(i * 100 + searchBudget, 5243, 0, 7);
					}
					if (tileBelowType == TileID.SnowBlock || tileBelowType == TileID.IceBlock || tileBelowType == TileID.BreakableIce)
					{
						pileStyle = ctx.HashRange(i * 100 + searchBudget, 5244, 26, 32);
					}
					if (tileBelowType == TileID.Grass || Main.tile[pileX - 1, pileY + 1].TileType == TileID.Grass || Main.tile[pileX + 1, pileY + 1].TileType == TileID.Grass)
					{
						pileTileType = 187;
						pileStyle = ctx.HashRange(i * 100 + searchBudget, 5245, 14, 17);
					}
					if (tileBelowType == TileID.SandstoneBrick || tileBelowType == TileID.SandStoneSlab)
					{
						pileTileType = 186;
						pileStyle = ctx.HashRange(i * 100 + searchBudget, 5246, 0, 7);
					}
					if (pileStyle >= 0)
					{
						WorldGenHelper.PlaceTile(ctx, pileX, pileY, pileTileType, mute: true, forced: false, -1, pileStyle);
					}
					if (Main.tile[pileX, pileY].TileType == pileTileType)
					{
						flag4 = true;
					}
					if (flag4 && pileStyle <= 7)
					{
						int smallPileCount = ctx.HashRange(i * 100 + searchBudget, 5247, 1, 5);
						for (int k = 0; k < smallPileCount; k++)
						{
							int smallPileX = pileX + ctx.HashRange(i * 100 + searchBudget + k, 5248, -10, 11);
							int smallPileY = pileY - ctx.HashRange(i * 100 + searchBudget + k, 5249, 0, 5);
							if (!Main.tile[smallPileX, smallPileY].HasTile)
							{
								for (; !Main.tile[smallPileX, smallPileY + 1].HasTile && smallPileY < Main.maxTilesY - 5; smallPileY++)
								{
								}
								int x3 = ctx.HashRange(i * 100 + searchBudget + k, 5250, 12, 36);
								WorldGenHelper.PlaceSmallPile(ctx, smallPileX, smallPileY, x3, 0, 185);
							}
						}
					}
				}
			}
		}
		for (int i = 0; (double)i < (double)Main.maxTilesX * 0.6; i++)
		{
			int searchBudget = Main.maxTilesX / 2;
			bool flag5 = false;
			while (!flag5 && searchBudget > 0)
			{
				searchBudget--;
				int pileX = ctx.HashRange(i * 100 + searchBudget, 5260, 25, Main.maxTilesX - 25);
				int pileY = ctx.HashRange(i * 100 + searchBudget, 5261, (int)Main.worldSurface, Main.maxTilesY - 20);
				if (Main.tile[pileX, pileY].WallType == WallID.LihzahrdBrickUnsafe && ctx.HashRange(i * 100 + searchBudget, 5262, 0, 2) == 0)
				{
					pileX = ctx.HashRange(i * 100 + searchBudget + 1000, 5263, 25, Main.maxTilesX - 25);
					pileY = ctx.HashRange(i * 100 + searchBudget + 1000, 5264, (int)Main.worldSurface, Main.maxTilesY - 20);
				}
				// 原版 while(oceanDepths) 拒绝采样 → EnsureNonOcean 坐标修正
				WorldGenHelper.EnsureNonOcean(ctx, ref pileX, pileY);
				if (!Main.tile[pileX, pileY].HasTile)
				{
					for (; !Main.tile[pileX, pileY + 1].HasTile && pileY < Main.maxTilesY - 5; pileY++)
					{
					}
					ushort tileBelowType = Main.tile[pileX, pileY + 1].TileType;
					int pileCategory = ctx.HashRange(i * 100 + searchBudget, 5267, 0, 2);
					int pileStyle = ctx.HashRange(i * 100 + searchBudget, 5268, 0, 36);
					if (pileStyle >= 28 && pileStyle <= 35)
					{
						pileStyle = ctx.HashRange(i * 100 + searchBudget, 5269, 0, 36);
					}
					if (pileCategory == 1)
					{
						pileStyle = ctx.HashRange(i * 100 + searchBudget, 5270, 0, 25);
						if (pileStyle >= 16 && pileStyle <= 24)
						{
							pileStyle = ctx.HashRange(i * 100 + searchBudget, 5271, 0, 25);
						}
					}
					if (pileY > Main.maxTilesY - 300)
					{
						if (pileCategory == 0)
						{
							pileStyle = ctx.HashRange(i * 100 + searchBudget, 5272, 12, 28);
						}
						if (pileCategory == 1)
						{
							pileStyle = ctx.HashRange(i * 100 + searchBudget, 5273, 6, 16);
						}
					}
					if (Main.wallDungeon[Main.tile[pileX, pileY].WallType] || tileBelowType == TileID.WoodBlock || tileBelowType == TileID.Platforms || tileBelowType == TileID.Ebonstone || tileBelowType == TileID.Crimstone || Main.tile[pileX, pileY].WallType == WallID.LihzahrdBrickUnsafe)
					{
						if (pileCategory == 0 && pileStyle < 12)
						{
							pileStyle += 12;
						}
						if (pileCategory == 1 && pileStyle < 6)
						{
							pileStyle += 6;
						}
						if (pileCategory == 1 && pileStyle >= 17)
						{
							pileStyle -= 10;
						}
					}
					if (tileBelowType == TileID.SnowBlock || tileBelowType == TileID.IceBlock || tileBelowType == TileID.BreakableIce)
					{
						if (pileCategory == 0 && pileStyle < 12)
						{
							pileStyle += 36;
						}
						if (pileCategory == 1 && pileStyle >= 20)
						{
							pileStyle += 6;
						}
						if (pileCategory == 1 && pileStyle < 6)
						{
							pileStyle += 25;
						}
					}
					if (tileBelowType == TileID.SandstoneBrick || tileBelowType == TileID.SandStoneSlab)
					{
						if (pileCategory == 0)
						{
							pileStyle = ctx.HashRange(i * 100 + searchBudget, 5274, 12, 28);
						}
						if (pileCategory == 1)
						{
							pileStyle = ctx.HashRange(i * 100 + searchBudget, 5275, 12, 19);
						}
					}
					if (tileBelowType == TileID.Granite)
					{
						if (pileCategory == 0)
						{
							pileStyle = ctx.HashRange(i * 100 + searchBudget, 5276, 60, 66);
						}
						if (pileCategory == 1)
						{
							pileStyle = ctx.HashRange(i * 100 + searchBudget, 5277, 47, 53);
						}
					}
					if (tileBelowType == TileID.Marble)
					{
						if (pileCategory == 0)
						{
							pileStyle = ctx.HashRange(i * 100 + searchBudget, 5278, 66, 72);
						}
						if (pileCategory == 1)
						{
							pileStyle = ctx.HashRange(i * 100 + searchBudget, 5279, 53, 59);
						}
					}
					if (Main.wallDungeon[Main.tile[pileX, pileY].WallType] && ctx.HashRange(i * 100 + searchBudget, 5280, 0, 3) != 0)
					{
						flag5 = true;
					}
					else if (Main.tile[pileX, pileY].LiquidType != LiquidID.Shimmer)
					{
						flag5 = WorldGenHelper.PlaceSmallPile(ctx, pileX, pileY, pileStyle, pileCategory, 185);
					}
					if (flag5 && pileCategory == 1 && pileStyle >= 6 && pileStyle <= 15)
					{
						int smallPileCount = ctx.HashRange(i * 100 + searchBudget, 5281, 1, 5);
						for (int k = 0; k < smallPileCount; k++)
						{
							int smallPileX = pileX + ctx.HashRange(i * 100 + searchBudget + k, 5282, -10, 11);
							int smallPileY = pileY - ctx.HashRange(i * 100 + searchBudget + k, 5283, 0, 5);
							if (!Main.tile[smallPileX, smallPileY].HasTile)
							{
								for (; !Main.tile[smallPileX, smallPileY + 1].HasTile && smallPileY < Main.maxTilesY - 5; smallPileY++)
								{
								}
								int x4 = ctx.HashRange(i * 100 + searchBudget + k, 5284, 12, 36);
								WorldGenHelper.PlaceSmallPile(ctx, smallPileX, smallPileY, x4, 0, 185);
							}
						}
					}
				}
			}
		}
		for (int i = 0; (double)i < (double)Main.maxTilesX * 0.02; i++)
		{
			int searchBudget = Main.maxTilesX / 2;
			bool flag6 = false;
			while (!flag6 && searchBudget > 0)
			{
				searchBudget--;
				int pileX = ctx.HashRange(i * 100 + searchBudget, 5290, 25, Main.maxTilesX - 25);
				int pileY = ctx.HashRange(i * 100 + searchBudget, 5291, 15, (int)Main.worldSurface);
				// 原版 while(oceanDepths) 拒绝采样 → EnsureNonOcean 坐标修正
				WorldGenHelper.EnsureNonOcean(ctx, ref pileX, pileY);
				if (!Main.tile[pileX, pileY].HasTile)
				{
					for (; !Main.tile[pileX, pileY + 1].HasTile && pileY < Main.maxTilesY - 5; pileY++)
					{
					}
					ushort tileBelowType = Main.tile[pileX, pileY + 1].TileType;
					int pileCategory = ctx.HashRange(i * 100 + searchBudget, 5294, 0, 2);
					int pileStyle = ctx.HashRange(i * 100 + searchBudget, 5295, 0, 11);
					if (pileCategory == 1)
					{
						pileStyle = ctx.HashRange(i * 100 + searchBudget, 5296, 0, 5);
					}
					if (tileBelowType == TileID.SnowBlock || tileBelowType == TileID.IceBlock || tileBelowType == TileID.BreakableIce)
					{
						if (pileCategory == 0 && pileStyle < 12)
						{
							pileStyle += 36;
						}
						if (pileCategory == 1 && pileStyle >= 20)
						{
							pileStyle += 6;
						}
						if (pileCategory == 1 && pileStyle < 6)
						{
							pileStyle += 25;
						}
					}
					if (tileBelowType == TileID.Grass && pileCategory == 1)
					{
						pileStyle = ctx.HashRange(i * 100 + searchBudget, 5297, 38, 41);
					}
					if (tileBelowType == TileID.SandstoneBrick || tileBelowType == TileID.SandStoneSlab)
					{
						if (pileCategory == 0)
						{
							pileStyle = ctx.HashRange(i * 100 + searchBudget, 5298, 12, 28);
						}
						if (pileCategory == 1)
						{
							pileStyle = ctx.HashRange(i * 100 + searchBudget, 5299, 12, 19);
						}
					}
					if (!Main.wallDungeon[Main.tile[pileX, pileY].WallType] && tileBelowType != TileID.WoodBlock && tileBelowType != TileID.Platforms && tileBelowType != TileID.BlueDungeonBrick && tileBelowType != TileID.GreenDungeonBrick && tileBelowType != TileID.PinkDungeonBrick && tileBelowType != TileID.CrackedBlueDungeonBrick && tileBelowType != TileID.CrackedGreenDungeonBrick && tileBelowType != TileID.CrackedPinkDungeonBrick && tileBelowType != TileID.GoldBrick && tileBelowType != TileID.SilverBrick && tileBelowType != TileID.CopperBrick && tileBelowType != TileID.TinBrick && tileBelowType != TileID.TungstenBrick && tileBelowType != TileID.PlatinumBrick && tileBelowType != TileID.Sand && tileBelowType != TileID.Ebonstone && tileBelowType != TileID.Crimstone)
					{
						flag6 = WorldGenHelper.PlaceSmallPile(ctx, pileX, pileY, pileStyle, pileCategory, 185);
					}
				}
			}
		}
		for (int i = 0; (double)i < (double)Main.maxTilesX * 0.15; i++)
		{
			int searchBudget = Main.maxTilesX / 2;
			bool flag7 = false;
			while (!flag7 && searchBudget > 0)
			{
				searchBudget--;
				int pileX = ctx.HashRange(i * 100 + searchBudget, 5300, 25, Main.maxTilesX - 25);
				int pileY = ctx.HashRange(i * 100 + searchBudget, 5301, 15, (int)Main.worldSurface);
				if (!Main.tile[pileX, pileY].HasTile && (Main.tile[pileX, pileY].WallType == WallID.DirtUnsafe || Main.tile[pileX, pileY].WallType == WallID.SnowWallUnsafe))
				{
					for (; !Main.tile[pileX, pileY + 1].HasTile && pileY < Main.maxTilesY - 5; pileY++)
					{
					}
					ushort tileBelowType = Main.tile[pileX, pileY + 1].TileType;
					int pileCategory = ctx.HashRange(i * 100 + searchBudget, 5302, 0, 2);
					int pileStyle = ctx.HashRange(i * 100 + searchBudget, 5303, 0, 11);
					if (pileCategory == 1)
					{
						pileStyle = ctx.HashRange(i * 100 + searchBudget, 5304, 0, 5);
					}
					if (tileBelowType == TileID.SnowBlock || tileBelowType == TileID.IceBlock || tileBelowType == TileID.BreakableIce)
					{
						if (pileCategory == 0 && pileStyle < 12)
						{
							pileStyle += 36;
						}
						if (pileCategory == 1 && pileStyle >= 20)
						{
							pileStyle += 6;
						}
						if (pileCategory == 1 && pileStyle < 6)
						{
							pileStyle += 25;
						}
					}
					if (tileBelowType == TileID.Grass && pileCategory == 1)
					{
						pileStyle = ctx.HashRange(i * 100 + searchBudget, 5305, 38, 41);
					}
					if (tileBelowType == TileID.SandstoneBrick || tileBelowType == TileID.SandStoneSlab)
					{
						if (pileCategory == 0)
						{
							pileStyle = ctx.HashRange(i * 100 + searchBudget, 5306, 12, 28);
						}
						if (pileCategory == 1)
						{
							pileStyle = ctx.HashRange(i * 100 + searchBudget, 5307, 12, 19);
						}
					}
					if ((Main.tile[pileX, pileY].LiquidAmount != byte.MaxValue || tileBelowType != TileID.Sand || Main.tile[pileX, pileY].WallType != WallID.None) && !Main.wallDungeon[Main.tile[pileX, pileY].WallType] && tileBelowType != TileID.WoodBlock && tileBelowType != TileID.Platforms && tileBelowType != TileID.BlueDungeonBrick && tileBelowType != TileID.GreenDungeonBrick && tileBelowType != TileID.PinkDungeonBrick && tileBelowType != TileID.CrackedBlueDungeonBrick && tileBelowType != TileID.CrackedGreenDungeonBrick && tileBelowType != TileID.CrackedPinkDungeonBrick && tileBelowType != TileID.GoldBrick && tileBelowType != TileID.SilverBrick && tileBelowType != TileID.CopperBrick && tileBelowType != TileID.TinBrick && tileBelowType != TileID.TungstenBrick && tileBelowType != TileID.PlatinumBrick && tileBelowType != TileID.Ebonstone && tileBelowType != TileID.Crimstone)
					{
						flag7 = WorldGenHelper.PlaceSmallPile(ctx, pileX, pileY, pileStyle, pileCategory, 185);
					}
				}
			}
		}
		Main.tileSolid[190] = true;
		Main.tileSolid[192] = true;
		Main.tileSolid[196] = true;
		Main.tileSolid[189] = true;
		Main.tileSolid[202] = true;
		Main.tileSolid[225] = true;
		Main.tileSolid[460] = true;
		Main.tileSolid[138] = true;
	}

	private void PassSpawnPoint(ChunkGenContext ctx)
	{
		int searchRadius = 5;
		bool flag = true;
		int spawnSearchX = Main.maxTilesX / 2;
		if (Main.tenthAnniversaryWorld && !remixWorldGen)
		{
			int beachEdge = GenVars.beachBordersWidth + 15;
			spawnSearchX = ((ctx.HashRange(0, 5310, 0, 2) != 0) ? (Main.maxTilesX - beachEdge) : beachEdge);
		}
		while (flag)
		{
			int candidateX = spawnSearchX + ctx.HashRange(0, 5311, -searchRadius, searchRadius + 1);
			for (int i = 0; i < Main.maxTilesY; i++)
			{
				if (Main.tile[candidateX, i].HasTile)
				{
					Main.spawnTileX = candidateX;
					Main.spawnTileY = i;
					break;
				}
			}
			flag = false;
			searchRadius++;
			if ((double)Main.spawnTileY > Main.worldSurface)
			{
				flag = true;
			}
			if (Main.tile[Main.spawnTileX, Main.spawnTileY - 1].LiquidAmount > 0)
			{
				flag = true;
			}
		}
		int fineSearchRadius = 10;
		while ((double)Main.spawnTileY > Main.worldSurface)
		{
			int fineCandidateX = ctx.HashRange(fineSearchRadius, 5312, spawnSearchX - fineSearchRadius, spawnSearchX + fineSearchRadius);
			for (int j = 0; j < Main.maxTilesY; j++)
			{
				if (Main.tile[fineCandidateX, j].HasTile)
				{
					Main.spawnTileX = fineCandidateX;
					Main.spawnTileY = j;
					break;
				}
			}
			fineSearchRadius++;
		}
		if (remixWorldGen)
		{
			int spawnSearchY = Main.maxTilesY - 10;
			while (spawnSearchY > 0 && WorldGenHelper.SolidTile(ctx, Main.spawnTileX, spawnSearchY))
			{
				spawnSearchY--;
			}
			Main.spawnTileY = spawnSearchY + 1;
		}
	}

	private void PassGrassWall(ChunkGenContext ctx)
	{
		maxTileCount = 3500;
		for (int x = 0; x < ctx.Geometry.Width; x++)
		{
			long globalX = ctx.ChunkStartX + x;
			if (x < 50 || x >= Main.maxTilesX - 50)
				continue;
			for (int j = 0; (double)j < Main.worldSurface - 10.0; j++)
			{
				if (ctx.HashRange(globalX * 10000 + j, 3800, 0, 4) == 0)
				{
					bool flag = false;
					int bestCaveX = -1;
					int bestCaveY = -1;
					if (Main.tile[x, j].HasTile && Main.tile[x, j].TileType == TileID.Grass && (Main.tile[x, j].WallType == WallID.DirtUnsafe || Main.tile[x, j].WallType == WallID.GrassUnsafe))
					{
						for (int k = x - 1; k <= x + 1; k++)
						{
							for (int l = j - 1; l <= j + 1; l++)
							{
								if (Main.tile[k, l].WallType == WallID.None && !WorldGenHelper.SolidTile(ctx, k, l))
								{
									flag = true;
								}
							}
						}
						if (flag)
						{
							for (int m = x - 1; m <= x + 1; m++)
							{
								for (int n = j - 1; n <= j + 1; n++)
								{
									if ((Main.tile[m, n].WallType == WallID.DirtUnsafe || Main.tile[m, n].WallType == WallID.MudUnsafe) && !WorldGenHelper.SolidTile(ctx, m, n))
									{
										bestCaveX = m;
										bestCaveY = n;
									}
								}
							}
						}
					}
					if (flag && bestCaveX > -1 && bestCaveY > -1 && countDirtTiles(bestCaveX, bestCaveY) < maxTileCount)
					{
						try
						{
							ushort wallType = 63;
							if (dontStarveWorldGen && ctx.HashRange(globalX * 10000 + j, 3801, 0, 3) != 0)
							{
								wallType = 62;
							}
							Spread.Wall2(bestCaveX, bestCaveY, wallType);
						}
						catch
						{
						}
					}
				}
			}
		}
		for (int x2 = 0; x2 < ctx.Geometry.Width; x2++)
		{
			long globalX2 = ctx.ChunkStartX + x2;
			if (x2 < 5 || x2 >= Main.maxTilesX - 5)
				continue;
			for (int surfaceY = 10; (double)surfaceY < Main.worldSurface - 1.0; surfaceY++)
			{
				Tile surfaceTile = Main.tile[x2, surfaceY];
				if (surfaceTile.WallType == WallID.GrassUnsafe && ctx.HashRange(globalX2 * 10000 + surfaceY, 3802, 0, 10) == 0)
				{
					surfaceTile.WallType = WallID.FlowerUnsafe;
				}
				if (surfaceTile.HasTile && surfaceTile.TileType == TileID.Dirt)
				{
					bool flag2 = false;
					for (int neighborX = x2 - 1; neighborX <= x2 + 1; neighborX++)
					{
						for (int neighborY = surfaceY - 1; neighborY <= surfaceY + 1; neighborY++)
						{
							if (Main.tile[neighborX, neighborY].WallType == WallID.GrassUnsafe || Main.tile[neighborX, neighborY].WallType == WallID.FlowerUnsafe)
							{
								flag2 = true;
								break;
							}
						}
					}
					if (flag2)
					{
						WorldGenHelper.SpreadGrass(ctx, x2, surfaceY);
					}
				}
			}
		}
	}

	private void PassGuide(ChunkGenContext ctx)
	{
		if (Main.tenthAnniversaryWorld)
		{
			BirthdayParty.GenuineParty = true;
			BirthdayParty.PartyDaysOnCooldown = 5;
			if (getGoodWorldGen)
			{
				Main.afterPartyOfDoom = true;
			}
			int npcIdx;
			if (remixWorldGen)
			{
				npcIdx = NPC.NewNPC(new EntitySource_WorldGen(), Main.spawnTileX * 16, Main.spawnTileY * 16, NPCID.TaxCollector);
				NPC.savedTaxCollector = true;
			}
			else
			{
				npcIdx = NPC.NewNPC(new EntitySource_WorldGen(), Main.spawnTileX * 16, Main.spawnTileY * 16, NPCID.Guide);
			}
			NPC npc = Main.npc[npcIdx];
			npc.homeTileX = Main.spawnTileX;
			npc.homeTileY = Main.spawnTileY;
			npc.direction = 1;
			npc.homeless = true;
			npc.GivenName = Language.GetTextValue("GuideNames.Andrew");
			BirthdayParty.CelebratingNPCs.Add(npcIdx);
			Point adjustedFloorPosition = WorldGenHelper.GetAdjustedFloorPosition(ctx, Main.spawnTileX + 2, Main.spawnTileY);
			npcIdx = NPC.NewNPC(new EntitySource_WorldGen(), adjustedFloorPosition.X * 16, adjustedFloorPosition.Y * 16, NPCID.Steampunker);
			npc = Main.npc[npcIdx];
			npc.homeTileX = adjustedFloorPosition.X;
			npc.homeTileY = adjustedFloorPosition.Y;
			npc.direction = -1;
			npc.homeless = true;
			npc.GivenName = Language.GetTextValue("SteampunkerNames.Whitney");
			BirthdayParty.CelebratingNPCs.Add(npcIdx);
			adjustedFloorPosition = WorldGenHelper.GetAdjustedFloorPosition(ctx, Main.spawnTileX - 2, Main.spawnTileY);
			npcIdx = NPC.NewNPC(new EntitySource_WorldGen(), adjustedFloorPosition.X * 16, adjustedFloorPosition.Y * 16, NPCID.Princess);
			npc = Main.npc[npcIdx];
			npc.homeTileX = adjustedFloorPosition.X;
			npc.homeTileY = adjustedFloorPosition.Y;
			npc.direction = 1;
			npc.homeless = true;
			npc.GivenName = Language.GetTextValue("PrincessNames.Yorai");
			BirthdayParty.CelebratingNPCs.Add(npcIdx);
			NPC.unlockedPrincessSpawn = true;
			adjustedFloorPosition = WorldGenHelper.GetAdjustedFloorPosition(ctx, Main.spawnTileX + 4, Main.spawnTileY);
			npcIdx = NPC.NewNPC(new EntitySource_WorldGen(), adjustedFloorPosition.X * 16, adjustedFloorPosition.Y * 16, NPCID.PartyGirl);
			npc = Main.npc[npcIdx];
			npc.homeTileX = adjustedFloorPosition.X;
			npc.homeTileY = adjustedFloorPosition.Y;
			npc.direction = -1;
			npc.homeless = true;
			npc.GivenName = Language.GetTextValue("PartyGirlNames.Amanda");
			BirthdayParty.CelebratingNPCs.Add(npcIdx);
			NPC.unlockedPartyGirlSpawn = true;
			adjustedFloorPosition = WorldGenHelper.GetAdjustedFloorPosition(ctx, Main.spawnTileX - 4, Main.spawnTileY);
			if (Main.remixWorld)
			{
				npcIdx = NPC.NewNPC(new EntitySource_WorldGen(), adjustedFloorPosition.X * 16, adjustedFloorPosition.Y * 16, NPCID.TownSlimeRainbow);
				npc = Main.npc[npcIdx];
				npc.GivenName = Language.GetTextValue("SlimeNames_Rainbow.Slimestar");
				NPC.unlockedSlimeRainbowSpawn = true;
			}
			else
			{
				npcIdx = NPC.NewNPC(new EntitySource_WorldGen(), adjustedFloorPosition.X * 16, adjustedFloorPosition.Y * 16, NPCID.TownBunny);
				npc = Main.npc[npcIdx];
				NPC.boughtBunny = true;
				npc.townNpcVariationIndex = 1;
			}
			npc.homeTileX = adjustedFloorPosition.X;
			npc.homeTileY = adjustedFloorPosition.Y;
			npc.direction = 1;
			npc.homeless = true;
		}
		else if (remixWorldGen)
		{
			int taxCollectorIdx = NPC.NewNPC(new EntitySource_WorldGen(), Main.spawnTileX * 16, Main.spawnTileY * 16, NPCID.TaxCollector);
			NPC npc = Main.npc[taxCollectorIdx];
			npc.homeTileX = Main.spawnTileX;
			npc.homeTileY = Main.spawnTileY;
			npc.direction = 1;
			npc.homeless = true;
			NPC.savedTaxCollector = true;
		}
		else if (notTheBees)
		{
			int merchantIdx = NPC.NewNPC(new EntitySource_WorldGen(), Main.spawnTileX * 16, Main.spawnTileY * 16, NPCID.Merchant);
			NPC npc = Main.npc[merchantIdx];
			npc.homeTileX = Main.spawnTileX;
			npc.homeTileY = Main.spawnTileY;
			npc.direction = 1;
			npc.homeless = true;
			NPC.unlockedMerchantSpawn = true;
		}
		else if (drunkWorldGen)
		{
			int partyGirlIdx = NPC.NewNPC(new EntitySource_WorldGen(), Main.spawnTileX * 16, Main.spawnTileY * 16, NPCID.PartyGirl);
			NPC npc = Main.npc[partyGirlIdx];
			npc.homeTileX = Main.spawnTileX;
			npc.homeTileY = Main.spawnTileY;
			npc.direction = 1;
			npc.homeless = true;
			NPC.unlockedPartyGirlSpawn = true;
		}
		else if (getGoodWorldGen)
		{
			int demolitionistIdx = NPC.NewNPC(new EntitySource_WorldGen(), Main.spawnTileX * 16, Main.spawnTileY * 16, NPCID.Demolitionist);
			NPC npc = Main.npc[demolitionistIdx];
			npc.homeTileX = Main.spawnTileX;
			npc.homeTileY = Main.spawnTileY;
			npc.direction = 1;
			npc.homeless = true;
			NPC.unlockedDemolitionistSpawn = true;
		}
		else
		{
			int guideIdx = NPC.NewNPC(new EntitySource_WorldGen(), Main.spawnTileX * 16, Main.spawnTileY * 16, NPCID.Guide);
			NPC npc = Main.npc[guideIdx];
			npc.homeTileX = Main.spawnTileX;
			npc.homeTileY = Main.spawnTileY;
			npc.direction = 1;
			npc.homeless = true;
		}
	}

	private void PassSunflowers(ChunkGenContext ctx)
	{
		double num = (double)Main.maxTilesX * 0.002;
		for (int i = 0; (double)i < num; i++)
		{
			int num2 = 0;
			int num3 = 0;
			_ = Main.maxTilesX / 2;
			int num4 = ctx.HashRange(i, 5320, 0, Main.maxTilesX);
			num2 = num4 - ctx.HashRange(i, 5321, 0, 10) - 7;
			num3 = num4 + ctx.HashRange(i, 5322, 0, 10) + 7;
			if (num2 < 0)
			{
				num2 = 0;
			}
			if (num3 > Main.maxTilesX - 1)
			{
				num3 = Main.maxTilesX - 1;
			}
			int num5 = 1;
			int num6 = (int)Main.worldSurface - 1;
			for (int j = num2; j < num3; j++)
			{
				for (int k = num5; k < num6; k++)
				{
					if (Main.tile[j, k].TileType == TileID.Grass && Main.tile[j, k].HasTile && !Main.tile[j, k - 1].HasTile)
					{
						WorldGenHelper.PlaceTile(ctx, j, k - 1, 27, mute: true);
					}
					if (Main.tile[j, k].HasTile)
					{
						break;
					}
				}
			}
		}
	}

	private void PassPlantingTrees(ChunkGenContext ctx)
	{
		if (!drunkWorldGen && !Main.tenthAnniversaryWorld)
		{
			for (int i = 0; (double)i < (double)Main.maxTilesX * 0.003; i++)
			{
				int num = ctx.HashRange(i, 5330, 50, Main.maxTilesX - 50);
				int num2 = ctx.HashRange(i, 5331, 25, 50);
				for (int j = num - num2; j < num + num2; j++)
				{
					for (int k = 20; (double)k < Main.worldSurface; k++)
					{
						GrowEpicTree(j, k);
					}
				}
			}
		}
		AddTrees();
	}

	private void PassHerbs(ChunkGenContext ctx)
	{
		double num = (double)Main.maxTilesX * 1.7;
		if (remixWorldGen)
		{
			num *= 5.0;
		}
		for (int i = 0; (double)i < num; i++)
		{
			PlantAlch();
		}
	}

	private void PassDyePlants(ChunkGenContext ctx)
	{
		for (int i = 0; i < ctx.Geometry.Width; i++)
		{
			plantDye(ctx.HashRange(i, 5340, 100, Main.maxTilesX - 100), ctx.HashRange(i, 5341, 100, Main.UnderworldLayer));
		}
		WorldGenHelper.MatureTheHerbPlants(ctx);
		WorldGenHelper.GrowGlowTulips(ctx);
	}

	private void PassWebsAndHoney(ChunkGenContext ctx)
	{
		for (int x = 0; x < ctx.Geometry.Width; x++)
		{
			long globalX = ctx.ChunkStartX + x;
			if (x < 100 || x >= Main.maxTilesX - 100)
				continue;
			int num = (int)Main.worldSurface;
			if (dontStarveWorldGen)
			{
				num = 50;
			}
			for (int j = num; j < Main.maxTilesY - 100; j++)
			{
				if (Main.tile[x, j].WallType == WallID.HiveUnsafe)
				{
					if (Main.tile[x, j].LiquidAmount > 0)
					{
						Tile t39 = Main.tile[x,  j];
						t39.LiquidType = LiquidID.Honey;
					}
					if (ctx.HashRange(globalX * 10000 + j, 4200, 0, 3) == 0)
					{
						PlaceTight(x, j);
					}
				}
				if (Main.tile[x, j].WallType == WallID.SpiderUnsafe)
				{
					Main.tile[x, j].LiquidAmount = 0;
					Tile t40 = Main.tile[x,  j];
					t40.LiquidType = LiquidID.Water;
				}
				if (Main.tile[x, j].WallType == WallID.SpiderUnsafe && !Main.tile[x, j].HasTile && ctx.HashRange(globalX * 10000 + j, 4201, 0, 10) != 0)
				{
					int num2 = ctx.HashRange(globalX * 10000 + j, 4202, 2, 5);
					int num3 = x - num2;
					int num4 = x + num2;
					int num5 = j - num2;
					int num6 = j + num2;
					bool flag = false;
					for (int k = num3; k <= num4; k++)
					{
						for (int l = num5; l <= num6; l++)
						{
							if (WorldGenHelper.SolidTile(ctx, k, l))
							{
								flag = true;
								break;
							}
						}
					}
					if (flag)
					{
						WorldGenHelper.PlaceTile(ctx, x, j, 51, mute: true);
						WorldGenHelper.TileFrame(ctx, x, j);
					}
				}
			}
		}
	}

	private void PassWeeds(ChunkGenContext ctx)
	{
		if (Main.halloween)
		{
			for (int x = 0; x < ctx.Geometry.Width; x++)
			{
				long globalX = ctx.ChunkStartX + x;
				if (x < 40 || x >= Main.maxTilesX - 40)
					continue;
				for (int j = 50; (double)j < Main.worldSurface; j++)
				{
					if (Main.tile[x, j].HasTile && Main.tile[x, j].TileType == TileID.Grass && ctx.HashRange(globalX * 10000 + j, 3900, 0, 15) == 0)
					{
						PlacePumpkin(x, j - 1);
						int num = ctx.HashRange(globalX * 10000 + j, 3901, 0, 5);
						for (int k = 0; k < num; k++)
						{
							GrowPumpkin(x, j - 1, 254);
						}
					}
				}
			}
		}
		for (int x2 = 0; x2 < ctx.Geometry.Width; x2++)
		{
			for (int m = 1; m < Main.maxTilesY; m++)
			{
				if (Main.tile[x2, m].TileType == TileID.Grass && Main.tile[x2, m].HasTile && !Main.tile[x2, m].IsActuated)
				{
					if (!Main.tile[x2, m - 1].HasTile)
					{
						WorldGenHelper.PlaceTile(ctx, x2, m - 1, 3, mute: true);
						Main.tile[x2, m - 1].CopyPaintAndCoating(Main.tile[x2, m]);
					}
				}
				else if (Main.tile[x2, m].TileType == TileID.CorruptGrass && Main.tile[x2, m].HasTile && !Main.tile[x2, m].IsActuated)
				{
					if (!Main.tile[x2, m - 1].HasTile)
					{
						WorldGenHelper.PlaceTile(ctx, x2, m - 1, 24, mute: true);
					}
				}
				else if (Main.tile[x2, m].TileType == TileID.CrimsonGrass && Main.tile[x2, m].HasTile && !Main.tile[x2, m].IsActuated)
				{
					if (!Main.tile[x2, m - 1].HasTile)
					{
						WorldGenHelper.PlaceTile(ctx, x2, m - 1, 201, mute: true);
					}
				}
				else if (Main.tile[x2, m].TileType == TileID.AshGrass && Main.tile[x2, m].HasTile && !Main.tile[x2, m].IsActuated && !Main.tile[x2, m - 1].HasTile)
				{
					WorldGenHelper.PlaceTile(ctx, x2, m - 1, 637, mute: true);
				}
			}
		}
	}

	private void PassGlowingMushroomsAndJunglePlants(ChunkGenContext ctx)
	{
		for (int x = 0; x < ctx.Geometry.Width; x++)
		{
			for (int j = 0; j < Main.maxTilesY; j++)
			{
				if (Main.tile[x, j].HasTile)
				{
					if (j >= (int)Main.worldSurface && Main.tile[x, j].TileType == TileID.MushroomGrass && !Main.tile[x, j - 1].HasTile)
					{
						WorldGenHelper.GrowTree(ctx, x, j);
						if (!Main.tile[x, j - 1].HasTile)
						{
							WorldGenHelper.GrowTree(ctx, x, j);
							if (!Main.tile[x, j - 1].HasTile)
							{
								WorldGenHelper.GrowTree(ctx, x, j);
								if (!Main.tile[x, j - 1].HasTile)
								{
									WorldGenHelper.PlaceTile(ctx, x, j - 1, 71, mute: true);
								}
							}
						}
					}
					if (Main.tile[x, j].TileType == TileID.JungleGrass && !Main.tile[x, j - 1].HasTile)
					{
						WorldGenHelper.PlaceTile(ctx, x, j - 1, 61, mute: true);
					}
				}
			}
		}
	}

	private void PassJunglePlants(ChunkGenContext ctx)
	{
		for (int i = 0; i < Main.maxTilesX * 100; i++)
		{
			int num = ctx.HashRange(i, 5350, 40, Main.maxTilesX / 2 - 40);
			if (GenVars.dungeonSide < 0)
			{
				num += Main.maxTilesX / 2;
			}
			int j;
			for (j = ctx.HashRange(i, 5351, 0, Main.maxTilesY - 300); !Main.tile[num, j].HasTile && j < Main.maxTilesY - 300; j++)
			{
			}
			if (Main.tile[num, j].HasTile && Main.tile[num, j].TileType == TileID.JungleGrass)
			{
				j--;
				PlaceJunglePlant(num, j, 233, ctx.HashRange(i, 5352, 0, 8), 0);
				if (Main.tile[num, j].TileType != TileID.PlantDetritus)
				{
					PlaceJunglePlant(num, j, 233, ctx.HashRange(i, 5353, 0, 12), 1);
				}
			}
		}
	}

	private void PassVines(ChunkGenContext ctx)
	{
		for (int x = 0; x < ctx.Geometry.Width; x++)
		{
			long globalX = ctx.ChunkStartX + x;
			if (x < 5 || x >= Main.maxTilesX - 5)
				continue;
			int num = 0;
			ushort num2 = 52;
			int num3 = (int)Main.worldSurface;
			if (remixWorldGen)
			{
				num3 = Main.maxTilesY - 200;
			}
			for (int j = 0; j < num3; j++)
			{
				if (num > 0 && !Main.tile[x, j].HasTile)
				{
					Tile t41 = Main.tile[x,  j];
					t41.HasTile = true;
					t41.TileType = num2;
					Main.tile[x, j].CopyPaintAndCoating(Main.tile[x, j - 1]);
					num--;
				}
				else
				{
					num = 0;
				}
				if (Main.tile[x, j].HasTile && !Main.tile[x, j].BottomSlope && (Main.tile[x, j].TileType == TileID.Grass || (Main.tile[x, j].TileType == TileID.LeafBlock && ctx.HashRange(globalX * 10000 + j, 4000, 0, 4) == 0)) && GrowMoreVines(x, j))
				{
					num2 = 52;
					if (Main.tile[x, j].WallType == WallID.Flower || Main.tile[x, j].WallType == WallID.FlowerUnsafe || Main.tile[x, j].WallType == WallID.Grass || Main.tile[x, j].WallType == WallID.GrassUnsafe)
					{
						num2 = 382;
					}
					else if (Main.tile[x, j + 1].WallType == WallID.Flower || Main.tile[x, j + 1].WallType == WallID.FlowerUnsafe || Main.tile[x, j + 1].WallType == WallID.Grass || Main.tile[x, j + 1].WallType == WallID.GrassUnsafe)
					{
						num2 = 382;
					}
					if (remixWorldGen && ctx.HashRange(globalX * 10000 + j, 4001, 0, 5) == 0)
					{
						num2 = 382;
					}
					if (ctx.HashRange(globalX * 10000 + j, 4002, 0, 5) < 3)
					{
						num = ctx.HashRange(globalX * 10000 + j, 4003, 1, 10);
					}
				}
			}
			num = 0;
			for (int k = 5; k < Main.maxTilesY - 5; k++)
			{
				if (num > 0 && !Main.tile[x, k].HasTile)
				{
					Tile t42 = Main.tile[x,  k];
					t42.HasTile = true;
					t42.TileType = TileID.JungleVines;
					num--;
				}
				else
				{
					num = 0;
				}
				if (Main.tile[x, k].HasTile && Main.tile[x, k].TileType == TileID.JungleGrass && !Main.tile[x, k].BottomSlope && GrowMoreVines(x, k))
				{
					if (notTheBees && k < Main.maxTilesY - 10 && Main.tile[x, k - 1].HasTile && !Main.tile[x, k - 1].BottomSlope && Main.tile[x + 1, k - 1].HasTile && !Main.tile[x + 1, k - 1].BottomSlope && (Main.tile[x, k - 1].TileType == TileID.JungleGrass || Main.tile[x, k - 1].TileType == TileID.BeeHive || Main.tile[x, k - 1].TileType == TileID.CrispyHoneyBlock))
					{
						bool flag = true;
						for (int l = x; l < x + 2; l++)
						{
							for (int m = k + 1; m < k + 3; m++)
							{
								if (Main.tile[l, m].HasTile && (!Main.tileCut[Main.tile[l, m].TileType] || Main.tile[l, m].TileType == TileID.BeeHive))
								{
									flag = false;
									break;
								}
								if (Main.tile[l, m].LiquidAmount > 0 || Main.wallHouse[Main.tile[l, m].WallType])
								{
									flag = false;
									break;
								}
							}
							if (!flag)
							{
								break;
							}
						}
						if (flag && CountNearBlocksTypes(x, k, ctx.HashRange(globalX * 10000 + k, 4004, 3, 10), 1, 444) > 0)
						{
							flag = false;
						}
						if (flag)
						{
							for (int n = x; n < x + 2; n++)
							{
								for (int num4 = k + 1; num4 < k + 3; num4++)
								{
									WorldGenHelper.KillTile(ctx, n, num4);
								}
							}
							for (int num5 = x; num5 < x + 2; num5++)
							{
								for (int num6 = k + 1; num6 < k + 3; num6++)
								{
									Tile t43 = Main.tile[num5,  num6];
									t43.HasTile = true;
									t43.TileType = TileID.BeeHive;
									t43.TileFrameX = (short)((num5 - x) * 18);
									t43.TileFrameY = (short)((num6 - k - 1) * 18);
								}
							}
							continue;
						}
					}
					else if (x < Main.maxTilesX - 1 && k < Main.maxTilesY - 2 && Main.tile[x + 1, k].HasTile && Main.tile[x + 1, k].TileType == TileID.JungleGrass && !Main.tile[x + 1, k].BottomSlope && ctx.HashRange(globalX * 10000 + k, 4005, 0, 40) == 0)
					{
						bool flag2 = true;
						for (int num7 = x; num7 < x + 2; num7++)
						{
							for (int num8 = k + 1; num8 < k + 3; num8++)
							{
								if (Main.tile[num7, num8].HasTile && (!Main.tileCut[Main.tile[num7, num8].TileType] || Main.tile[num7, num8].TileType == TileID.BeeHive))
								{
									flag2 = false;
									break;
								}
								if (Main.tile[num7, num8].LiquidAmount > 0 || Main.wallHouse[Main.tile[num7, num8].WallType])
								{
									flag2 = false;
									break;
								}
							}
							if (!flag2)
							{
								break;
							}
						}
						if (flag2 && CountNearBlocksTypes(x, k, 20, 1, 444) > 0)
						{
							flag2 = false;
						}
						if (flag2)
						{
							for (int num9 = x; num9 < x + 2; num9++)
							{
								for (int num10 = k + 1; num10 < k + 3; num10++)
								{
									WorldGenHelper.KillTile(ctx, num9, num10);
								}
							}
							for (int num11 = x; num11 < x + 2; num11++)
							{
								for (int num12 = k + 1; num12 < k + 3; num12++)
								{
									Tile t44 = Main.tile[num11,  num12];
									t44.HasTile = true;
									t44.TileType = TileID.BeeHive;
									t44.TileFrameX = (short)((num11 - x) * 18);
									t44.TileFrameY = (short)((num12 - k - 1) * 18);
								}
							}
							continue;
						}
					}
					if (ctx.HashRange(globalX * 10000 + k, 4006, 0, 5) < 3)
					{
						num = ctx.HashRange(globalX * 10000 + k, 4007, 1, 10);
					}
				}
			}
			num = 0;
			for (int num13 = 0; num13 < Main.maxTilesY; num13++)
			{
				if (num > 0 && !Main.tile[x, num13].HasTile)
				{
					Tile t45 = Main.tile[x,  num13];
					t45.HasTile = true;
					t45.TileType = TileID.MushroomVines;
					num--;
				}
				else
				{
					num = 0;
				}
				if (Main.tile[x, num13].HasTile && Main.tile[x, num13].TileType == TileID.MushroomGrass && ctx.HashRange(globalX * 10000 + num13, 4008, 0, 5) == 0 && !Main.tile[x, num13].BottomSlope && GrowMoreVines(x, num13) && ctx.HashRange(globalX * 10000 + num13, 4009, 0, 5) < 3)
				{
					num = ctx.HashRange(globalX * 10000 + num13, 4010, 1, 10);
				}
			}
			num = 0;
			for (int num14 = 0; num14 < Main.maxTilesY; num14++)
			{
				if (num > 0 && !Main.tile[x, num14].HasTile)
				{
					Tile t46 = Main.tile[x,  num14];
					t46.HasTile = true;
					t46.TileType = TileID.CorruptVines;
					num--;
				}
				else
				{
					num = 0;
				}
				if (Main.tile[x, num14].HasTile && !Main.tile[x, num14].BottomSlope && Main.tile[x, num14].TileType == TileID.CorruptGrass && GrowMoreVines(x, num14) && ctx.HashRange(globalX * 10000 + num14, 4011, 0, 5) < 3)
				{
					num = ctx.HashRange(globalX * 10000 + num14, 4012, 1, 10);
				}
			}
			num = 0;
			for (int num15 = 0; num15 < Main.maxTilesY; num15++)
			{
				if (num > 0 && !Main.tile[x, num15].HasTile)
				{
					Tile t47 = Main.tile[x,  num15];
					t47.HasTile = true;
					t47.TileType = TileID.CrimsonVines;
					num--;
				}
				else
				{
					num = 0;
				}
				if (Main.tile[x, num15].HasTile && !Main.tile[x, num15].BottomSlope && Main.tile[x, num15].TileType == TileID.CrimsonGrass && GrowMoreVines(x, num15) && ctx.HashRange(globalX * 10000 + num15, 4013, 0, 5) < 3)
				{
					num = ctx.HashRange(globalX * 10000 + num15, 4014, 1, 10);
				}
			}
			num = 0;
			for (int num16 = 0; num16 < Main.maxTilesY; num16++)
			{
				if (num > 0 && !Main.tile[x, num16].HasTile)
				{
					Tile t48 = Main.tile[x,  num16];
					t48.HasTile = true;
					t48.TileType = TileID.AshVines;
					num--;
				}
				else
				{
					num = 0;
				}
				if (Main.tile[x, num16].HasTile && !Main.tile[x, num16].BottomSlope && Main.tile[x, num16].TileType == TileID.AshGrass && GrowMoreVines(x, num16) && ctx.HashRange(globalX * 10000 + num16, 4015, 0, 5) < 3)
				{
					num = ctx.HashRange(globalX * 10000 + num16, 4016, 1, 10);
				}
			}
		}
	}

	private void PassFlowers(ChunkGenContext ctx)
	{
		int num = (int)((double)Main.maxTilesX * 0.004);
		if (remixWorldGen)
		{
			num *= 6;
		}
		for (int i = 0; i < num; i++)
		{
			int num2 = ctx.HashRange(i, 5360, 100, Main.maxTilesX - 100);
			int num3 = ctx.HashRange(i, 5361, 15, 30);
			int num4 = ctx.HashRange(i, 5362, 15, 30);
			if (remixWorldGen)
			{
				num3 = ctx.HashRange(i, 5363, 15, 45);
				num4 = ctx.HashRange(i, 5364, 15, 45);
				int num5 = ctx.HashRange(i, 5365, (int)Main.rockLayer, Main.maxTilesY - 350);
				if (GenVars.logX >= 0)
				{
					num2 = GenVars.logX;
					num5 = GenVars.logY;
					GenVars.logX = -1;
				}
				int num6 = ctx.HashRange(i, 5366, 0, 8) * 3 + 21; // NextFromList(21,24,27,30,33,36,39,42)
				for (int j = num2 - num3; j < num2 + num3; j++)
				{
					for (int k = num5 - num4; k < num5 + num4; k++)
					{
						if (Main.tile[j, k].TileType != TileID.FallenLog && !Main.tileSolid[Main.tile[j, k].TileType])
						{
							if (Main.tile[j, k].TileType == TileID.Plants)
							{
								Main.tile[j, k].TileFrameX = (short)((num6 + ctx.HashRange(j * 1000 + k, 5367, 0, 3)) * 18);
								if (ctx.HashRange(j * 1000 + k, 5368, 0, 3) != 0)
								{
									Main.tile[j, k].TileType = TileID.Plants2;
								}
							}
							else if (Main.tile[j, k + 1].WallType == WallID.None && (Main.tile[j, k + 1].TileType == TileID.Grass || ((Main.tile[j, k + 1].TileType == TileID.ClayBlock || Main.tile[j, k + 1].TileType == TileID.Stone || TileID.Sets.Ore[Main.tile[j, k + 1].TileType]) && !Main.tile[j, k].HasTile)) && (!Main.tile[j, k].HasTile || Main.tile[j, k].TileType == TileID.SmallPiles || Main.tile[j, k].TileType == TileID.LargePiles || Main.tile[j, k].TileType == TileID.LargePiles2 || (Main.tile[j, k].TileType == TileID.Trees && (double)j < (double)Main.maxTilesX * 0.48) || (double)j > (double)Main.maxTilesX * 0.52))
							{
								if (Main.tile[j, k + 1].TileType == TileID.ClayBlock || Main.tile[j, k + 1].TileType == TileID.Stone || TileID.Sets.Ore[Main.tile[j, k + 1].TileType])
								{
									Main.tile[j, k + 1].TileType = TileID.Grass;
									if (Main.tile[j, k + 2].TileType == TileID.ClayBlock || Main.tile[j, k + 2].TileType == TileID.Stone || TileID.Sets.Ore[Main.tile[j, k + 2].TileType])
									{
										Main.tile[j, k + 2].TileType = TileID.Grass;
									}
								}
								WorldGenHelper.KillTile(ctx, j, k);
								if (ctx.HashRange(j * 1000 + k, 5369, 0, 2) == 0)
								{
									Tile t49 = Main.tile[j,  k + 1];
									t49.Slope = (SlopeType)0;
									t49.IsHalfBlock = false;
								}
								WorldGenHelper.PlaceTile(ctx, j, k, 3);
								if (Main.tile[j, k].HasTile && Main.tile[j, k].TileType == TileID.Plants)
								{
									Main.tile[j, k].TileFrameX = (short)((num6 + ctx.HashRange(j * 1000 + k, 5370, 0, 3)) * 18);
									if (ctx.HashRange(j * 1000 + k, 5371, 0, 3) != 0)
									{
										Main.tile[j, k].TileType = TileID.Plants2;
									}
								}
								if (Main.tile[j, k + 2].TileType == TileID.ClayBlock || Main.tile[j, k + 2].TileType == TileID.Stone || TileID.Sets.Ore[Main.tile[j, k + 2].TileType])
								{
									Main.tile[j, k + 2].TileType = TileID.Dirt;
								}
							}
						}
					}
				}
			}
			else
			{
				for (int l = num4; (double)l < Main.worldSurface - (double)num4 - 1.0; l++)
				{
					if (Main.tile[num2, l].HasTile)
					{
						if (GenVars.logX >= 0)
						{
							num2 = GenVars.logX;
							l = GenVars.logY;
							GenVars.logX = -1;
						}
						int num7 = ctx.HashRange(i * 100 + l, 5372, 0, 8) * 3 + 21; // NextFromList(21,24,27,30,33,36,39,42)
						for (int m = num2 - num3; m < num2 + num3; m++)
						{
							for (int n = l - num4; n < l + num4; n++)
							{
								if (Main.tile[m, n].TileType != TileID.FallenLog && !Main.tileSolid[Main.tile[m, n].TileType])
								{
									if (Main.tile[m, n].TileType == TileID.Plants)
									{
										Main.tile[m, n].TileFrameX = (short)((num7 + ctx.HashRange(m * 1000 + n, 5373, 0, 3)) * 18);
										if (ctx.HashRange(m * 1000 + n, 5374, 0, 3) != 0)
										{
											Main.tile[m, n].TileType = TileID.Plants2;
										}
									}
									else if (Main.tile[m, n + 1].WallType == WallID.None && (Main.tile[m, n + 1].TileType == TileID.Grass || ((Main.tile[m, n + 1].TileType == TileID.ClayBlock || Main.tile[m, n + 1].TileType == TileID.Stone || TileID.Sets.Ore[Main.tile[m, n + 1].TileType]) && !Main.tile[m, n].HasTile)) && (!Main.tile[m, n].HasTile || Main.tile[m, n].TileType == TileID.SmallPiles || Main.tile[m, n].TileType == TileID.LargePiles || Main.tile[m, n].TileType == TileID.LargePiles2 || (Main.tile[m, n].TileType == TileID.Trees && (double)m < (double)Main.maxTilesX * 0.48) || (double)m > (double)Main.maxTilesX * 0.52))
									{
										if (Main.tile[m, n + 1].TileType == TileID.ClayBlock || Main.tile[m, n + 1].TileType == TileID.Stone || TileID.Sets.Ore[Main.tile[m, n + 1].TileType])
										{
											Main.tile[m, n + 1].TileType = TileID.Grass;
											if (Main.tile[m, n + 2].TileType == TileID.ClayBlock || Main.tile[m, n + 2].TileType == TileID.Stone || TileID.Sets.Ore[Main.tile[m, n + 2].TileType])
											{
												Main.tile[m, n + 2].TileType = TileID.Grass;
											}
										}
										WorldGenHelper.KillTile(ctx, m, n);
										if (ctx.HashRange(m * 1000 + n, 5375, 0, 2) == 0)
										{
											Tile t50 = Main.tile[m,  n + 1];
											t50.Slope = (SlopeType)0;
											t50.IsHalfBlock = false;
										}
										WorldGenHelper.PlaceTile(ctx, m, n, 3);
										if (Main.tile[m, n].HasTile && Main.tile[m, n].TileType == TileID.Plants)
										{
											Main.tile[m, n].TileFrameX = (short)((num7 + ctx.HashRange(m * 1000 + n, 5376, 0, 3)) * 18);
											if (ctx.HashRange(m * 1000 + n, 5377, 0, 3) != 0)
											{
												Main.tile[m, n].TileType = TileID.Plants2;
											}
										}
										if (Main.tile[m, n + 2].TileType == TileID.ClayBlock || Main.tile[m, n + 2].TileType == TileID.Stone || TileID.Sets.Ore[Main.tile[m, n + 2].TileType])
										{
											Main.tile[m, n + 2].TileType = TileID.Dirt;
										}
									}
								}
							}
						}
						break;
					}
				}
			}
		}
	}

	private void PassMushrooms(ChunkGenContext ctx)
	{
		int num = (int)((double)Main.maxTilesX * 0.002);
		if (remixWorldGen)
		{
			num *= 9;
		}
		for (int i = 0; i < num; i++)
		{
			int num2 = ctx.HashRange(i, 5380, 20, Main.maxTilesX - 20);
			int num3 = ctx.HashRange(i, 5381, 4, 10);
			int num4 = ctx.HashRange(i, 5382, 15, 30);
			if (remixWorldGen)
			{
				num3 = ctx.HashRange(i, 5383, 8, 17);
				num4 = ctx.HashRange(i, 5384, 8, 17);
				int num5 = ctx.HashRange(i, 5385, (int)Main.rockLayer, Main.maxTilesY - 350);
				if (Main.tile[num2, num5].HasTile)
				{
					for (int j = num2 - num3; j < num2 + num3; j++)
					{
						for (int k = num5 - num4; k < num5 + num4; k++)
						{
							if (j < 10)
							{
								break;
							}
							if (k < 0)
							{
								break;
							}
							if (j > Main.maxTilesX - 10)
							{
								break;
							}
							if (k > Main.maxTilesY - 10)
							{
								break;
							}
							if (Main.tile[j, k].TileType == TileID.Plants || Main.tile[j, k].TileType == TileID.CorruptPlants)
							{
								Main.tile[j, k].TileFrameX = 144;
							}
							else if (Main.tile[j, k].TileType == TileID.CrimsonPlants)
							{
								Main.tile[j, k].TileFrameX = 270;
							}
						}
					}
				}
			}
			else
			{
				for (int l = 1; (double)l < Main.worldSurface - 1.0; l++)
				{
					if (Main.tile[num2, l].HasTile)
					{
						for (int m = num2 - num3; m < num2 + num3; m++)
						{
							for (int n = l - num4; n < l + num4; n++)
							{
								if (m < 10)
								{
									break;
								}
								if (n < 0)
								{
									break;
								}
								if (m > Main.maxTilesX - 10)
								{
									break;
								}
								if (n > Main.maxTilesY - 10)
								{
									break;
								}
								if (Main.tile[m, n].TileType == TileID.Plants || Main.tile[m, n].TileType == TileID.CorruptPlants)
								{
									Main.tile[m, n].TileFrameX = 144;
								}
								else if (Main.tile[m, n].TileType == TileID.CrimsonPlants)
								{
									Main.tile[m, n].TileFrameX = 270;
								}
							}
						}
						break;
					}
				}
			}
		}
	}

	private void PassGemsInIceBiome(ChunkGenContext ctx)
	{
		for (int i = 0; (double)i < (double)Main.maxTilesX * 0.25; i++)
		{
			int num = ((!remixWorldGen) ? ctx.HashRange(i, 5390, (int)(Main.worldSurface + Main.rockLayer) / 2, GenVars.lavaLine) : ctx.HashRange(i, 5390, (int)Main.worldSurface, Main.maxTilesY - 300));
			int num2 = ctx.HashRange(i, 5391, GenVars.snowMinX[num], GenVars.snowMaxX[num]);
			if (Main.tile[num2, num].HasTile && (Main.tile[num2, num].TileType == TileID.SnowBlock || Main.tile[num2, num].TileType == TileID.IceBlock || Main.tile[num2, num].TileType == TileID.BreakableIce || Main.tile[num2, num].TileType == TileID.Slush))
			{
				int num3 = ctx.HashRange(i, 5392, 1, 4);
				int num4 = ctx.HashRange(i, 5393, 1, 4);
				int num5 = ctx.HashRange(i, 5394, 1, 4);
				int num6 = ctx.HashRange(i, 5395, 1, 4);
				int num7 = ctx.HashRange(i, 5396, 0, 12);
				int num8 = 0;
				num8 = ((num7 >= 3) ? ((num7 < 6) ? 1 : ((num7 < 8) ? 2 : ((num7 < 10) ? 3 : ((num7 >= 11) ? 5 : 4)))) : 0);
				for (int j = num2 - num3; j < num2 + num4; j++)
				{
					for (int k = num - num5; k < num + num6; k++)
					{
						if (!Main.tile[j, k].HasTile)
						{
							WorldGenHelper.PlaceTile(ctx, j, k, 178, mute: true, forced: false, -1, num8);
						}
					}
				}
			}
		}
	}

	private void PassRandomGems(ChunkGenContext ctx)
	{
		for (int i = 0; i < ctx.Geometry.Width; i++)
		{
			int num = ctx.HashRange(i, 5400, 20, Main.maxTilesX - 20);
			int num2 = ctx.HashRange(i, 5401, (int)Main.rockLayer, Main.maxTilesY - 300);
			if (!Main.tile[num, num2].HasTile && Main.tile[num, num2].LiquidType != LiquidID.Lava && !Main.wallDungeon[Main.tile[num, num2].WallType] && Main.tile[num, num2].WallType != WallID.Planked)
			{
				int num3 = ctx.HashRange(i, 5402, 0, 12);
				int num4 = 0;
				num4 = ((num3 >= 3) ? ((num3 < 6) ? 1 : ((num3 < 8) ? 2 : ((num3 < 10) ? 3 : ((num3 >= 11) ? 5 : 4)))) : 0);
				WorldGenHelper.PlaceTile(ctx, num, num2, 178, mute: true, forced: false, -1, num4);
			}
		}
		for (int j = 0; j < ctx.Geometry.Width; j++)
		{
			int num5 = ctx.HashRange(j, 5403, 20, Main.maxTilesX - 20);
			int num6 = ctx.HashRange(j, 5404, (int)Main.worldSurface, Main.maxTilesY - 300);
			if (!Main.tile[num5, num6].HasTile && Main.tile[num5, num6].LiquidType != LiquidID.Lava && (Main.tile[num5, num6].WallType == WallID.HardenedSand || Main.tile[num5, num6].WallType == WallID.Sandstone))
			{
				int num7 = ctx.HashRange(j, 5405, 1, 4);
				int num8 = ctx.HashRange(j, 5406, 1, 4);
				int num9 = ctx.HashRange(j, 5407, 1, 4);
				int num10 = ctx.HashRange(j, 5408, 1, 4);
				for (int k = num5 - num7; k < num5 + num8; k++)
				{
					for (int l = num6 - num9; l < num6 + num10; l++)
					{
						if (!Main.tile[k, l].HasTile)
						{
							WorldGenHelper.PlaceTile(ctx, k, l, 178, mute: true, forced: false, -1, 6);
						}
					}
				}
			}
		}
	}

	private void PassMossGrass(ChunkGenContext ctx)
	{
		for (int x = 0; x < ctx.Geometry.Width; x++)
		{
			if (x < 5 || x >= Main.maxTilesX - 5)
				continue;
			for (int j = 5; j < Main.maxTilesY - 5; j++)
			{
				if (Main.tile[x, j].HasTile && Main.tileMoss[Main.tile[x, j].TileType])
				{
					for (int k = 0; k < 4; k++)
					{
						int num = x;
						int num2 = j;
						if (k == 0)
						{
							num--;
						}
						if (k == 1)
						{
							num++;
						}
						if (k == 2)
						{
							num2--;
						}
						if (k == 3)
						{
							num2++;
						}
						if (!Main.tile[num, num2].HasTile)
						{
							WorldGenHelper.PlaceTile(ctx, num, num2, 184, mute: true);
						}
					}
				}
			}
		}
	}

	private void PassMudsWallsInJungle(ChunkGenContext ctx)
	{
		// 无限世界：jungleMinX/jungleMaxX 由群系系统确定，此处直接使用
		// 逐 chunk 扫描，只处理 chunk 范围内与 jungle 范围重叠的部分
		long jungleLeft = GenVars.jungleMinX;
		long jungleRight = GenVars.jungleMaxX;
		long chunkLeft = ctx.ChunkStartX;
		long chunkRight = ctx.ChunkStartX + ctx.Geometry.Width;

		// 计算 chunk 内与 jungle 重叠的范围
		long overlapLeft = Math.Max(jungleLeft, chunkLeft);
		long overlapRight = Math.Min(jungleRight, chunkRight);

		if (overlapLeft >= overlapRight)
			return; // 此 chunk 不在 jungle 范围内

		for (long globalX = overlapLeft; globalX < overlapRight; globalX++)
		{
			int x = (int)(globalX - ctx.ChunkStartX);
			for (int m = 0; (double)m < Main.worldSurface + 20.0; m++)
			{
				if (((globalX >= jungleLeft + 2 && globalX <= jungleRight - 2) || ctx.HashRange(globalX * 10000 + m, 4100, 0, 2) != 0) && ((globalX >= jungleLeft + 3 && globalX <= jungleRight - 3) || ctx.HashRange(globalX * 10000 + m, 4101, 0, 3) != 0) && (Main.tile[x, m].WallType == WallID.DirtUnsafe || Main.tile[x, m].WallType == WallID.Cave6Unsafe))
				{
					Main.tile[x, m].WallType = WallID.MudUnsafe;
				}
			}
		}
	}

	private void PassLarva(ChunkGenContext ctx)
	{
		Main.tileSolid[229] = true;
		for (int i = 0; i < GenVars.numLarva; i++)
		{
			int num = GenVars.larvaX[i];
			int num2 = GenVars.larvaY[i];
			for (int j = num - 1; j <= num + 1; j++)
			{
				for (int k = num2 - 2; k <= num2 + 1; k++)
				{
					if (k != num2 + 1)
					{
						Tile t51 = Main.tile[j,  k];
						t51.HasTile = false;
					}
					else
					{
						Tile t52 = Main.tile[j,  k];
						t52.HasTile = true;
						t52.TileType = TileID.Hive;
						t52.Slope = (SlopeType)0;
						t52.IsHalfBlock = false;
					}
				}
			}
			WorldGenHelper.PlaceTile(ctx, num, num2, 231, mute: true);
		}
		Main.tileSolid[232] = true;
		Main.tileSolid[162] = true;
	}

	private void PassSettleLiquidsAgain(ChunkGenContext ctx)
	{
		if (getGoodWorldGen)
		{
			Main.tileSolid[56] = true;
		}
		if (notTheBees)
		{
			WorldGenHelper.NotTheBees(ctx);
		}
		Liquid.worldGenTilesIgnoreWater(ignoreSolids: true);
		WorldGenHelper.QuickWater(ctx, 3);
		WaterCheck();
		int num = 0;
		Liquid.quickSettle = true;
		int num2 = 10;
		while (num < num2)
		{
			int num3 = Liquid.numLiquid + LiquidBuffer.numLiquidBuffer;
			num++;
			double num4 = 0.0;
			int num5 = num3 * 5;
			while (Liquid.numLiquid > 0)
			{
				num5--;
				if (num5 < 0)
				{
					break;
				}
				double num6 = (double)(num3 - (Liquid.numLiquid + LiquidBuffer.numLiquidBuffer)) / (double)num3;
				if (Liquid.numLiquid + LiquidBuffer.numLiquidBuffer > num3)
				{
					num3 = Liquid.numLiquid + LiquidBuffer.numLiquidBuffer;
				}
				if (num6 > num4)
				{
					num4 = num6;
				}
				else
				{
					num6 = num4;
				}
				if (num == 1)
				{
				}
				Liquid.UpdateLiquid();
			}
			WaterCheck();
		}
		Liquid.quickSettle = false;
		Liquid.worldGenTilesIgnoreWater(ignoreSolids: false);
		Main.tileSolid[484] = false;
	}

	private void PassCactusPalmTreesAndCoral(ChunkGenContext ctx)
	{
		// 移植自原版 "Cactus, Palm Trees, & Coral" pass (WorldGen.cs:15934)
		int num = 8;
		if (remixWorldGen)
		{
			num = 2;
		}
		int num2 = 400;
		int num3 = ctx.HashRange(0, 5410, 3, 13);
		int num4 = ctx.HashRange(0, 5411, 3, 13);
		ctx.HashRange(0, 5412, 2, 6);
		ctx.HashRange(0, 5413, 2, 6);
		int num5 = 380;
		for (int i = 0; i < GenVars.numOasis; i++)
		{
			int num6 = (int)((double)GenVars.oasisWidth[i] * 1.5);
			for (int j = GenVars.oasisPosition[i].X - num6; j <= GenVars.oasisPosition[i].X + num6; j++)
			{
				for (int k = GenVars.oasisPosition[i].Y - GenVars.oasisHeight; k <= GenVars.oasisPosition[i].Y + GenVars.oasisHeight; k++)
				{
					double num7 = 1.0;
					int num8 = 8;
					for (int l = j - num8; l <= j + num8; l++)
					{
						for (int m = k - num8; m <= k + num8; m++)
						{
							if (WorldGenHelper.InWorld(ctx, l, m) && Main.tile[l, m] != null && Main.tile[l, m].HasTile && Main.tile[l, m].TileType == TileID.PalmTree)
							{
								num7 = 0.13;
							}
						}
					}
					if (ctx.HashRange(j * 1000 + k, 5414, 0, 1000) / 1000.0 < num7)
					{
						WorldGenHelper.GrowPalmTree(ctx, j, k);
					}
					if (WorldGenHelper.PlantSeaOat(ctx, j, k))
					{
						if (ctx.HashRange(j * 1000 + k, 5415, 0, 2) == 0)
						{
							WorldGenHelper.GrowSeaOat(ctx, j, k);
						}
						if (ctx.HashRange(j * 1000 + k, 5416, 0, 2) == 0)
						{
							WorldGenHelper.GrowSeaOat(ctx, j, k);
						}
					}
					WorldGenHelper.PlaceOasisPlant(ctx, j, k, 530);
				}
			}
		}
		for (int n = 0; n < 3; n++)
		{
			int num9;
			int num10;
			bool flag;
			int maxValue;
			switch (n)
			{
			default:
				num9 = 5;
				num10 = num5;
				flag = false;
				maxValue = num3;
				break;
			case 1:
				num9 = num2;
				num10 = Main.maxTilesX - num2;
				flag = true;
				maxValue = num;
				break;
			case 2:
				num9 = Main.maxTilesX - num5;
				num10 = Main.maxTilesX - 5;
				flag = false;
				maxValue = num4;
				break;
			}
			double num11 = Main.worldSurface - 1.0;
			if (remixWorldGen)
			{
				num11 = Main.maxTilesY - 50;
			}
			for (int num12 = num9; num12 < num10; num12++)
			{
				if (ctx.HashRange(num12, 5420, 0, maxValue) == 0)
				{
					for (int num13 = 0; (double)num13 < num11; num13++)
					{
						Tile tile = Main.tile[num12, num13];
						if (tile.HasTile && (tile.TileType == TileID.Sand || tile.TileType == TileID.Ebonsand || tile.TileType == TileID.Crimsand))
						{
							Tile tile2 = Main.tile[num12, num13 - 1];
							if (!tile2.HasTile && tile2.WallType == WallID.None)
							{
								if (flag)
								{
									if (remixWorldGen)
									{
										if ((double)num13 > Main.worldSurface)
										{
											if (WorldGenHelper.SolidTile(ctx, num12, num13) && Main.tile[num12, num13 + 1].TileType == TileID.Sand && Main.tile[num12, num13 + 2].TileType == TileID.Sand)
											{
												int maxValue2 = 3;
												WorldGenHelper.GrowPalmTree(ctx, num12, num13);
												if (!Main.tile[num12, num13 - 1].HasTile && ctx.HashRange(num12 * 100 + num13, 5421, 0, maxValue2) == 0)
												{
													WorldGenHelper.PlantCactus(ctx, num12, num13);
												}
											}
										}
										else
										{
											int num14 = 0;
											for (int num15 = num12 - WorldGen.cactusWaterWidth; num15 < num12 + WorldGen.cactusWaterWidth; num15++)
											{
												for (int num16 = num13 - WorldGen.cactusWaterHeight; num16 < num13 + WorldGen.cactusWaterHeight; num16++)
												{
													num14 += Main.tile[num15, num16].LiquidAmount;
												}
											}
											if (num14 / 255 > WorldGen.cactusWaterLimit)
											{
												int maxValue3 = 4;
												if (ctx.HashRange(num12 * 100 + num13, 5422, 0, maxValue3) == 0)
												{
													WorldGenHelper.GrowPalmTree(ctx, num12, num13);
												}
											}
											else
											{
												WorldGenHelper.PlantCactus(ctx, num12, num13);
											}
										}
									}
									else
									{
										int num17 = 0;
										for (int num18 = num12 - WorldGen.cactusWaterWidth; num18 < num12 + WorldGen.cactusWaterWidth; num18++)
										{
											for (int num19 = num13 - WorldGen.cactusWaterHeight; num19 < num13 + WorldGen.cactusWaterHeight; num19++)
											{
												num17 += Main.tile[num18, num19].LiquidAmount;
											}
										}
										if (num17 / 255 > WorldGen.cactusWaterLimit)
										{
											int maxValue4 = 4;
											if (ctx.HashRange(num12 * 100 + num13, 5423, 0, maxValue4) == 0)
											{
												WorldGenHelper.GrowPalmTree(ctx, num12, num13);
											}
										}
										else
										{
											WorldGenHelper.PlantCactus(ctx, num12, num13);
										}
									}
								}
								else
								{
									if (Main.tile[num12, num13 - 2].LiquidAmount == byte.MaxValue && Main.tile[num12, num13 - 3].LiquidAmount == byte.MaxValue && Main.tile[num12, num13 - 4].LiquidAmount == byte.MaxValue)
									{
										if (ctx.HashRange(num12 * 100 + num13, 5424, 0, 2) == 0)
										{
											WorldGenHelper.PlaceTile(ctx, num12, num13 - 1, 81, mute: true);
										}
										else
										{
											WorldGenHelper.PlaceTile(ctx, num12, num13 - 1, 324, mute: true, forced: false, -1, WorldGenHelper.RollRandomSeaShellStyle(ctx, (long)num12 * 10000 + num13));
										}
										break;
									}
									if (Main.tile[num12, num13 - 2].LiquidAmount == 0 && (double)num13 < Main.worldSurface)
									{
										WorldGenHelper.PlaceTile(ctx, num12, num13 - 1, 324, mute: true, forced: false, -1, WorldGenHelper.RollRandomSeaShellStyle(ctx, (long)num12 * 10000 + num13 + 1));
										break;
									}
								}
							}
						}
					}
				}
				else
				{
					for (int num20 = 0; (double)num20 < num11; num20++)
					{
						if (WorldGenHelper.PlantSeaOat(ctx, num12, num20))
						{
							if (ctx.HashRange(num12 * 100 + num20, 5425, 0, 2) == 0)
							{
								WorldGenHelper.GrowSeaOat(ctx, num12, num20);
							}
							if (ctx.HashRange(num12 * 100 + num20, 5426, 0, 2) == 0)
							{
								WorldGenHelper.GrowSeaOat(ctx, num12, num20);
							}
						}
						WorldGenHelper.PlaceOasisPlant(ctx, num12, num20, 530);
					}
				}
			}
		}
	}

	private void PassTileCleanup(ChunkGenContext ctx)
	{
		for (int x = 0; x < ctx.Geometry.Width; x++)
		{
			long globalX = ctx.ChunkStartX + x;
			if (x < 40 || x >= Main.maxTilesX - 40)
				continue;
			for (int j = 40; j < Main.maxTilesY - 40; j++)
			{
				if (Main.tile[x, j].HasTile && Main.tile[x, j].TopSlope && ((Main.tile[x, j].LeftSlope && Main.tile[x + 1, j].IsHalfBlock) || (Main.tile[x, j].RightSlope && Main.tile[x - 1, j].IsHalfBlock)))
				{
					Tile t53 = Main.tile[x,  j];
					t53.Slope = (SlopeType)0;
					t53.IsHalfBlock = true;
				}
				if (Main.tile[x, j].HasTile && Main.tile[x, j].LiquidAmount > 0 && TileID.Sets.SlowlyDiesInWater[Main.tile[x, j].TileType])
				{
					WorldGenHelper.KillTile(ctx, x, j);
				}
				if (!Main.tile[x, j].HasTile && Main.tile[x, j].LiquidAmount == 0 && ctx.HashRange(globalX * 10000 + j, 4300, 0, 3) != 0 && WorldGenHelper.SolidTile(ctx, x, j - 1))
				{
					int num = ctx.HashRange(globalX * 10000 + j, 4301, 15, 21);
					for (int num2 = j - 2; num2 >= j - num; num2--)
					{
						if (Main.tile[x, num2].LiquidAmount >= 128 && Main.tile[x, num2].LiquidType != LiquidID.Shimmer)
						{
							int num3 = 373;
							Tile t54 = Main.tile[x, num2];
							if (t54.LiquidType == LiquidID.Lava)
							{
								num3 = 374;
							}
							else if (t54.LiquidType == LiquidID.Honey)
							{
								num3 = 375;
							}
							int maxValue = j - num2;
							if (ctx.HashRange(globalX * 10000 + num2, 4302, 0, maxValue) <= 1)
							{
								if (Main.tile[x, j].WallType == WallID.HiveUnsafe)
								{
									num3 = 375;
								}
								Main.tile[x, j].TileType = (ushort)num3;
								Main.tile[x, j].TileFrameX = 0;
								Main.tile[x, j].TileFrameY = 0;
								Tile t56 = Main.tile[x,  j];
								t56.HasTile = true;
								break;
							}
						}
					}
					if (!Main.tile[x, j].HasTile)
					{
						num = ctx.HashRange(globalX * 10000 + j, 4303, 3, 11);
						for (int k = j + 1; k <= j + num; k++)
						{
							if (Main.tile[x, k].LiquidAmount >= 200 && Main.tile[x, k].LiquidType != LiquidID.Shimmer)
							{
								int num4 = 373;
								Tile t57 = Main.tile[x, k];
								if (t57.LiquidType == LiquidID.Lava)
								{
									num4 = 374;
								}
								else if (t57.LiquidType == LiquidID.Honey)
								{
									num4 = 375;
								}
								int num5 = k - j;
								if (ctx.HashRange(globalX * 10000 + k, 4304, 0, num5 * 3) <= 1)
								{
									Main.tile[x, j].TileType = (ushort)num4;
									Main.tile[x, j].TileFrameX = 0;
									Main.tile[x, j].TileFrameY = 0;
									Tile t59 = Main.tile[x,  j];
									t59.HasTile = true;
									break;
								}
							}
						}
					}
					if (!Main.tile[x, j].HasTile && ctx.HashRange(globalX * 10000 + j, 4305, 0, 4) == 0)
					{
						Tile tile = Main.tile[x, j - 1];
						if (TileID.Sets.Conversion.Sandstone[tile.TileType] || TileID.Sets.Conversion.HardenedSand[tile.TileType])
						{
							Main.tile[x, j].TileType = TileID.SandDrip;
							Main.tile[x, j].TileFrameX = 0;
							Main.tile[x, j].TileFrameY = 0;
							Tile t60 = Main.tile[x,  j];
							t60.HasTile = true;
						}
					}
				}
				if (Main.tile[x, j].TileType == TileID.Traps)
				{
					int num6 = Main.tile[x, j].TileFrameY / 18;
					if (num6 <= 2 || num6 == 5)
					{
						int num7 = -1;
						if (Main.tile[x, j].TileFrameX >= 18)
						{
							num7 = 1;
						}
						if (Main.tile[x + num7, j].IsHalfBlock || Main.tile[x + num7, j].Slope != 0)
						{
							Tile t61 = Main.tile[x + num7,  j];
							t61.HasTile = false;
						}
					}
				}
				else if (Main.tile[x, j].TileType == TileID.BreakableIce && Main.tile[x, j + 1].LiquidAmount == 0 && CanKillTile(x, j))
				{
					Tile t62 = Main.tile[x,  j];
					t62.HasTile = false;
				}
				if (Main.tile[x, j].WallType == WallID.HellstoneBrickUnsafe || Main.tile[x, j].WallType == WallID.ObsidianBrickUnsafe)
				{
					Main.tile[x, j].LiquidAmount = 0;
				}
				if (Main.tile[x, j].TileType == TileID.ShadowOrbs)
				{
					int num8 = Main.tile[x, j].TileFrameX / 18;
					int num9 = 0;
					int num10 = x;
					num9 += num8 / 2;
					num9 = (((!drunkWorldGen) ? crimson : (Main.tile[x, j].WallType == WallID.CrimstoneUnsafe)) ? 1 : 0);
					num8 %= 2;
					num10 -= num8;
					int num11 = Main.tile[x, j].TileFrameY / 18;
					int num12 = 0;
					int num13 = j;
					num12 += num11 / 2;
					num11 %= 2;
					num13 -= num11;
					for (int l = 0; l < 2; l++)
					{
						for (int m = 0; m < 2; m++)
						{
							int sx = num10 + l;
							int sy = num13 + m;
							Tile t63 = Main.tile[sx,  sy];
							t63.HasTile = true;
							t63.Slope = (SlopeType)0;
							t63.IsHalfBlock = false;
							t63.TileType = TileID.ShadowOrbs;
							t63.TileFrameX = (short)(l * 18 + 36 * num9);
							t63.TileFrameY = (short)(m * 18 + 36 * num12);
						}
					}
				}
				if (Main.tile[x, j].TileType == TileID.Heart)
				{
					int num14 = Main.tile[x, j].TileFrameX / 18;
					int num15 = 0;
					int num16 = x;
					num15 += num14 / 2;
					num14 %= 2;
					num16 -= num14;
					int num17 = Main.tile[x, j].TileFrameY / 18;
					int num18 = 0;
					int num19 = j;
					num18 += num17 / 2;
					num17 %= 2;
					num19 -= num17;
					for (int n = 0; n < 2; n++)
					{
						for (int num20 = 0; num20 < 2; num20++)
						{
							int hx = num16 + n;
							int hy = num19 + num20;
							Tile t64 = Main.tile[hx,  hy];
							t64.HasTile = true;
							t64.Slope = (SlopeType)0;
							t64.IsHalfBlock = false;
							t64.TileType = TileID.Heart;
							t64.TileFrameX = (short)(n * 18 + 36 * num15);
							t64.TileFrameY = (short)(num20 * 18 + 36 * num18);
						}
						if (!Main.tile[num16 + n, j + 2].HasTile)
						{
							Tile t65 = Main.tile[num16 + n,  j + 2];
							t65.HasTile = true;
							if (!Main.tileSolid[Main.tile[num16 + n, j + 2].TileType] || Main.tileSolidTop[Main.tile[num16 + n, j + 2].TileType])
							{
								Main.tile[num16 + n, j + 2].TileType = TileID.Dirt;
							}
						}
						Tile t66 = Main.tile[num16 + n,  j + 2];
						t66.Slope = (SlopeType)0;
						t66.IsHalfBlock = false;
					}
				}
				if (Main.tile[x, j].TileType == TileID.ManaCrystal)
				{
					int num21 = Main.tile[x, j].TileFrameX / 18;
					int num22 = 0;
					int num23 = x;
					num22 += num21 / 2;
					num21 %= 2;
					num23 -= num21;
					int num24 = Main.tile[x, j].TileFrameY / 18;
					int num25 = 0;
					int num26 = j;
					num25 += num24 / 2;
					num24 %= 2;
					num26 -= num24;
					for (int num27 = 0; num27 < 2; num27++)
					{
						for (int num28 = 0; num28 < 2; num28++)
						{
							int x3 = num23 + num27;
							int y3 = num26 + num28;
							Tile t67 = Main.tile[x3,  y3];
							t67.HasTile = true;
							t67.Slope = (SlopeType)0;
							t67.IsHalfBlock = false;
							t67.TileType = TileID.ManaCrystal;
							t67.TileFrameX = (short)(num27 * 18 + 36 * num22);
							t67.TileFrameY = (short)(num28 * 18 + 36 * num25);
						}
						if (!Main.tile[num27, j + 2].HasTile)
						{
							Tile t68 = Main.tile[num27,  j + 2];
							t68.HasTile = true;
							if (!Main.tileSolid[Main.tile[num27, j + 2].TileType] || Main.tileSolidTop[Main.tile[num27, j + 2].TileType])
							{
								Main.tile[num27, j + 2].TileType = TileID.Dirt;
							}
						}
						Tile t69 = Main.tile[num27,  j + 2];
						t69.Slope = (SlopeType)0;
						t69.IsHalfBlock = false;
					}
				}
				if (TileID.Sets.BasicChest[Main.tile[x, j].TileType])
				{
					int num29 = Main.tile[x, j].TileFrameX / 18;
					int num30 = 0;
					ushort num31 = 21;
					int num32 = x;
					int num33 = j - Main.tile[x, j].TileFrameY / 18;
					if (Main.tile[x, j].TileType == TileID.Containers2)
					{
						num31 = 467;
					}
					if (TileID.Sets.BasicChest[Main.tile[x, j].TileType])
					{
						num31 = Main.tile[x, j].TileType;
					}
					while (num29 >= 2)
					{
						num30++;
						num29 -= 2;
					}
					num32 -= num29;
					int num34 = Chest.FindChest(num32, num33);
					if (num34 != -1)
					{
						switch (Main.chest[num34].item[0].type)
						{
						case ItemID.PiranhaGun:
							num30 = 23;
							break;
						case ItemID.ScourgeoftheCorruptor:
							num30 = 24;
							break;
						case ItemID.VampireKnives:
							num30 = 25;
							break;
						case ItemID.RainbowGun:
							num30 = 26;
							break;
						case ItemID.StaffoftheFrostHydra:
							num30 = 27;
							break;
						}
					}
					for (int num35 = 0; num35 < 2; num35++)
					{
						for (int num36 = 0; num36 < 2; num36++)
						{
							int cx = num32 + num35;
							int cy = num33 + num36;
							Tile t70 = Main.tile[cx,  cy];
							t70.HasTile = true;
							t70.Slope = (SlopeType)0;
							t70.IsHalfBlock = false;
							t70.TileType = num31;
							t70.TileFrameX = (short)(num35 * 18 + 36 * num30);
							t70.TileFrameY = (short)(num36 * 18);
						}
						if (!Main.tile[num32 + num35, j + 2].HasTile)
						{
							Tile t71 = Main.tile[num32 + num35,  j + 2];
							t71.HasTile = true;
							if (!Main.tileSolid[Main.tile[num32 + num35, j + 2].TileType] || Main.tileSolidTop[Main.tile[num32 + num35, j + 2].TileType])
							{
								Main.tile[num32 + num35, j + 2].TileType = TileID.Dirt;
							}
						}
						Tile t72 = Main.tile[num32 + num35,  j + 2];
						t72.Slope = (SlopeType)0;
						t72.IsHalfBlock = false;
					}
				}
				if (Main.tile[x, j].TileType == TileID.Pots)
				{
					int num37 = Main.tile[x, j].TileFrameX / 18;
					int num38 = 0;
					int num39 = x;
					while (num37 >= 2)
					{
						num38++;
						num37 -= 2;
					}
					num39 -= num37;
					int num40 = Main.tile[x, j].TileFrameY / 18;
					int num41 = 0;
					int num42 = j;
					while (num40 >= 2)
					{
						num41++;
						num40 -= 2;
					}
					num42 -= num40;
					for (int num43 = 0; num43 < 2; num43++)
					{
						for (int num44 = 0; num44 < 2; num44++)
						{
							int px = num39 + num43;
							int py = num42 + num44;
							Tile t73 = Main.tile[px,  py];
							t73.HasTile = true;
							t73.Slope = (SlopeType)0;
							t73.IsHalfBlock = false;
							t73.TileType = TileID.Pots;
							t73.TileFrameX = (short)(num43 * 18 + 36 * num38);
							t73.TileFrameY = (short)(num44 * 18 + 36 * num41);
						}
						if (!Main.tile[num39 + num43, j + 2].HasTile)
						{
							Tile t74 = Main.tile[num39 + num43,  j + 2];
							t74.HasTile = true;
							if (!Main.tileSolid[Main.tile[num39 + num43, j + 2].TileType] || Main.tileSolidTop[Main.tile[num39 + num43, j + 2].TileType])
							{
								Main.tile[num39 + num43, j + 2].TileType = TileID.Dirt;
							}
						}
						Tile t75 = Main.tile[num39 + num43,  j + 2];
						t75.Slope = (SlopeType)0;
						t75.IsHalfBlock = false;
					}
				}
				if (Main.tile[x, j].TileType == TileID.DemonAltar)
				{
					int num45 = Main.tile[x, j].TileFrameX / 18;
					int num46 = 0;
					int num47 = x;
					int num48 = j - Main.tile[x, j].TileFrameY / 18;
					while (num45 >= 3)
					{
						num46++;
						num45 -= 3;
					}
					num47 -= num45;
					num46 = ((drunkWorldGen ? (Main.tile[x, j].WallType == WallID.CrimstoneUnsafe) : crimson) ? 1 : 0);
					for (int num49 = 0; num49 < 3; num49++)
					{
						for (int num50 = 0; num50 < 2; num50++)
						{
							int ax = num47 + num49;
							int ay = num48 + num50;
							Tile t76 = Main.tile[ax,  ay];
							t76.HasTile = true;
							t76.Slope = (SlopeType)0;
							t76.IsHalfBlock = false;
							t76.TileType = TileID.DemonAltar;
							t76.TileFrameX = (short)(num49 * 18 + 54 * num46);
							t76.TileFrameY = (short)(num50 * 18);
						}
						if (!Main.tile[num47 + num49, num48 + 2].HasTile || !Main.tileSolid[Main.tile[num47 + num49, num48 + 2].TileType] || Main.tileSolidTop[Main.tile[num47 + num49, num48 + 2].TileType])
						{
							Tile t77 = Main.tile[num47 + num49,  num48 + 2];
							t77.HasTile = true;
							if (!TileID.Sets.Platforms[Main.tile[num47 + num49, num48 + 2].TileType])
							{
								if (Main.tile[num47 + num49, num48 + 2].TileType == TileID.RollingCactus)
								{
									Main.tile[num47 + num49, num48 + 2].TileType = TileID.HardenedSand;
								}
								else if (TileID.Sets.Boulders[Main.tile[num47 + num49, num48 + 2].TileType] || !Main.tileSolid[Main.tile[num47 + num49, num48 + 2].TileType] || Main.tileSolidTop[Main.tile[num47 + num49, num48 + 2].TileType])
								{
									Main.tile[num47 + num49, num48 + 2].TileType = TileID.Dirt;
								}
							}
						}
						Tile t78 = Main.tile[num47 + num49,  num48 + 2];
						t78.Slope = (SlopeType)0;
						t78.IsHalfBlock = false;
						if (Main.tile[num47 + num49, num48 + 3].TileType == TileID.Pots && Main.tile[num47 + num49, num48 + 3].TileFrameY % 36 >= 18)
						{
							Main.tile[num47 + num49, num48 + 3].TileType = TileID.Dirt;
							Tile t79 = Main.tile[num47 + num49,  num48 + 3];
							t79.HasTile = false;
						}
					}
					for (int num51 = 0; num51 < 3; num51++)
					{
						if ((Main.tile[num47 - 1, num48 + num51].TileType == TileID.Pots || Main.tile[num47 - 1, num48 + num51].TileType == TileID.Heart || Main.tile[num47 - 1, num48 + num51].TileType == TileID.ManaCrystal) && Main.tile[num47 - 1, num48 + num51].TileFrameX % 36 < 18)
						{
							Main.tile[num47 - 1, num48 + num51].TileType = TileID.Dirt;
							Tile t80 = Main.tile[num47 - 1,  num48 + num51];
							t80.HasTile = false;
						}
						if ((Main.tile[num47 + 3, num48 + num51].TileType == TileID.Pots || Main.tile[num47 + 3, num48 + num51].TileType == TileID.Heart || Main.tile[num47 - 1, num48 + num51].TileType == TileID.ManaCrystal) && Main.tile[num47 + 3, num48 + num51].TileFrameX % 36 >= 18)
						{
							Main.tile[num47 + 3, num48 + num51].TileType = TileID.Dirt;
							Tile t81 = Main.tile[num47 + 3,  num48 + num51];
							t81.HasTile = false;
						}
					}
				}
				if (Main.tile[x, j].TileType == TileID.LihzahrdAltar && Main.tile[x, j + 1].TileType == TileID.WoodenSpikes)
				{
					Main.tile[x, j + 1].TileType = TileID.LihzahrdBrick;
				}
				if (Main.tile[x, j].WallType == WallID.LihzahrdBrickUnsafe)
				{
					Main.tile[x, j].LiquidAmount = 0;
				}
			}
		}
	}

	private void PassLihzahrdAltars(ChunkGenContext ctx)
	{
		for (int i = 0; i < 3; i++)
		{
			for (int j = 0; j < 2; j++)
			{
				int x = GenVars.lAltarX + i;
				int y = GenVars.lAltarY + j;
				Tile t82 = Main.tile[x,  y];
				t82.HasTile = true;
				t82.TileType = TileID.LihzahrdAltar;
				t82.TileFrameX = (short)(i * 18);
				t82.TileFrameY = (short)(j * 18);
			}
			Tile t83 = Main.tile[GenVars.lAltarX + i,  GenVars.lAltarY + 2];
			t83.HasTile = true;
			t83.Slope = (SlopeType)0;
			t83.IsHalfBlock = false;
			t83.TileType = TileID.LihzahrdBrick;
		}
		for (int k = 0; k < 3; k++)
		{
			for (int l = 0; l < 2; l++)
			{
				int i2 = GenVars.lAltarX + k;
				int j2 = GenVars.lAltarY + l;
				SquareTileFrame(i2, j2);
			}
		}
	}

	private void PassMicroBiomes(ChunkGenContext ctx)
	{
		_ = (double)(Main.maxTilesX * Main.maxTilesY) / 5040000.0;
		double num = 10.0;
		if (getGoodWorldGen || noTrapsWorldGen)
		{
			num *= 3.0;
		}
		// TODO: 原版 Biome.Place 内部用 GenBase._tiles 无边界检查，需要制作无限世界版本
		DeadMansChestBiome deadMansChestBiome = GenVars.configuration.CreateBiome<DeadMansChestBiome>();
		// TODO: 原版使用 passConfig 获取各 WorldGenRange/double，按 WorldArea/WorldWidth 缩放
		List<int> possibleChestsToTrapify = deadMansChestBiome.GetPossibleChestsToTrapify(GenVars.structures);
		// DeadManChests: Min=10, Max=20 (WorldWidth)
		int random = ctx.HashRange(0, 5507, 10, 21);
		int num2 = 0;
		int num3 = 3000;
		Point origin = default(Point);
		while (num2 < random && possibleChestsToTrapify.Count > 0)
		{
			num3--;
			if (num3 <= 0)
			{
				break;
			}
			int num4 = possibleChestsToTrapify[ctx.HashRange(num2, 5430, 0, possibleChestsToTrapify.Count)];
			origin = new Point(Main.chest[num4].x, Main.chest[num4].y);
			deadMansChestBiome.Place(origin, GenVars.structures);
			num2++;
			possibleChestsToTrapify.Remove(num4);
		}
		if (!notTheBees || remixWorldGen)
		{
			// TODO: 原版 Biome.Place 内部用 GenBase._tiles 无边界检查，需要制作无限世界版本
			ThinIceBiome thinIceBiome = GenVars.configuration.CreateBiome<ThinIceBiome>();
			// ThinIcePatchCount: Min=3, Max=5 (WorldWidth)
				int random2 = ctx.HashRange(0, 5508, 3, 6);
			int num5 = 0;
			int num6 = 1000;
			int num7 = 0;
			while (num7 < random2)
			{
				if (thinIceBiome.Place(RandomWorldPoint((int)Main.worldSurface + 20, 50, 200, 50), GenVars.structures))
				{
					num7++;
					num5 = 0;
				}
				else
				{
					num5++;
					if (num5 > num6)
					{
						num7++;
						num5 = 0;
					}
				}
			}
		}
		// TODO: 原版 Biome.Place 内部用 GenBase._tiles 无边界检查，需要制作无限世界版本
		EnchantedSwordBiome enchantedSwordBiome = GenVars.configuration.CreateBiome<EnchantedSwordBiome>();
		// SwordShrineAttempts: Min=1, Max=2 (WorldWidth)
		int num8 = ctx.HashRange(0, 5509, 1, 3);
		// SwordShrinePlacementChance: 默认 0.5
		double num9 = 0.5;
		if (tenthAnniversaryWorldGen)
		{
			num8 *= 2;
			num9 /= 2.0;
		}
		Point origin2 = default(Point);
		for (int i = 0; i < num8; i++)
		{
			if ((i == 0 && tenthAnniversaryWorldGen) || !(ctx.HashRange(i, 5431, 0, 1000) / 1000.0 > num9))
			{
				int num10 = 0;
				while (num10++ <= Main.maxTilesX) // REVIEW: world-scale attempt limit (vanilla: PassMicroBiomes)
				{
					origin2.Y = (int)GenVars.worldSurface + ctx.HashRange(i * 100 + num10, 5432, 50, 100);
					if (ctx.HashRange(i * 100 + num10, 5433, 0, 2) == 0)
					{
						origin2.X = ctx.HashRange(i * 100 + num10, 5434, 50, (int)((double)Main.maxTilesX * 0.3));
					}
					else
					{
						origin2.X = ctx.HashRange(i * 100 + num10, 5435, (int)((double)Main.maxTilesX * 0.7), Main.maxTilesX - 50);
					}
					if (enchantedSwordBiome.Place(origin2, GenVars.structures))
					{
						break;
					}
				}
			}
		}
		if (!notTheBees || remixWorldGen)
		{
			// TODO: 原版 Biome.Place 内部用 GenBase._tiles 无边界检查，需要制作无限世界版本
			CampsiteBiome campsiteBiome = GenVars.configuration.CreateBiome<CampsiteBiome>();
			// CampsiteCount: Min=6, Max=11 (WorldArea)
			int random3 = ctx.HashRange(0, 5510, 6, 12);
			num3 = 1000;
			int num11 = 0;
			while (num11 < random3)
			{
				num3--;
				if (num3 <= 0)
				{
					break;
				}
				if (campsiteBiome.Place(RandomWorldPoint((int)Main.worldSurface, beachDistance, 200, beachDistance), GenVars.structures))
				{
					num11++;
				}
			}
		}
		if (!notTheBees || remixWorldGen)
		{
			// TODO: 原版 Biome.Place 内部用 GenBase._tiles 无边界检查，需要制作无限世界版本
			MiningExplosivesBiome miningExplosivesBiome = GenVars.configuration.CreateBiome<MiningExplosivesBiome>();
			// ExplosiveTrapCount: Min=14, Max=29 (WorldArea)
			int num12 = ctx.HashRange(0, 5511, 14, 30);
			if ((getGoodWorldGen || noTrapsWorldGen) && !notTheBees)
			{
				num12 = (int)((double)num12 * 1.5);
			}
			num3 = 3000;
			int num13 = 0;
			while (num13 < num12)
			{
				num3--;
				if (num3 <= 0)
				{
					break;
				}
				if (remixWorldGen)
				{
					if (miningExplosivesBiome.Place(RandomWorldPoint((int)Main.worldSurface, beachDistance, (int)GenVars.rockLayer, beachDistance), GenVars.structures))
					{
						num13++;
					}
				}
				else if (miningExplosivesBiome.Place(RandomWorldPoint((int)GenVars.rockLayer, beachDistance, 200, beachDistance), GenVars.structures))
				{
					num13++;
				}
			}
		}
		// TODO: 原版 Biome.Place 内部用 GenBase._tiles 无边界检查，需要制作无限世界版本
		MahoganyTreeBiome mahoganyTreeBiome = GenVars.configuration.CreateBiome<MahoganyTreeBiome>();
		// LivingTreeCount: Min=6, Max=11 (WorldWidth)
		int random4 = ctx.HashRange(0, 5512, 6, 12);
		int num14 = 0;
		int num15 = 0;
		while (num14 < random4 && num15 < 20000)
		{
			if (mahoganyTreeBiome.Place(RandomWorldPoint((int)Main.worldSurface + 50, 50, 500, 50), GenVars.structures))
			{
				num14++;
			}
			num15++;
		}
		TrackGenerator trackGenerator = new TrackGenerator();
		// LongTrackCount: Min=1, Max=2 (WorldWidth)
		int random5 = ctx.HashRange(0, 5513, 1, 3);
		// LongTrackLength: Min=400, Max=1000 (WorldWidth) — TODO: 原版使用 WorldGenRange 按 WorldWidth 缩放
		WorldGenRange worldGenRange = new WorldGenRange((int)(400.0 * Main.maxTilesX / 4200.0), (int)(1000.0 * Main.maxTilesX / 4200.0));
		int maxTilesX = Main.maxTilesX; // REVIEW: world-scale width (vanilla: PassTrackMinecarts)
		int num16 = 0;
		int num17 = 0;
		while (num17 < random5)
		{
			if (trackGenerator.Place(RandomWorldPoint((int)Main.worldSurface, 10, 200, 10), worldGenRange.ScaledMinimum, worldGenRange.ScaledMaximum))
			{
				num17++;
				num16 = 0;
			}
			else
			{
				num16++;
				if (num16 > maxTilesX)
				{
					num17++;
					num16 = 0;
				}
			}
		}
		// StandardTrackCount: Min=4, Max=7 (WorldArea)
		random5 = ctx.HashRange(0, 5514, 4, 8);
		// StandardTrackLength: Min=150, Max=300 (WorldWidth) — TODO: 原版使用 WorldGenRange 按 WorldWidth 缩放
		worldGenRange = new WorldGenRange((int)(150.0 * Main.maxTilesX / 4200.0), (int)(300.0 * Main.maxTilesX / 4200.0));
		num16 = 0;
		int num18 = 0;
		while (num18 < random5)
		{
			if (trackGenerator.Place(RandomWorldPoint((int)Main.worldSurface, 10, 200, 10), worldGenRange.ScaledMinimum, worldGenRange.ScaledMaximum))
			{
				num18++;
				num16 = 0;
			}
			else
			{
				num16++;
				if (num16 > maxTilesX)
				{
					num18++;
					num16 = 0;
				}
			}
		}
		if (!notTheBees)
		{
			double num19 = (double)Main.maxTilesX * 0.02;
			if (noTrapsWorldGen)
			{
				num *= 5.0;
			}
			else if (getGoodWorldGen)
			{
				num *= 2.0;
			}
			for (int j = 0; (double)j < num19; j++)
			{
				for (int k = 0; k < 10150; k++)
				{
					int x = ctx.HashRange(j * 10150 + k, 5436, 200, Main.maxTilesX - 200);
					int y = ctx.HashRange(j * 10150 + k, 5437, GenVars.lavaLine - 100, Main.maxTilesY - 210);
					//TODO:placeLavaTrap是原版方法
					if (placeLavaTrap(x, y))
					{
						break;
					}
				}
			}
		}
	}

	private void PassWaterPlants(ChunkGenContext ctx)
	{
		int num = (int)Main.worldSurface;
		if (remixWorldGen)
		{
			num = Main.maxTilesY - 200;
		}
		for (int x = 0; x < ctx.Geometry.Width; x++)
		{
			long globalX = ctx.ChunkStartX + x;
			if (x < 20 || x >= Main.maxTilesX - 20)
				continue;
			for (int j = 1; j < num; j++)
			{
				if (ctx.HashRange(globalX * 10000 + j, 4330, 0, 5) == 0 && Main.tile[x, j].LiquidAmount > 0)
				{
					if (!Main.tile[x, j].HasTile)
					{
						if (ctx.HashRange(globalX * 10000 + j, 4331, 0, 2) == 0)
						{
							PlaceLilyPad(x, j);
						}
						else
						{
							Point val = PlaceCatTail(x, j);
							if (WorldGenHelper.InWorld(ctx, val.X, val.Y))
							{
								int num2 = ctx.HashRange(globalX * 10000 + j, 4332, 0, 14);
								for (int k = 0; k < num2; k++)
								{
									GrowCatTail(val.X, val.Y);
								}
								SquareTileFrame(val.X, val.Y);
							}
						}
					}
					if ((!Main.tile[x, j].HasTile || Main.tile[x, j].TileType == TileID.JunglePlants || Main.tile[x, j].TileType == TileID.JunglePlants2) && WorldGenHelper.PlaceBamboo(ctx, x, j))
					{
						int num3 = ctx.HashRange(globalX * 10000 + j, 4333, 10, 20);
						for (int l = 0; l < num3 && WorldGenHelper.PlaceBamboo(ctx, x, j - l); l++)
						{
						}
					}
				}
			}
			int num4 = Main.UnderworldLayer;
			while ((double)num4 > Main.worldSurface)
			{
				if (Main.tile[x, num4].TileType == TileID.Sand && ctx.HashRange(globalX * 10000 + num4, 4334, 0, 3) != 0)
				{
					GrowCheckSeaweed(x, num4);
				}
				else if (Main.tile[x, num4].TileType == TileID.Seaweed)
				{
					GrowCheckSeaweed(x, num4);
				}
				num4--;
			}
		}
	}

	private void PassStalac(ChunkGenContext ctx)
	{
		for (int x = 0; x < ctx.Geometry.Width; x++)
		{
			long globalX = ctx.ChunkStartX + x;
			if (x < 20 || x >= Main.maxTilesX - 20)
				continue;
			for (int j = (int)Main.worldSurface; j < Main.maxTilesY - 20; j++)
			{
				if ((Main.tenthAnniversaryWorld || drunkWorldGen || ctx.HashRange(globalX * 10000 + j, 4320, 0, 5) == 0) && Main.tile[x, j - 1].LiquidAmount == 0)
				{
					int num = ctx.HashRange(globalX * 10000 + j, 4321, 0, 7);
					int treeTileType = 0;
					switch (num)
					{
					case 0:
						treeTileType = 583;
						break;
					case 1:
						treeTileType = 584;
						break;
					case 2:
						treeTileType = 585;
						break;
					case 3:
						treeTileType = 586;
						break;
					case 4:
						treeTileType = 587;
						break;
					case 5:
						treeTileType = 588;
						break;
					case 6:
						treeTileType = 589;
						break;
					}
					TryGrowingTreeByType(treeTileType, x, j);
				}
				if (!WorldGenHelper.OceanDepths(ctx, x, j) && !Main.tile[x, j].HasTile && ctx.HashRange(globalX * 10000 + j, 4322, 0, 5) == 0)
				{
					if ((Main.tile[x, j - 1].TileType == TileID.Stone || Main.tile[x, j - 1].TileType == TileID.SnowBlock || Main.tile[x, j - 1].TileType == TileID.IceBlock || Main.tile[x, j - 1].TileType == TileID.Ebonstone || Main.tile[x, j - 1].TileType == TileID.Crimstone || Main.tileStone[Main.tile[x, j - 1].TileType] || Main.tileMoss[Main.tile[x, j - 1].TileType]) && !Main.tile[x, j].HasTile && !Main.tile[x, j + 1].HasTile)
					{
						Tile t84 = Main.tile[x,  j - 1];
						t84.Slope = (SlopeType)0;
					}
					if ((Main.tile[x, j + 1].TileType == TileID.Stone || Main.tile[x, j + 1].TileType == TileID.SnowBlock || Main.tile[x, j + 1].TileType == TileID.IceBlock || Main.tile[x, j + 1].TileType == TileID.Ebonstone || Main.tile[x, j + 1].TileType == TileID.Crimstone || Main.tileStone[Main.tile[x, j + 1].TileType] || Main.tileMoss[Main.tile[x, j + 1].TileType]) && !Main.tile[x, j].HasTile && !Main.tile[x, j - 1].HasTile)
					{
						Tile t85 = Main.tile[x,  j + 1];
						t85.Slope = (SlopeType)0;
					}
					PlaceTight(x, j);
				}
			}
			for (int k = 5; k < (int)Main.worldSurface; k++)
			{
				if ((Main.tile[x, k - 1].TileType == TileID.SnowBlock || Main.tile[x, k - 1].TileType == TileID.IceBlock) && ctx.HashRange(globalX * 10000 + k, 4323, 0, 5) == 0)
				{
					if (!Main.tile[x, k].HasTile && !Main.tile[x, k + 1].HasTile)
					{
						Tile t86 = Main.tile[x,  k - 1];
						t86.Slope = (SlopeType)0;
					}
					PlaceTight(x, k);
				}
				if ((Main.tile[x, k - 1].TileType == TileID.Ebonstone || Main.tile[x, k - 1].TileType == TileID.Crimstone) && ctx.HashRange(globalX * 10000 + k, 4324, 0, 5) == 0)
				{
					if (!Main.tile[x, k].HasTile && !Main.tile[x, k + 1].HasTile)
					{
						Tile t87 = Main.tile[x,  k - 1];
						t87.Slope = (SlopeType)0;
					}
					PlaceTight(x, k);
				}
				if ((Main.tile[x, k + 1].TileType == TileID.Ebonstone || Main.tile[x, k + 1].TileType == TileID.Crimstone) && ctx.HashRange(globalX * 10000 + k, 4325, 0, 5) == 0)
				{
					if (!Main.tile[x, k].HasTile && !Main.tile[x, k - 1].HasTile)
					{
						Tile t88 = Main.tile[x,  k + 1];
						t88.Slope = (SlopeType)0;
					}
					PlaceTight(x, k);
				}
			}
		}
	}

	private void PassRemoveBrokenTraps(ChunkGenContext ctx)
	{
		if (!noTrapsWorldGen || tenthAnniversaryWorldGen || notTheBees)
		{
			List<Point> list = new List<Point>();
			int num = 50;
			for (int x = num; x < Main.maxTilesX - num; x++)
			{
				for (int j = 50; j < Main.maxTilesY - 50; j++)
				{
					if (Main.tile[x, j].RedWire && !list.Contains(new Point(x, j)))
					{
						ClearBrokenTraps(new Point(x, j), list);
					}
				}
			}
		}
	}

	private void PassFinalCleanup(ChunkGenContext ctx)
	{
		Main.tileSolid[484] = false;
		FillWallHolesInArea(new Rectangle(0, 0, ctx.Geometry.Width, (int)Main.worldSurface));
		for (int x = 0; x < ctx.Geometry.Width; x++)
		{
			long globalX = ctx.ChunkStartX + x;
			int y = 0;
			while (y < Main.maxTilesY)
			{
				Tile tile = Main.tile[x, y];
				if (tile.HasTile && !WorldGenHelper.SolidTile(ctx, x, y + 1))
				{
					tile = Main.tile[x, y];
					if (tile.TileType != TileID.Sand)
					{
						tile = Main.tile[x, y];
						if (tile.TileType != TileID.Ebonsand)
						{
							tile = Main.tile[x, y];
							if (tile.TileType != TileID.Crimsand)
							{
								tile = Main.tile[x, y];
								if (tile.TileType != TileID.Slush)
								{
									tile = Main.tile[x, y];
									if (tile.TileType != TileID.Silt)
									{
										goto IL_06be;
									}
								}
							}
						}
					}
					if ((double)y < Main.worldSurface + 10.0)
					{
						tile = Main.tile[x, y + 1];
						if (!tile.HasTile)
						{
							tile = Main.tile[x, y + 1];
							if (tile.WallType != WallID.CorruptionUnsafe4 && !WorldGenHelper.OceanDepths(ctx, x, y))
							{
								int trackSearchDist = 10;
								int fillY = y + 1;
								for (int j = fillY; j < fillY + 10; j++)
								{
									tile = Main.tile[x, j];
									if (tile.HasTile)
									{
										tile = Main.tile[x, j];
										if (tile.TileType == TileID.MinecartTrack)
										{
											trackSearchDist = 0;
											break;
										}
									}
								}
								while (true)
								{
									tile = Main.tile[x, fillY];
									if (tile.HasTile || trackSearchDist <= 0 || fillY >= Main.maxTilesY - 50)
									{
										break;
									}
									tile = Main.tile[x, fillY - 1];
									tile.Slope = (SlopeType)0;
									tile = Main.tile[x, fillY - 1];
									tile.IsHalfBlock = false;
									tile = Main.tile[x, fillY];
									tile.HasTile = true;
									tile = Main.tile[x, fillY];
									ref ushort type = ref tile.TileType;
									tile = Main.tile[x, y];
									type = tile.TileType;
									tile = Main.tile[x, fillY];
									tile.Slope = (SlopeType)0;
									tile = Main.tile[x, fillY];
									tile.IsHalfBlock = false;
									fillY++;
									trackSearchDist--;
								}
								if (trackSearchDist == 0)
								{
									tile = Main.tile[x, fillY];
									if (!tile.HasTile)
									{
										tile = Main.tile[x, y];
										switch (tile.TileType)
										{
										case TileID.Sand:
											tile = Main.tile[x, fillY];
											tile.TileType = TileID.HardenedSand;
											tile = Main.tile[x, fillY];
											tile.HasTile = true;
											break;
										case TileID.Ebonsand:
											tile = Main.tile[x, fillY];
											tile.TileType = TileID.CorruptHardenedSand;
											tile = Main.tile[x, fillY];
											tile.HasTile = true;
											break;
										case TileID.Crimsand:
											tile = Main.tile[x, fillY];
											tile.TileType = TileID.CrimsonHardenedSand;
											tile = Main.tile[x, fillY];
											tile.HasTile = true;
											break;
										case TileID.Slush:
											tile = Main.tile[x, fillY];
											tile.TileType = TileID.SnowBlock;
											tile = Main.tile[x, fillY];
											tile.HasTile = true;
											break;
										case TileID.Silt:
											tile = Main.tile[x, fillY];
											tile.TileType = TileID.Stone;
											tile = Main.tile[x, fillY];
											tile.HasTile = true;
											break;
										}
										goto IL_0690;
									}
								}
								tile = Main.tile[x, fillY];
								if (tile.HasTile)
								{
									bool[] tileSolid = Main.tileSolid;
									tile = Main.tile[x, fillY];
									if (tileSolid[tile.TileType])
									{
										bool[] tileSolidTop = Main.tileSolidTop;
										tile = Main.tile[x, fillY];
										if (!tileSolidTop[tile.TileType])
										{
											tile = Main.tile[x, fillY];
											tile.Slope = (SlopeType)0;
											tile = Main.tile[x, fillY];
											tile.IsHalfBlock = false;
										}
									}
								}
								goto IL_0690;
							}
						}
					}
					bool[] tileSolid2 = Main.tileSolid;
					tile = Main.tile[x, y + 1];
					if (tileSolid2[tile.TileType])
					{
						bool[] tileSolidTop2 = Main.tileSolidTop;
						tile = Main.tile[x, y + 1];
						if (!tileSolidTop2[tile.TileType])
						{
							tile = Main.tile[x, y + 1];
							if (!tile.TopSlope)
							{
								tile = Main.tile[x, y + 1];
								if (!tile.IsHalfBlock)
								{
									goto IL_05aa;
								}
							}
							tile = Main.tile[x, y + 1];
							tile.Slope = (SlopeType)0;
							tile = Main.tile[x, y + 1];
							tile.IsHalfBlock = false;
							goto IL_0690;
						}
					}
					goto IL_05aa;
				}
				goto IL_06be;
				IL_05aa:
				tile = Main.tile[x, y];
				switch (tile.TileType)
				{
				case TileID.Sand:
					tile = Main.tile[x, y];
					tile.TileType = TileID.HardenedSand;
					break;
				case TileID.Ebonsand:
					tile = Main.tile[x, y];
					tile.TileType = TileID.CorruptHardenedSand;
					break;
				case TileID.Crimsand:
					tile = Main.tile[x, y];
					tile.TileType = TileID.CrimsonHardenedSand;
					break;
				case TileID.Slush:
					tile = Main.tile[x, y];
					tile.TileType = TileID.SnowBlock;
					break;
				case TileID.Silt:
					tile = Main.tile[x, y];
					tile.TileType = TileID.Stone;
					break;
				}
				goto IL_0690;
				IL_0753:
				tile = Main.tile[x, y];
				if (tile.TileType != TileID.AntlionLarva)
				{
					tile = Main.tile[x, y];
					if (tile.TileType != TileID.LargePiles2)
					{
						tile = Main.tile[x, y];
						if (tile.TileType != TileID.Stalactite)
						{
							goto IL_07bb;
						}
					}
				}
				WorldGenHelper.TileFrame(ctx, x, y);
				goto IL_07bb;
				IL_0825:
				tile = Main.tile[x, y];
				if (tile.TileType == TileID.DemonAltar)
				{
					WorldGenHelper.TileFrame(ctx, x, y);
				}
				bool[] isATreeTrunk = TileID.Sets.IsATreeTrunk;
				tile = Main.tile[x, y];
				if (!isATreeTrunk[tile.TileType])
				{
					tile = Main.tile[x, y];
					if (tile.TileType != TileID.PalmTree)
					{
						goto IL_0896;
					}
				}
				WorldGenHelper.TileFrame(ctx, x, y);
				goto IL_0896;
				IL_0690:
				tile = Main.tile[x, y - 1];
				if (tile.TileType == TileID.PalmTree)
				{
					WorldGenHelper.TileFrame(ctx, x, y - 1);
				}
				goto IL_06be;
				IL_07bb:
				tile = Main.tile[x, y];
				if (tile.TileType == TileID.Pots)
				{
					WorldGenHelper.TileFrame(ctx, x, y);
				}
				tile = Main.tile[x, y];
				if (tile.TileType != TileID.ClosedDoor)
				{
					tile = Main.tile[x, y];
					if (tile.TileType != TileID.OpenDoor)
					{
						goto IL_0825;
					}
				}
				WorldGenHelper.TileFrame(ctx, x, y);
				goto IL_0825;
				IL_0896:
				tile = Main.tile[x, y];
				if (tile.TileType == TileID.Traps)
				{
					tile = Main.tile[x, y];
					tile.Slope = (SlopeType)0;
					tile = Main.tile[x, y];
					tile.IsHalfBlock = false;
				}
				tile = Main.tile[x, y];
				if (tile.HasTile)
				{
					bool[] boulders = TileID.Sets.Boulders;
					tile = Main.tile[x, y];
					if (boulders[tile.TileType])
					{
						tile = Main.tile[x, y];
						int boulderFrameX = tile.TileFrameX / 18;
						int boulderBaseX = x - boulderFrameX;
						tile = Main.tile[x, y];
						int boulderFrameY = tile.TileFrameY / 18;
						int boulderBaseY = y - boulderFrameY;
						bool nearAltar = false;
						for (int k = 0; k < 2; k++)
						{
							Tile tile2 = Main.tile[boulderBaseX + k, boulderBaseY - 1];
							if (tile2 != null && tile2.HasTile && tile2.TileType == TileID.DemonAltar)
							{
								nearAltar = true;
								break;
							}
							for (int l = 0; l < 2; l++)
							{
								int bx = boulderBaseX + k;
								int by = boulderBaseY + l;
								tile = Main.tile[bx, by];
								tile.HasTile = true;
								tile = Main.tile[bx, by];
								tile.Slope = (SlopeType)0;
								tile = Main.tile[bx, by];
								tile.IsHalfBlock = false;
								tile = Main.tile[bx, by];
								ref ushort type2 = ref tile.TileType;
								tile = Main.tile[x, y];
								type2 = tile.TileType;
								tile = Main.tile[bx, by];
								tile.TileFrameX = (short)(k * 18);
								tile = Main.tile[bx, by];
								tile.TileFrameY = (short)(l * 18);
							}
						}
						if (nearAltar)
						{
							ushort altarReplaceType = 0;
							tile = Main.tile[x, y];
							if (tile.TileType == TileID.RollingCactus)
							{
								altarReplaceType = 397;
							}
							for (int m = 0; m < 2; m++)
							{
								for (int n = 0; n < 2; n++)
								{
									int bx2 = boulderBaseX + m;
									int by2 = boulderBaseY + n;
									tile = Main.tile[bx2, by2];
									tile.HasTile = true;
									tile = Main.tile[bx2, by2];
									tile.Slope = (SlopeType)0;
									tile = Main.tile[bx2, by2];
									tile.IsHalfBlock = false;
									tile = Main.tile[bx2, by2];
									tile.TileType = altarReplaceType;
									tile = Main.tile[bx2, by2];
									tile.TileFrameX = 0;
									tile = Main.tile[bx2, by2];
									tile.TileFrameY = 0;
								}
							}
						}
					}
				}
				tile = Main.tile[x, y];
				if (tile.TileType == TileID.PalmTree)
				{
					tile = Main.tile[x, y];
					if (tile.LiquidAmount > 0)
					{
						WorldGenHelper.KillTile(ctx, x, y);
					}
				}
				bool[] wallDungeon = Main.wallDungeon;
				tile = Main.tile[x, y];
				if (wallDungeon[tile.WallType])
				{
					tile = Main.tile[x, y];
					tile.LiquidType = LiquidID.Water;
					tile = Main.tile[x, y];
					if (tile.HasTile)
					{
						tile = Main.tile[x, y];
						if (tile.TileType == TileID.Obsidian)
						{
							WorldGenHelper.KillTile(ctx, x, y);
							tile = Main.tile[x, y];
							tile.LiquidType = LiquidID.Water;
							tile = Main.tile[x, y];
							tile.LiquidAmount = byte.MaxValue;
						}
					}
				}
				tile = Main.tile[x, y];
				if (tile.HasTile)
				{
					tile = Main.tile[x, y];
					if (tile.TileType == TileID.MinecartTrack)
					{
						int trackClearUp = 15;
						int trackClearDown = 1;
						int trackY = y;
						while (y - trackY < trackClearUp)
						{
							tile = Main.tile[x, trackY];
							tile.LiquidAmount = 0;
							trackY--;
						}
						for (trackY = y; trackY - y < trackClearDown; trackY++)
						{
							tile = Main.tile[x, trackY];
							tile.LiquidAmount = 0;
						}
					}
				}
				tile = Main.tile[x, y];
				if (tile.HasTile)
				{
					tile = Main.tile[x, y];
					if (tile.TileType == TileID.GoldCoinPile)
					{
						tile = Main.tile[x, y + 1];
						if (!tile.HasTile)
						{
							tile = Main.tile[x, y + 1];
							tile.ClearEverything();
							tile = Main.tile[x, y + 1];
							tile.HasTile = true;
							tile = Main.tile[x, y + 1];
							tile.TileType = TileID.GoldCoinPile;
						}
					}
				}
				// 无限世界：beachDistance 检查改用 globalX，无限世界无右边界
				if (globalX > beachDistance && (double)y < Main.worldSurface)
				{
					tile = Main.tile[x, y];
					if (tile.LiquidAmount > 0)
					{
						tile = Main.tile[x, y];
						if (tile.LiquidAmount < byte.MaxValue)
						{
							tile = Main.tile[x - 1, y];
							if (tile.LiquidAmount < byte.MaxValue)
							{
								tile = Main.tile[x + 1, y];
								if (tile.LiquidAmount < byte.MaxValue)
								{
									tile = Main.tile[x, y + 1];
									if (tile.LiquidAmount < byte.MaxValue)
									{
										bool[] clouds = TileID.Sets.Clouds;
										tile = Main.tile[x - 1, y];
										if (!clouds[tile.TileType])
										{
											bool[] clouds2 = TileID.Sets.Clouds;
											tile = Main.tile[x + 1, y];
											if (!clouds2[tile.TileType])
											{
												bool[] clouds3 = TileID.Sets.Clouds;
												tile = Main.tile[x, y + 1];
												if (!clouds3[tile.TileType])
												{
													tile = Main.tile[x, y];
													tile.LiquidAmount = 0;
												}
											}
										}
									}
								}
							}
						}
					}
				}
				y++;
				continue;
				IL_06be:
				tile = Main.tile[x, y];
				if (tile.WallType != WallID.Sandstone)
				{
					tile = Main.tile[x, y];
					if (tile.WallType != WallID.HardenedSand)
					{
						goto IL_0753;
					}
				}
				tile = Main.tile[x, y];
				if (tile.LiquidAmount > 0 && !remixWorldGen)
				{
					tile = Main.tile[x, y];
					tile.LiquidAmount = byte.MaxValue;
					tile = Main.tile[x, y];
					tile.LiquidType = LiquidID.Lava;
				}
				goto IL_0753;
			}
		}
		// 无限世界：DirtiestBlock 放置改为基于 chunk 的确定性采样
		int dirtiestPlaced = 0;
		int dirtiestTarget = 3;
		dirtiestTarget = GetWorldSize() switch
		{
			1 => 6, 
			2 => 9, 
			_ => 3, 
		};
		if (tenthAnniversaryWorldGen)
		{
			dirtiestTarget *= 5;
		}
		int dirtiestYMin = 50;
		int minValue2 = dirtiestYMin;
		int maxValue2 = Main.maxTilesY - 200;
		int dirtiestAttempts = 3000;
		while (dirtiestPlaced < dirtiestTarget)
		{
			dirtiestAttempts--;
			if (dirtiestAttempts <= 0)
			{
				break;
			}
			int x3 = ctx.HashRange(dirtiestPlaced, 4310, 0, Main.maxTilesX);
			int y3 = ctx.HashRange(dirtiestPlaced, 4311, minValue2, maxValue2);
			Tile tile3 = Main.tile[x3, y3];
			if (tile3.HasTile && tile3.TileType >= TileID.Dirt)
			{
				bool flag2 = TileID.Sets.Dirt[tile3.TileType];
				if (notTheBees)
				{
					flag2 = flag2 || TileID.Sets.Mud[tile3.TileType];
				}
				if (flag2)
				{
					dirtiestPlaced++;
					tile3.ClearTile();
					tile3.HasTile = true;
					tile3.TileType = TileID.DirtiestBlock;
				}
			}
		}
		if (noTrapsWorldGen)
		{
			WorldGen.FinishNoTraps();
		}
		if (Main.tenthAnniversaryWorld)
		{
			WorldGen.FinishTenthAnniversaryWorld();
		}
		if (drunkWorldGen)
		{
			WorldGen.FinishDrunkGen();
		}
		if (notTheBees)
		{
			WorldGenHelper.NotTheBees(ctx);
			WorldGenHelper.FinishNotTheBees(ctx);
		}
		if (getGoodWorldGen)
		{
			WorldGen.FinishGetGoodWorld();
		}
		if (remixWorldGen)
		{
			WorldGen.FinishRemixWorld();
		}
		WorldGenHelper.ShimmerCleanUp(ctx);
		notTheBees = false;
		getGoodWorldGen = false;
		noTileActions = false;
		Main.tileSolid[659] = true;
		Main.tileSolid[GenVars.crackedType] = true;
		Main.tileSolid[484] = true;
		gen = false;
		Main.AnglerQuestSwap();
		WorldGen.skipFramingDuringGen = false;
	}


	/// <summary>
	/// 确定全局 X 坐标所属的地形特征段索引。
	/// 原版中每段有随机长度（5~40 列，Plateau 更长），
	/// 这里用确定性哈希预计算每段的起始位置。
	/// 使用缓存加速，避免每次从 X=0 重新扫描。
	/// </summary>
	private long GetSegmentIndex(long globalX)
	{
		if (globalX >= 0)
		{
			// 正方向：利用 _maxCachedSegmentIdx 快速定位起始扫描点
			long bestSegment = -1;
			long bestStart = 0;

			if (_maxCachedSegmentIdx >= 0)
			{
				// 从最大已缓存段开始检查，找到 globalX 之前最近的段起始
				for (long s = _maxCachedSegmentIdx; s >= 0; s--)
				{
					if (_segmentStartCache.TryGetValue(s, out long start) && start <= globalX && start > bestStart)
					{
						bestStart = start;
						bestSegment = s;
						break;
					}
				}
			}

			long x = bestStart;
			long segmentIdx = bestSegment >= 0 ? bestSegment + 1 : 0;

			while (x <= globalX)
			{
				int length = GetSegmentLength(segmentIdx);
				_segmentStartCache[segmentIdx] = x;
				if (segmentIdx > _maxCachedSegmentIdx)
					_maxCachedSegmentIdx = segmentIdx;

				if (globalX < x + length)
				{
					return segmentIdx;
				}
				x += length;
				segmentIdx++;
			}
			return segmentIdx;
		}
		else
		{
			// 负方向：利用 _minCachedSegmentIdx 快速定位
			if (_minCachedSegmentIdx < 0)
			{
				for (long s = _minCachedSegmentIdx; s <= -1; s++)
				{
					if (_segmentStartCache.TryGetValue(s, out long start))
					{
						long segEnd = start + GetSegmentLength(s);
						if (start <= globalX && segEnd > globalX)
						{
							return s;
						}
					}
				}
			}

			// 没有找到缓存覆盖，从 X=0 向左扫描
			long currentEnd = 0;
			long negIdx = -1;

			while (currentEnd > globalX)
			{
				int length = GetSegmentLength(negIdx);
				long segStart = currentEnd - length;
				_segmentStartCache[negIdx] = segStart;
				if (negIdx < _minCachedSegmentIdx)
					_minCachedSegmentIdx = negIdx;

				if (globalX >= segStart)
				{
					return negIdx;
				}
				currentEnd = segStart;
				negIdx--;
			}
			return negIdx;
		}
	}

	private long GetSegmentStartX(long segmentIndex)
	{
		if (_segmentStartCache.TryGetValue(segmentIndex, out long cached))
		{
			return cached;
		}

		if (segmentIndex >= 0)
		{
			long x = 0;
			for (long i = 0; i < segmentIndex; i++)
			{
				if (!_segmentStartCache.TryGetValue(i, out long segStart))
				{
					_segmentStartCache[i] = x;
				}
				x += GetSegmentLength(i);
			}
			_segmentStartCache[segmentIndex] = x;
			return x;
		}
		else
		{
			// 负方向：从 X=0 向左扫描
			long currentEnd = 0;
			for (long i = -1; i >= segmentIndex; i--)
			{
				int length = GetSegmentLength(i);
				long segStart = currentEnd - length;
				_segmentStartCache[i] = segStart;
				currentEnd = segStart;
			}
			return _segmentStartCache[segmentIndex];
		}
	}

	// ============================================================
	// 确定性哈希工具
	// ============================================================

	/// <summary>确定性哈希，返回 [0, int.MaxValue) 范围的值。</summary>
	internal int Hash(long value, int salt)
	{
		unchecked
		{
			long v = value;
			v ^= (long)salt * 1103515245L;
			v ^= _seed * 2147483647L;
			v = (v ^ (v >> 30)) * -4658895280553007687L;
			v = (v ^ (v >> 27)) * -7723592293110705685L;
			v ^= v >> 31;
			return (int)(v & int.MaxValue);
		}
	}

	/// <summary>确定性哈希，返回 [min, max) 范围的整数。若 max <= min 则返回 min。</summary>
	internal int HashRange(long value, int salt, int min, int max)
	{
		if (max <= min) return min;
		return min + Hash(value, salt) % (max - min);
	}

	/// <summary>
	/// 在 [min, max) 内生成值，跳过 [exLow, exHigh) 区间。
	/// 等价于在 [min, exLow) ∪ [exHigh, max) 内均匀随机。
	/// 用于替代原版 "genRand.Next(min,max) + while(落在中间区域) 重试" 的拒绝采样。
	/// 若排除区间无效则退化为普通 HashRange。
	/// </summary>
	internal int HashRangeSplit(long value, int salt, int min, int max, int exLow, int exHigh)
	{
		exLow = Math.Max(exLow, min);
		exHigh = Math.Min(exHigh, max);
		if (exLow >= exHigh)
			return HashRange(value, salt, min, max);
		int leftCount = exLow - min;
		int rightCount = max - exHigh;
		int total = leftCount + rightCount;
		if (total <= 0) return min;
		int raw = Hash(value, salt) % total;
		return raw < leftCount ? raw + min : raw - leftCount + exHigh;
	}

	/// <summary>
	/// 采样几何分布的计数。
	/// 模拟原版 while(random.Next(N) == 0) count++ 的效果：
	/// 每次以 1/N 的概率继续，返回总次数。
	/// </summary>
	internal int SampleGeometricCount(long globalX, int salt, int probability)
	{
		int count = 0;
		long hashBase = globalX * 31 + salt;
		for (int attempt = 0; attempt < 20; attempt++) // 最多20次，避免无限循环
		{
			if (Hash(hashBase + attempt, salt) % probability != 0)
			{
				break;
			}
			count++;
		}
		return count;
	}

	/// <summary>
	/// 采样几何分布的累加和。
	/// 模拟原版 while(random.Next(N) == 0) sum += random.Next(min, max) 的效果。
	/// </summary>
	internal int SampleGeometricSum(long globalX, int salt, int probability, int min, int max)
	{
		int sum = 0;
		long hashBase = globalX * 31 + salt;
		for (int attempt = 0; attempt < 20; attempt++)
		{
			if (Hash(hashBase + attempt, salt) % probability != 0)
			{
				break;
			}
			sum += HashRange(hashBase + attempt, salt + 1000, min, max);
		}
		return sum;
	}

	// ============================================================
	// 确定性地形高度生成（移植自 TerrainPass）
	// ============================================================

	/// <summary>
	/// 地形特征类型，与原版 TerrainPass.TerrainFeatureType 对应。
	/// </summary>
	private enum TerrainFeatureType
	{
		Plateau,
		Hill,
		Dale,
		Mountain,
		Valley
	}

	// 每列地形状态的缓存，避免重复计算
	private readonly Dictionary<long, double> _worldSurfaceCache = new();
	private readonly Dictionary<long, double> _rockLayerCache = new();
	private readonly Dictionary<long, TerrainFeatureType> _featureTypeCache = new();
	private readonly Dictionary<long, int> _featureRemainingCache = new();

	// 分段边界缓存：存储每个 segment 起始 X 处的 worldSurface 值。
	// 查询任意 globalX 时，先定位所属 segment，从边界缓存开始累积，
	// 复杂度 O(segment 长度) 而非 O(globalX)。
	private readonly Dictionary<long, double> _segmentBoundarySurfaceCache = new();

	/// <summary>
	/// 世界级特征注册表。存储所有已预计算的世界级特征位置，
	/// 用于 chunk 过滤执行世界级 pass。
	/// </summary>
	public WorldFeatureRegistry FeatureRegistry { get; } = new();

	/// <summary>
	/// 获取指定段的地形特征类型和剩余步数。
	/// 移植自 TerrainPass 中的随机特征选择逻辑。
	/// </summary>
	private void GetTerrainFeature(long segmentIndex, out TerrainFeatureType featureType, out int remainingSteps)
	{
		if (_featureTypeCache.TryGetValue(segmentIndex, out var cachedType))
		{
			featureType = cachedType;
			remainingSteps = _featureRemainingCache[segmentIndex];
			return;
		}

		// 原版：terrainFeatureType = (TerrainFeatureType)GenBase._random.Next(0, 5);
		featureType = (TerrainFeatureType)HashRange(segmentIndex, 100, 0, 5);

		// 原版：num2 = GenBase._random.Next(5, 40);
		remainingSteps = HashRange(segmentIndex, 101, 5, 40);

		// 原版：if (terrainFeatureType == TerrainFeatureType.Plateau) num2 *= (int)((double)GenBase._random.Next(5, 30) * 0.2);
		if (featureType == TerrainFeatureType.Plateau)
		{
			int multiplier = (int)(HashRange(segmentIndex, 102, 5, 30) * 0.2);
			if (multiplier < 1) multiplier = 1;
			remainingSteps *= multiplier;
		}

		_featureTypeCache[segmentIndex] = featureType;
		_featureRemainingCache[segmentIndex] = remainingSteps;
	}

	/// <summary>
	/// 获取指定段索引的长度（列数）。
	/// 每段对应一个地形特征，长度 = 特征剩余步数。
	/// </summary>
	internal int GetSegmentLength(long segmentIndex)
	{
		GetTerrainFeature(segmentIndex, out _, out int remaining);
		return remaining;
	}

	/// <summary>
	/// 生成指定全局 X 坐标的地表高度偏移。
	/// 移植自 TerrainPass.GenerateWorldSurfaceOffset，用确定性哈希替代 GenBase._random。
	/// </summary>
	private double GenerateWorldSurfaceOffset(long globalX, TerrainFeatureType featureType)
	{
		double offset = 0.0;
		bool specialSeed = false; // 无限世界暂不支持特殊种子地形偏移

		if (specialSeed && Hash(globalX, 200) % 2 == 0)
		{
			switch (featureType)
			{
				case TerrainFeatureType.Plateau:
					while (Hash(globalX, 201 + offset.GetHashCode()) % 6 == 0)
						offset += HashRange(globalX, 202 + (int)offset, -1, 2);
					break;
				case TerrainFeatureType.Hill:
					while (Hash(globalX, 203 + (int)offset) % 3 == 0) offset -= 1.0;
					while (Hash(globalX, 204 + (int)offset) % 10 == 0) offset += 1.0;
					break;
				case TerrainFeatureType.Dale:
					while (Hash(globalX, 205 + (int)offset) % 3 == 0) offset += 1.0;
					while (Hash(globalX, 206 + (int)offset) % 10 == 0) offset -= 1.0;
					break;
				case TerrainFeatureType.Mountain:
					while (Hash(globalX, 207 + (int)offset) % 3 != 0) offset -= 1.0;
					while (Hash(globalX, 208 + (int)offset) % 6 == 0) offset += 1.0;
					break;
				case TerrainFeatureType.Valley:
					while (Hash(globalX, 209 + (int)offset) % 3 != 0) offset += 1.0;
					while (Hash(globalX, 210 + (int)offset) % 5 == 0) offset -= 1.0;
					break;
			}
		}
		else
		{
			switch (featureType)
			{
				case TerrainFeatureType.Plateau:
					// 原版：while (GenBase._random.Next(0, 7) == 0) num += GenBase._random.Next(-1, 2);
					{
						int count = SampleGeometricCount(globalX, 300, 7);
						for (int i = 0; i < count; i++)
							offset += HashRange(globalX, 301 + i, -1, 2);
					}
					break;
				case TerrainFeatureType.Hill:
					// 原版：while (GenBase._random.Next(0, 4) == 0) num -= 1.0; while (GenBase._random.Next(0, 10) == 0) num += 1.0;
					{
						int downCount = SampleGeometricCount(globalX, 302, 4);
						for (int i = 0; i < downCount; i++) offset -= 1.0;
						int upCount = SampleGeometricCount(globalX, 303, 10);
						for (int i = 0; i < upCount; i++) offset += 1.0;
					}
					break;
				case TerrainFeatureType.Dale:
					// 原版：while (GenBase._random.Next(0, 4) == 0) num += 1.0; while (GenBase._random.Next(0, 10) == 0) num -= 1.0;
					{
						int upCount = SampleGeometricCount(globalX, 304, 4);
						for (int i = 0; i < upCount; i++) offset += 1.0;
						int downCount = SampleGeometricCount(globalX, 305, 10);
						for (int i = 0; i < downCount; i++) offset -= 1.0;
					}
					break;
				case TerrainFeatureType.Mountain:
					// 原版：while (GenBase._random.Next(0, 2) == 0) num -= 1.0; while (GenBase._random.Next(0, 6) == 0) num += 1.0;
					{
						int downCount = SampleGeometricCount(globalX, 306, 2);
						for (int i = 0; i < downCount; i++) offset -= 1.0;
						int upCount = SampleGeometricCount(globalX, 307, 6);
						for (int i = 0; i < upCount; i++) offset += 1.0;
					}
					break;
				case TerrainFeatureType.Valley:
					// 原版：while (GenBase._random.Next(0, 2) == 0) num += 1.0; while (GenBase._random.Next(0, 5) == 0) num -= 1.0;
					{
						int upCount = SampleGeometricCount(globalX, 308, 2);
						for (int i = 0; i < upCount; i++) offset += 1.0;
						int downCount = SampleGeometricCount(globalX, 309, 5);
						for (int i = 0; i < downCount; i++) offset -= 1.0;
					}
					break;
			}
		}
		return offset;
	}

	/// <summary>
	/// 确定性计算指定全局 X 坐标的地表高度。
	/// 移植自 TerrainPass.ApplyPass 中的随机游走逻辑。
	/// 使用分段边界缓存，查询复杂度 O(segment 长度)。
	/// </summary>
	internal double GetWorldSurface(long globalX)
	{
		if (_worldSurfaceCache.TryGetValue(globalX, out double cached))
			return cached;

		long segIdx = GetSegmentIndex(globalX);
		long segStart = GetSegmentStartX(segIdx);

		// 获取段起始处的 worldSurface（从分段边界缓存）
		double worldSurface = GetSegmentBoundarySurface(segIdx);

		// 从段起始到 globalX 逐步累积偏移
		GetTerrainFeature(segIdx, out TerrainFeatureType featureType, out _);
		for (long x = segStart; x <= globalX; x++)
		{
			worldSurface += GenerateWorldSurfaceOffset(x, featureType);

			// 原版边界限制
			double surfaceMin = (double)_maxTilesY * 0.17;
			double surfaceMax = (double)_maxTilesY * 0.26;

			// 海滩区域限制（无限世界中无固定海滩边界，跳过海滩限制）

			if (worldSurface < surfaceMin)
			{
				worldSurface = surfaceMin;
			}
			else if (worldSurface > surfaceMax)
			{
				worldSurface = surfaceMax;
			}

			_worldSurfaceCache[x] = worldSurface;
		}

		// 缓存段边界（段结束处的 surface Y 供下一段使用）
		long segEnd = segStart + GetSegmentLength(segIdx) - 1;
		if (globalX >= segEnd && !_segmentBoundarySurfaceCache.ContainsKey(segIdx + 1))
		{
			_segmentBoundarySurfaceCache[segIdx + 1] = worldSurface;
		}

		return worldSurface;
	}

	/// <summary>
	/// 获取指定段索引起始处的 worldSurface 值。
	/// 使用分段边界缓存，递归计算前序段边界直到命中缓存。
	/// 首次访问远距离段时需要计算所有中间段边界，后续访问 O(1)。
	/// </summary>
	private double GetSegmentBoundarySurface(long segmentIndex)
	{
		if (_segmentBoundarySurfaceCache.TryGetValue(segmentIndex, out double cached))
			return cached;

		// 段 0 的起始处就是 _worldSurfaceBase
		if (segmentIndex == 0)
		{
			_segmentBoundarySurfaceCache[0] = _worldSurfaceBase;
			return _worldSurfaceBase;
		}

		if (segmentIndex > 0)
		{
			// 正方向：迭代计算前序段边界（避免深度递归导致栈溢出）
			// 找到最近的已缓存段边界，从那里开始逐段正向计算
			long cachedSeg = segmentIndex - 1;
			while (cachedSeg >= 0 && !_segmentBoundarySurfaceCache.ContainsKey(cachedSeg))
				cachedSeg--;

			if (cachedSeg < 0)
			{
				// 段 0 的边界
				_segmentBoundarySurfaceCache[0] = _worldSurfaceBase;
				cachedSeg = 0;
			}

			// 从 cachedSeg+1 逐段计算到 segmentIndex
			for (long s = cachedSeg + 1; s <= segmentIndex; s++)
			{
				if (_segmentBoundarySurfaceCache.ContainsKey(s))
					continue;

				double prevBoundary = _segmentBoundarySurfaceCache[s - 1];
				long prevSegStart = GetSegmentStartX(s - 1);
				int prevSegLength = GetSegmentLength(s - 1);

				GetTerrainFeature(s - 1, out TerrainFeatureType featureType, out _);
				double surface = prevBoundary;
				for (long x = prevSegStart; x < prevSegStart + prevSegLength; x++)
				{
					surface += GenerateWorldSurfaceOffset(x, featureType);

					double surfaceMin = (double)_maxTilesY * 0.17;
					double surfaceMax = (double)_maxTilesY * 0.26;
					if (surface < surfaceMin)
						surface = surfaceMin;
					else if (surface > surfaceMax)
						surface = surfaceMax;

					_worldSurfaceCache[x] = surface;
				}

				_segmentBoundarySurfaceCache[s] = surface;
			}

			return _segmentBoundarySurfaceCache[segmentIndex];
		}
		else
		{
			// 负方向：从最左边的目标段开始，以 _worldSurfaceBase 为起点正向累积。
			// surface Y 是从左到右累积的随机游走，无法从右到左反推（clamp 不可逆）。
			// 因此从 segmentIndex 对应的起始 X 开始，以 _worldSurfaceBase 为起点正向计算，
			// 逐段缓存边界，直到段 0。
			long targetSegStart = GetSegmentStartX(segmentIndex);
			double surface = _worldSurfaceBase;

			for (long x = targetSegStart; x < 0; x++)
			{
				long si = GetSegmentIndex(x);
				GetTerrainFeature(si, out TerrainFeatureType ft, out _);
				surface += GenerateWorldSurfaceOffset(x, ft);

				double surfaceMin = (double)_maxTilesY * 0.17;
				double surfaceMax = (double)_maxTilesY * 0.26;
				if (surface < surfaceMin)
					surface = surfaceMin;
				else if (surface > surfaceMax)
					surface = surfaceMax;

				_worldSurfaceCache[x] = surface;

				// 在段边界处缓存
				long segS = GetSegmentStartX(si);
				int segL = GetSegmentLength(si);
				if (x == segS + segL - 1)
				{
					long nextSegIdx = si + 1;
					if (!_segmentBoundarySurfaceCache.ContainsKey(nextSegIdx))
						_segmentBoundarySurfaceCache[nextSegIdx] = surface;
				}
			}

			// 段 segmentIndex 起始处 = _worldSurfaceBase（起点）
			_segmentBoundarySurfaceCache[segmentIndex] = _worldSurfaceBase;
			return _worldSurfaceBase;
		}
	}

	/// <summary>
	/// 确定性计算指定全局 X 坐标的岩石层高度。
	/// 移植自 TerrainPass 中的 rockLayer 随机游走。
	/// </summary>
	internal double GetRockLayer(long globalX)
	{
		if (_rockLayerCache.TryGetValue(globalX, out double cached))
			return cached;

		// 原版：num4 = num3 + (double)Main.maxTilesY * 0.2;
		// num4 *= (double)GenBase._random.Next(90, 110) * 0.01;
		double rockLayer = _rockLayerBase;
		double worldSurface = GetWorldSurface(globalX);

		// 原版每列的 rockLayer 偏移：while (GenBase._random.Next(0, 3) == 0) num4 += GenBase._random.Next(-2, 3);
		int adjustCount = SampleGeometricCount(globalX, 400, 3);
		for (int i = 0; i < adjustCount; i++)
		{
			rockLayer += HashRange(globalX, 401 + i, -2, 3);
		}

		// 原版约束：rockLayer 不能太靠近或太远离 worldSurface
		if (rockLayer < worldSurface + (double)_maxTilesY * 0.06)
			rockLayer += 1.0;
		if (rockLayer > worldSurface + (double)_maxTilesY * 0.35)
			rockLayer -= 1.0;

		_rockLayerCache[globalX] = rockLayer;
		return rockLayer;
	}

	// Markov 链群系转移权重
	// 索引顺序: Forest=0, Snow=1, Jungle=2, Desert=3, Beach=4, Ocean=5, Corruption=6, Crimson=7
	// Granite/Marble 不作为独立地表群系，由岩石层叠加逻辑处理
	private static readonly int[] _biomeInitialWeights = { 40, 15, 15, 15, 0, 0, 8, 7 };
	private static readonly int[,] _biomeTransitionWeights = {
		//              Forest  Snow  Jungle  Desert  Beach  Ocean  Corruption  Crimson
		/* Forest     */ { 25,   12,   12,     12,     0,     8,     8,          8      },
		/* Snow       */ { 25,   8,    5,      5,      0,     8,     8,          8      },
		/* Jungle     */ { 25,   5,    8,      5,      0,     8,     8,          8      },
		/* Desert     */ { 25,   5,    5,      8,      0,     8,     8,          8      },
		/* Beach      */ { 30,   10,   12,     12,     0,     0,     8,          8      },
		/* Ocean      */ { 0,    0,    0,      0,      100,   0,     0,          0      }, // Ocean 后必定接 Beach
		/* Corruption */ { 25,   10,   10,     10,     0,     8,     0,          0      }, // Corruption 与 Crimson 不接壤
		/* Crimson    */ { 25,   10,   10,     10,     0,     8,     0,          0      }, // Crimson 与 Corruption 不接壤
	};
	private static readonly BiomeType[] _surfaceBiomeTypes = {
		BiomeType.Forest, BiomeType.Snow, BiomeType.Jungle, BiomeType.Desert,
		BiomeType.Beach, BiomeType.Ocean, BiomeType.Corruption, BiomeType.Crimson
	};

	/// <summary>
	/// 获取指定全局 X 坐标的群系类型。
	/// 使用 Markov 链分配群系区域，确保群系过渡自然。
	/// Ocean 后必定接 Beach（成对完整出现），Corruption 与 Crimson 不接壤。
	/// Granite/Marble 不作为独立地表群系，由岩石层叠加逻辑处理。
	/// </summary>
	internal BiomeType GetBiome(long globalX)
	{
		long regionIdx = GetBiomeRegionIndex(globalX);
		if (_biomeRegionTypeCache.TryGetValue(regionIdx, out BiomeType cached))
			return cached;
		BiomeType type = ComputeBiomeForRegion(regionIdx);
		_biomeRegionTypeCache[regionIdx] = type;
		return type;
	}

	private BiomeType ComputeBiomeForRegion(long regionIdx)
	{
		if (regionIdx == 0)
			return PickWeightedBiome(_biomeInitialWeights, regionIdx, 700);

		// 获取前一个区域的群系（递归但带缓存，实际为顺序计算）
		BiomeType prevBiome;
		if (!_biomeRegionTypeCache.TryGetValue(regionIdx - 1, out prevBiome))
			prevBiome = ComputeBiomeForRegion(regionIdx - 1);

		int prevIdx = Array.IndexOf(_surfaceBiomeTypes, prevBiome);
		if (prevIdx < 0)
			return PickWeightedBiome(_biomeInitialWeights, regionIdx, 700);

		// 提取转移权重行
		int[] weights = new int[_surfaceBiomeTypes.Length];
		for (int i = 0; i < weights.Length; i++)
			weights[i] = _biomeTransitionWeights[prevIdx, i];
		return PickWeightedBiome(weights, regionIdx, 700);
	}

	private BiomeType PickWeightedBiome(int[] weights, long regionIdx, int hashSeed)
	{
		int totalWeight = 0;
		for (int i = 0; i < weights.Length; i++)
			totalWeight += weights[i];
		if (totalWeight <= 0)
			return BiomeType.Forest;
		int roll = HashRange(regionIdx, hashSeed, 0, totalWeight);
		int cumulative = 0;
		for (int i = 0; i < weights.Length; i++)
		{
			cumulative += weights[i];
			if (roll < cumulative)
				return _surfaceBiomeTypes[i];
		}
		return _surfaceBiomeTypes[0];
	}

	/// <summary>
	/// 获取群系过渡因子（0=边缘，1=核心）。
	/// 在群系区域边界附近返回较小值。
	/// </summary>
	internal double GetBiomeTransitionFactor(long globalX)
	{
		long regionIdx = GetBiomeRegionIndex(globalX);
		long regionStart = GetBiomeRegionStartX(regionIdx);
		long regionEnd = GetBiomeRegionStartX(regionIdx + 1);
		long regionWidth = regionEnd - regionStart;

		// 过渡区域宽度为群系区域宽度的 15%
		long transitionWidth = Math.Max(regionWidth / 7, 5);
		long distFromStart = globalX - regionStart;
		long distFromEnd = regionEnd - globalX;

		double factor = 1.0;
		if (distFromStart < transitionWidth)
			factor = Math.Min(factor, (double)distFromStart / transitionWidth);
		if (distFromEnd < transitionWidth)
			factor = Math.Min(factor, (double)distFromEnd / transitionWidth);

		return Math.Clamp(factor, 0.0, 1.0);
	}

	/// <summary>
	/// 获取地狱层地表高度。
	/// </summary>
	internal double GetHellSurface(long globalX)
	{
		// 原版地狱层在 maxTilesY 底部附近
		return _maxTilesY - 200 + HashRange(globalX, 600, -10, 11);
	}

	
	private long GetBiomeRegionIndex(long globalX)
	{
		// 群系区域比段大，每个区域包含多个段
		// 使用段索引除以平均区域大小来近似
		long segIdx = GetSegmentIndex(globalX);
		long regionIdx = 0;
		long currentSeg = 0;

		while (currentSeg <= segIdx)
		{
			int regionSize = HashRange(regionIdx, 501, 3, 8); // 每个区域3-7个段
			if (currentSeg + regionSize > segIdx)
				return regionIdx;
			currentSeg += regionSize;
			regionIdx++;
		}
		return regionIdx;
	}

	private long GetBiomeRegionStartX(long regionIndex)
	{
		if (_biomeRegionStartCache.TryGetValue(regionIndex, out long cached))
			return cached;

		long x = 0;
		for (long i = 0; i < regionIndex; i++)
		{
			int regionSize = HashRange(i, 501, 3, 8);
			long segStart = GetSegmentStartX((int)i * regionSize); // 近似
			x = segStart;
		}

		_biomeRegionStartCache[regionIndex] = x;
		return x;
	}

	// ============================================================
	// FillColumn — 移植自 TerrainPass.FillColumn
	// ============================================================

	private void FillColumn(ChunkData chunk, int localX, int chunkStartY, int chunkHeight,
		long globalX, double worldSurface, double rockLayer)
	{
		for (int y = 0; y < chunkHeight; y++)
		{
			int globalY = chunkStartY + y;
			Tile tile = Main.tile[localX, globalY]; // 注意：这里使用全局坐标

			tile.TileFrameX = -1;
			tile.TileFrameY = -1;

			if (globalY < (int)worldSurface)
			{
				tile.HasTile = false;
			}
			else if (globalY < (int)rockLayer)
			{
				tile.HasTile = true;
				tile.TileType = TileID.Dirt;
			}
			else
			{
				tile.HasTile = true;
				tile.TileType = TileID.Stone;
			}
		}
	}

	// ============================================================
	// ApplyTileRunner — 移植自 WorldGen.TileRunner
	// ============================================================

	internal void ApplyTileRunner(ChunkData chunk, int startX, int startY, int strength, int steps,
		int tileType, ChunkGeometry geometry, bool addTile, bool overRide)
	{
		// 移植自 WorldGen.TileRunner 的核心逻辑
		double x = startX;
		double y = startY;
		double currentStrength = strength;

		for (int i = 0; i < steps; i++)
		{
			// 确定性随机方向
			double dirX = HashRange((long)startX * 100 + i, 700, -100, 101) / 100.0;
			double dirY = HashRange((long)startY * 100 + i, 701, -100, 101) / 100.0;

			// 原版：x += genRand.Next(-100, 101) / 100.0 * 2.0;
			x += dirX * 2.0;
			y += dirY * 2.0;

			int ix = (int)x;
			int iy = (int)y;
			int radius = (int)(currentStrength / 2.0);

			for (int dx = -radius; dx <= radius; dx++)
			{
				for (int dy = -radius; dy <= radius; dy++)
				{
					int tx = ix + dx;
					int ty = iy + dy;

					if (dx * dx + dy * dy <= radius * radius)
					{
						if (tx < 0 || tx >= geometry.Width || ty < 0 || ty >= Main.maxTilesY)
							continue;

						Tile tile = Main.tile[tx, ty];
						if (tileType >= 0)
						{
							if (addTile || tile.HasTile)
							{
								if (overRide || tile.TileType != tileType)
								{
									tile.HasTile = true;
									tile.TileType = (ushort)tileType;
								}
							}
						}
						else if (tileType == -1)
						{
							tile.HasTile = false;
						}
						else if (tileType == -2)
						{
							tile.HasTile = false;
							tile.LiquidType = LiquidID.Water;
							tile.LiquidAmount = 255;
						}
					}
				}
			}

			// 强度衰减
			currentStrength += HashRange((long)startX * 100 + i, 702, -1, 2);
			if (currentStrength < 1.0) currentStrength = 1.0;
		}
	}

	/// <summary>
	/// Deterministic UnifiedRandom wrapper that uses ctx.HashRange internally.
	/// Allows passing to vanilla methods that require UnifiedRandom (e.g. RandomizeBackgrounds).
	/// </summary>
	internal class DeterministicRandom : UnifiedRandom
	{
		private readonly ChunkGenContext _ctx;
		private readonly int _salt;
		private long _counter;

		public DeterministicRandom(ChunkGenContext ctx, int salt)
		{
			_ctx = ctx;
			_salt = salt;
			_counter = 0;
		}

		public override double Sample()
		{
			return _ctx.HashRange(_counter++, _salt, 0, int.MaxValue) / (double)int.MaxValue;
		}
	}
}
