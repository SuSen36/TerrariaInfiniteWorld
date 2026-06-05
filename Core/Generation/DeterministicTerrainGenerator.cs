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
	private readonly Dictionary<long, long> _segmentStartCache = new();
	private readonly Dictionary<long, long> _biomeRegionStartCache = new();
	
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
		AddChunkGenPass("Dunes", 239.7913, PassDunes);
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
		AddChunkGenPass("Lakes", 12.1766, PassLakes);
		AddChunkGenPass("Dungeon", 477.1963, PassDungeon);
		AddChunkGenPass("Slush", 55.1857, PassSlush);
		AddChunkGenPass("Mountain Caves", 11.4819, PassMountainCaves);
		AddChunkGenPass("Beaches", 7.8287, PassBeaches);
		AddChunkGenPass("Gems", 895.426, PassGems);
		AddChunkGenPass("Gravitating Sand", 933.5295, PassGravitatingSand);
		AddChunkGenPass("Create Ocean Caves", 1f, PassCreateOceanCaves);
		AddChunkGenPass("Shimmer", 1f, PassShimmer);
		AddChunkGenPass("Clean Up Dirt", 697.0276, PassCleanUpDirt);
		AddChunkGenPass("Pyramids", 6.6884f, PassPyramids);
		AddChunkGenPass("Dirt Rock Wall Runner", 24.7648f, PassDirtRockWallRunner);
		AddChunkGenPass("Living Trees", 4.937f, PassLivingTrees);
		AddChunkGenPass("Wood Tree Walls", 76.8709f, PassWoodTreeWalls);
		AddChunkGenPass("Altars", 72.6607f, PassAltars);
		AddChunkGenPass("Wet Jungle", 23.492f, PassWetJungle);
		AddChunkGenPass("Jungle Temple", 595.8422f, PassJungleTemple);
		AddChunkGenPass("Hives", 371.392f, PassHives);
		AddChunkGenPass("Jungle Chests", 0.5896f, PassJungleChests);
		AddChunkGenPass("Settle Liquids", 9398.525f, PassSettleLiquids);
		AddChunkGenPass("Remove Water From Sand", 22.0898f, PassRemoveWaterFromSand);
		AddChunkGenPass("Oasis", 1f, PassOasis);
		AddChunkGenPass("Shell Piles", 1f, PassShellPiles);
		AddChunkGenPass("Smooth World", 5841.608, PassSmoothWorld);
		AddChunkGenPass("Waterfalls", 4118.666f, PassWaterfalls);
		AddChunkGenPass("Ice", 163.0777f, PassIce);
		AddChunkGenPass("Wall Variety", 5264.0215f, PassWallVariety);
		AddChunkGenPass("Life Crystals", 2.7582f, PassLifeCrystals);
		AddChunkGenPass("Statues", 64.5737, PassStatues);
		AddChunkGenPass("Buried Chests", 1102.5532f, PassBuriedChests);
		AddChunkGenPass("Surface Chests", 12.8337f, PassSurfaceChests);
		AddChunkGenPass("Jungle Chests Placement", 1.3546f, PassJungleChestsPlacement);
		AddChunkGenPass("Water Chests", 12.5981f, PassWaterChests);
		AddChunkGenPass("Spider Caves", 475.4143f, PassSpiderCaves);
		AddChunkGenPass("Gem Caves", 36.0143f, PassGemCaves);
		AddChunkGenPass("Moss", 655.8314, PassMoss);
		AddChunkGenPass("Temple", 5.6917f, PassTemple);
		AddChunkGenPass("Cave Walls", 1f, PassCaveWalls);
		AddChunkGenPass("Jungle Trees", 817.2459, PassJungleTrees);
		AddChunkGenPass("Floating Island Houses", 1.5022f, PassFloatingIslandHouses);
		AddChunkGenPass("Quick Cleanup", 1374.467f, PassQuickCleanup);
		AddChunkGenPass("Pots", 1638.6091, PassPots);
		AddChunkGenPass("Hellforge", 2.8645f, PassHellforge);
		AddChunkGenPass("Spreading Grass", 127.7581, PassSpreadingGrass);
		AddChunkGenPass("Surface Ore and Stone", 1f, PassSurfaceOreAndStone);
		AddChunkGenPass("Place Fallen Log", 17.3377f, PassPlaceFallenLog);
		AddChunkGenPass("Traps", 562.9085f, PassTraps);
		AddChunkGenPass("Piles", 288.3675f, PassPiles);
		AddChunkGenPass("Spawn Point", 0.012f, PassSpawnPoint);
		AddChunkGenPass("Grass Wall", 604.9992f, PassGrassWall);
		AddChunkGenPass("Guide", 0.016f, PassGuide);
		AddChunkGenPass("Sunflowers", 4.1757f, PassSunflowers);
		AddChunkGenPass("Planting Trees", 325.0993, PassPlantingTrees);
		AddChunkGenPass("Herbs", 120.1871f, PassHerbs);
		AddChunkGenPass("Dye Plants", 226.6394f, PassDyePlants);
		AddChunkGenPass("Webs And Honey", 608.9524f, PassWebsAndHoney);
		AddChunkGenPass("Weeds", 187.9759, PassWeeds);
		AddChunkGenPass("Glowing Mushrooms and Jungle Plants", 686.4958, PassGlowingMushroomsAndJunglePlants);
		AddChunkGenPass("Jungle Plants", 1295.0378f, PassJunglePlants);
		AddChunkGenPass("Vines", 1132.5549, PassVines);
		AddChunkGenPass("Flowers", 16.7723, PassFlowers);
		AddChunkGenPass("Mushrooms", 0.2294, PassMushrooms);
		AddChunkGenPass("Gems In Ice Biome", 10.3092, PassGemsInIceBiome);
		AddChunkGenPass("Random Gems", 18.4925, PassRandomGems);
		AddChunkGenPass("Moss Grass", 687.742, PassMossGrass);
		AddChunkGenPass("Muds Walls In Jungle", 89.7739f, PassMudsWallsInJungle);
		AddChunkGenPass("Larva", 0.2074f, PassLarva);
		AddChunkGenPass("Settle Liquids Again", 7073.647f, PassSettleLiquidsAgain);
		AddChunkGenPass("Cactus, Palm Trees, & Coral", 31.6349, PassCactusPalmTreesAndCoral);
		AddChunkGenPass("Tile Cleanup", 1896.7603, PassTileCleanup);
		AddChunkGenPass("Lihzahrd Altars", 0.0071f, PassLihzahrdAltars);
		AddChunkGenPass("Micro Biomes", 3547.4304f, PassMicroBiomes);
		AddChunkGenPass("Water Plants", 1f, PassWaterPlants);
		AddChunkGenPass("Stalac", 1180.9058f, PassStalac);
		AddChunkGenPass("Remove Broken Traps", 1293.4247f, PassRemoveBrokenTraps);
		AddChunkGenPass("Final Cleanup", 2080.294, PassFinalCleanup);
	}

	/// <summary>参考 <c>WorldGen.AddGenerationPass</c>，注册到字典。</summary>
	private void AddChunkGenPass(string name, double weight, Action<ChunkGenContext> method)
	{
		_vanillaChunkGenPasses.Add(name, new ChunkGenPassLegacy(name, weight, method));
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
		foreach (ChunkGenPass pass in _passes)
		{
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
		if (ctx.HashRange(0, 4866, 0, 2) == 0)
		{
			GenVars.crimsonLeft = false;
		}
		else
		{
			GenVars.crimsonLeft = true;
		}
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
		List<int> list = new List<int> { 274, 220, 112, 218, 3019 };
		if (remixWorldGen)
		{
			list = new List<int> { 274, 220, 683, 218, 3019 };
		}
		List<int> list2 = new List<int>();
		int shuffleIdx = 0;
		while (list.Count > 0)
		{
			int index = ctx.HashRange(shuffleIdx, 4867, 0, list.Count);
			int item = list[index];
			list2.Add(item);
			list.RemoveAt(index);
			shuffleIdx++;
		}
		GenVars.hellChestItem = list2.ToArray();
		int num = 86400;
		Main.slimeRainTime = -ctx.HashRange(0, 4868, num * 2, num * 3);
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
				double num2 = 1.0 - (double)ctx.HashRange(0, 4877, 20, 35) * 0.01;
				GenVars.jungleOriginX = (int)((double)Main.maxTilesX * num2);
			}
			else
			{
				double num3 = (double)ctx.HashRange(0, 4878, 20, 35) * 0.01;
				GenVars.jungleOriginX = (int)((double)Main.maxTilesX * num3);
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
				double num4 = 1.0 - (double)ctx.HashRange(0, 4879, minValue, maxValue) * 0.01;
				GenVars.jungleOriginX = (int)((double)Main.maxTilesX * num4);
			}
			else
			{
				double num5 = (double)ctx.HashRange(0, 4880, minValue, maxValue) * 0.01;
				GenVars.jungleOriginX = (int)((double)Main.maxTilesX * num5);
			}
		}
		int num6 = ctx.HashRange(0, 4881, 0, Main.maxTilesX);
		if (drunkWorldGen)
		{
			GenVars.dungeonSide *= -1;
		}
		if (GenVars.dungeonSide == 1)
		{
			while ((double)num6 < (double)Main.maxTilesX * 0.6 || (double)num6 > (double)Main.maxTilesX * 0.75)
			{
				num6 = ctx.HashRange(num6, 4882, 0, Main.maxTilesX);
			}
		}
		else
		{
			while ((double)num6 < (double)Main.maxTilesX * 0.25 || (double)num6 > (double)Main.maxTilesX * 0.4)
			{
				num6 = ctx.HashRange(num6, 4883, 0, Main.maxTilesX);
			}
		}
		if (drunkWorldGen)
		{
			GenVars.dungeonSide *= -1;
		}
		int num7 = ctx.HashRange(0, 4884, 50, 90);
		double num8 = (double)Main.maxTilesX / 4200.0;
		num7 += (int)((double)ctx.HashRange(0, 4885, 20, 40) * num8);
		num7 += (int)((double)ctx.HashRange(0, 4886, 20, 40) * num8);
		int num9 = num6 - num7;
		num7 = ctx.HashRange(0, 4887, 50, 90);
		num7 += (int)((double)ctx.HashRange(0, 4888, 20, 40) * num8);
		num7 += (int)((double)ctx.HashRange(0, 4889, 20, 40) * num8);
		int num10 = num6 + num7;
		if (num9 < 0)
		{
			num9 = 0;
		}
		if (num10 > Main.maxTilesX)
		{
			num10 = Main.maxTilesX;
		}
		GenVars.snowOriginLeft = num9;
		GenVars.snowOriginRight = num10;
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
		int num11 = 50;
		if (GenVars.dungeonSide == -1)
		{
			GenVars.dungeonLocation = ctx.HashRange(0, 4892, GenVars.leftBeachEnd + num11, (int)((double)Main.maxTilesX * 0.2));
		}
		else
		{
			GenVars.dungeonLocation = ctx.HashRange(0, 4893, (int)((double)Main.maxTilesX * 0.8), GenVars.rightBeachStart - num11);
		}
		int num12 = 0;
		if (Main.maxTilesX >= 8400)
		{
			num12 = 2;
		}
		else if (Main.maxTilesX >= 6400)
		{
			num12 = 1;
		}
		GenVars.extraBastStatueCountMax = 2 + num12;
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
		// TODO: 原版使用 passConfig.Get<WorldGenRange>("Count") 按 WorldWidth 缩放，默认 Min=1, Max=2
		int duneCount = ctx.HashRange(0, 5500, 1, 3);
		// TODO: 原版使用 passConfig.Get<double>("ChanceOfPyramid")，默认 0.8
		double chanceOfPyramid = 0.8;
		if (drunkWorldGen)
		{
			chanceOfPyramid = 1.0;
		}
		double worldScale = (double)Main.maxTilesX / 4200.0;
		GenVars.PyrX = new int[duneCount + 3];
		GenVars.PyrY = new int[duneCount + 3];
		DunesBiome dunesBiome = GenVars.configuration.CreateBiome<DunesBiome>();
		for (int i = 0; i < duneCount; i++)
		{
			Point dunePoint = Point.Zero;
			bool validLocation = false;
			int attempts = 0;
			while (!validLocation)
			{
				dunePoint = RandomWorldPoint(0, 500, 0, 500);
				bool tooCloseToJungle = Math.Abs(dunePoint.X - GenVars.jungleOriginX) < (int)(600.0 * worldScale);
				bool tooCloseToCenter = Math.Abs(dunePoint.X - Main.maxTilesX / 2) < 300;
				bool tooCloseToSnow = dunePoint.X > GenVars.snowOriginLeft - 300 && dunePoint.X < GenVars.snowOriginRight + 300;
				attempts++;
				if (attempts >= Main.maxTilesX)
				{
					tooCloseToJungle = false;
				}
				if (attempts >= Main.maxTilesX * 2)
				{
					tooCloseToSnow = false;
				}
				validLocation = !(tooCloseToJungle || tooCloseToCenter || tooCloseToSnow);
			}
			dunesBiome.Place(dunePoint, GenVars.structures);
			if (ctx.HashRange(i, 4783, 0, 1000000) / 1000000.0 <= chanceOfPyramid)
			{
				int pyramidX = ctx.HashRange(i, 4784, dunePoint.X - 200, dunePoint.X + 200);
				for (int j = 0; j < Main.maxTilesY; j++)
				{
					if (Main.tile[pyramidX, j].HasTile)
					{
						GenVars.PyrX[GenVars.numPyr] = pyramidX;
						GenVars.PyrY[GenVars.numPyr] = j + 20;
						GenVars.numPyr++;
						break;
					}
				}
			}
		}
	}

	// REVIEW: ctx.Geometry.Width → Main.maxTilesX for world-scale calculations (vanilla: WorldGen.AddGenPasses "Ocean Sand")
	private void PassOceanSand(ChunkGenContext ctx)
	{
		for (int i = 0; i < 3; i++)
		{
			int sandCenterX = ctx.HashRange(i, 4785, 0, Main.maxTilesX);
			while ((double)sandCenterX > (double)Main.maxTilesX * 0.4 && (double)sandCenterX < (double)Main.maxTilesX * 0.6)
			{
				sandCenterX = ctx.HashRange(i * 100, 4786, 0, Main.maxTilesX);
			}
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
			int caveX = ctx.HashRange(i, 4810, 0, Main.maxTilesX);
			while (((double)caveX > (double)Main.maxTilesX * 0.45 && (double)caveX < (double)Main.maxTilesX * 0.55) || caveX < GenVars.leftBeachEnd + 20 || caveX > GenVars.rightBeachStart - 20)
			{
				caveX = ctx.HashRange(i * 100, 4811, 0, Main.maxTilesX);
			}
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
			int caveX = ctx.HashRange(k, 4815, 0, Main.maxTilesX);
			while (((double)caveX > (double)Main.maxTilesX * 0.43 && (double)caveX < (double)Main.maxTilesX * 0.5700000000000001) || caveX < GenVars.leftBeachEnd + 20 || caveX > GenVars.rightBeachStart - 20)
			{
				caveX = ctx.HashRange(k * 100, 4816, 0, Main.maxTilesX);
			}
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
			int caveX = ctx.HashRange(m, 4820, 0, Main.maxTilesX);
			while (((double)caveX > (double)Main.maxTilesX * 0.4 && (double)caveX < (double)Main.maxTilesX * 0.6) || caveX < GenVars.leftBeachEnd + 20 || caveX > GenVars.rightBeachStart - 20)
			{
				caveX = ctx.HashRange(m * 100, 4821, 0, Main.maxTilesX);
			}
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
			int caveX = ctx.HashRange(fi, 4799, 0, Main.maxTilesX);
			while (((double)caveX > (double)Main.maxTilesX * 0.4 && (double)caveX < (double)Main.maxTilesX * 0.6) || caveX < GenVars.leftBeachEnd + 20 || caveX > GenVars.rightBeachStart - 20)
			{
				caveX = ctx.HashRange(fi * 100, 4800, 0, Main.maxTilesX);
			}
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
		int num = GenVars.lavaLine - ctx.HashRange(0, 4846, 160, 200);
		int num2 = GenVars.lavaLine;
		if (remixWorldGen)
		{
			num2 = Main.maxTilesY - 250;
			num = num2 - ctx.HashRange(0, 4847, 160, 200);
		}
		int num3 = GenVars.snowOriginLeft;
		int num4 = GenVars.snowOriginRight;
		int num5 = 10;
		for (int i = 0; i <= num2 - 140; i++)
		{
			num3 += ctx.HashRange(i, 4848, -4, 4);
			num4 += ctx.HashRange(i, 4849, -3, 5);
			if (i > 0)
			{
				num3 = (num3 + GenVars.snowMinX[i - 1]) / 2;
				num4 = (num4 + GenVars.snowMaxX[i - 1]) / 2;
			}
			if (GenVars.dungeonSide > 0)
			{
				if (ctx.HashRange(i, 4850, 0, 4) == 0)
				{
					num3++;
					num4++;
				}
			}
			else if (ctx.HashRange(i, 4851, 0, 4) == 0)
			{
				num3--;
				num4--;
			}
			GenVars.snowMinX[i] = num3;
			GenVars.snowMaxX[i] = num4;
			for (int j = num3; j < num4; j++)
			{
				if (i < num)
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
					num5 += ctx.HashRange(i * 1000 + j, 4858, -3, 4);
					if (ctx.HashRange(i * 1000 + j, 4859, 0, 3) == 0)
					{
						num5 += ctx.HashRange(i * 1000 + j, 4860, -4, 5);
						if (ctx.HashRange(i * 1000 + j, 4861, 0, 3) == 0)
						{
							num5 += ctx.HashRange(i * 1000 + j, 4862, -6, 7);
						}
					}
					if (num5 < 0)
					{
						num5 = ctx.HashRange(i * 1000 + j, 4863, 0, 3);
					}
					else if (num5 > 50)
					{
						num5 = 50 - ctx.HashRange(i * 1000 + j, 4864, 0, 3);
					}
					for (int k = i; k < i + num5; k++)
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
		int num = ctx.HashRange(0, 4933, (int)(400.0 * worldScale), (int)(600.0 * worldScale));
		int num2 = (int)(25.0 * worldScale);
		x = Utils.Clamp(x, GenVars.leftBeachEnd + num / 2 + num2, GenVars.rightBeachStart - num / 2 - num2);
		GenVars.mudWall = true;
		WorldGenHelper.TileRunner(ctx, x, y, num, 10000, 59, addTile: false, 0.0, -20.0, noYChange: true);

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
		int num = 0;
		int num2 = GenVars.dungeonSide;
		int num3 = Main.maxTilesX / 2;
		int num4 = ctx.HashRange(0, 4894, 0, num3) / 8;
		num4 += num3 / 8;
		int num5 = num3 + num4 * -num2;
		int num6 = 0;
		DesertBiome desertBiome = GenVars.configuration.CreateBiome<DesertBiome>();
		while (!desertBiome.Place(new Point(num5, (int)GenVars.worldSurfaceHigh + 25), GenVars.structures))
		{
			num4 = ctx.HashRange(num6, 4895, 0, num3) / 2;
			num4 += num3 / 8;
			num4 += ctx.HashRange(num6, 4896, 0, Math.Max(1, num6 / 12));
			num5 = num3 + num4 * -num2;
			if (++num6 > Main.maxTilesX / 4)
			{
				num2 *= -1;
				num6 = 0;
				num++;
				if (num >= 2)
				{
					GenVars.skipDesertTileCheck = true;
				}
			}
		}
		if (remixWorldGen)
		{
			for (int x = 50; x < Main.maxTilesX - 50; x++)
			{
				long globalX = ctx.ChunkStartX + x;
				for (int j = (int)Main.rockLayer + ctx.HashRange(globalX, 4340, -1, 2); j < Main.maxTilesY - 50; j++)
				{
					if ((Main.tile[x, j].TileType == TileID.Sandstone || Main.tile[x, j].TileType == TileID.HardenedSand || Main.tile[x, j].TileType == TileID.Sand) && !WorldGenHelper.SolidTile(ctx, x, j - 1))
					{
						int sandDepth = ctx.HashRange(globalX * 10000 + j, 4341, 4, 7);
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
		int num = (int)((double)Main.maxTilesX * 0.0008);
		int num2 = 0;
		double num3 = num + GenVars.skyLakes;
		for (int i = 0; (double)i < num3; i++)
		{
			int num4 = Main.maxTilesX;
			while (--num4 > 0)
			{
				bool flag = true;
				int num5 = ctx.HashRange(i * 100, 4897, (int)((double)Main.maxTilesX * 0.1), (int)((double)Main.maxTilesX * 0.9));
				while (num5 > Main.maxTilesX / 2 - 150 && num5 < Main.maxTilesX / 2 + 150)
				{
					num5 = ctx.HashRange(i * 100 + num4, 4898, (int)((double)Main.maxTilesX * 0.1), (int)((double)Main.maxTilesX * 0.9));
				}
				for (int j = 0; j < GenVars.numIslandHouses; j++)
				{
					if (num5 > GenVars.floatingIslandHouseX[j] - 180 && num5 < GenVars.floatingIslandHouseX[j] + 180)
					{
						flag = false;
						break;
					}
				}
				if (flag)
				{
					flag = false;
					int num6 = 0;
					for (int k = 200; (double)k < Main.worldSurface; k++)
					{
						if (Main.tile[num5, k].HasTile)
						{
							num6 = k;
							flag = true;
							break;
						}
					}
					if (flag)
					{
						int num7 = 0;
						num4 = -1;
						int val = ctx.HashRange(i * 100 + num5, 4899, 90, num6 - 100);
						val = Math.Min(val, (int)GenVars.worldSurfaceLow - 50);
						if (num2 >= num)
						{
							GenVars.skyLake[GenVars.numIslandHouses] = true;
							CloudLake(num5, val);
						}
						else
						{
							GenVars.skyLake[GenVars.numIslandHouses] = false;
							if (drunkWorldGen && !remixWorldGen)
							{
								if (ctx.HashRange(i * 100 + num5, 4900, 0, 2) == 0)
								{
									num7 = 3;
									SnowCloudIsland(num5, val);
								}
								else
								{
									num7 = 1;
									DesertCloudIsland(num5, val);
								}
							}
							else
							{
								if (remixWorldGen && drunkWorldGen)
								{
									num7 = ((GenVars.crimsonLeft && num5 < Main.maxTilesX / 2) ? 5 : ((GenVars.crimsonLeft || num5 <= Main.maxTilesX / 2) ? 4 : 5));
								}
								else if (getGoodWorldGen || remixWorldGen)
								{
									num7 = ((!crimson) ? 4 : 5);
								}
								else if (Main.tenthAnniversaryWorld)
								{
									num7 = 6;
								}
								CloudIsland(num5, val);
							}
						}
						GenVars.floatingIslandHouseX[GenVars.numIslandHouses] = num5;
						GenVars.floatingIslandHouseY[GenVars.numIslandHouses] = val;
						GenVars.floatingIslandStyle[GenVars.numIslandHouses] = num7;
						GenVars.numIslandHouses++;
						num2++;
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
		double num = (double)Main.maxTilesX / 700.0;
		if (num > (double)GenVars.maxMushroomBiomes)
		{
			num = GenVars.maxMushroomBiomes;
		}
		for (int k = 0; (double)k < num; k++)
		{
			int num2 = 0;
			bool flag = true;
			while (flag)
			{
				int num3 = ctx.HashRange(k * 100 + num2, 4351, (int)((double)Main.maxTilesX * 0.2), (int)((double)Main.maxTilesX * 0.8));
				if (num2 > Main.maxTilesX / 4)
				{
					num3 = ctx.HashRange(k * 100 + num2, 4352, (int)((double)Main.maxTilesX * 0.25), (int)((double)Main.maxTilesX * 0.975));
				}
				int num4 = ((!remixWorldGen) ? ctx.HashRange(k * 100 + num2, 4353, (int)Main.rockLayer + 50, Main.maxTilesY - 300) : ctx.HashRange(k * 100 + num2, 4354, (int)Main.worldSurface + 50, (int)Main.rockLayer - 50));
				flag = false;
				int num5 = 100;
				int num6 = 500;
				for (int l = num3 - num5; l < num3 + num5; l += 3)
				{
					for (int m = num4 - num5; m < num4 + num5; m += 3)
					{
						if (WorldGenHelper.InWorld(ctx, l, m))
						{
							if (Main.tile[l, m].TileType == TileID.SnowBlock || Main.tile[l, m].TileType == TileID.IceBlock || Main.tile[l, m].TileType == TileID.BreakableIce || Main.tile[l, m].TileType == TileID.JungleGrass || Main.tile[l, m].TileType == TileID.Granite || Main.tile[l, m].TileType == TileID.Marble)
							{
								flag = true;
								break;
							}
							if (GenVars.UndergroundDesertLocation.Contains(new Point(l, m)))
							{
								flag = true;
								break;
							}
						}
						else
						{
							flag = true;
						}
					}
				}
				if (!flag)
				{
					for (int n = 0; n < GenVars.numMushroomBiomes; n++)
					{
						if (Vector2D.Distance(GenVars.mushroomBiomesPosition[n].ToVector2D(), new Vector2D((double)num3, (double)num4)) < (double)num6)
						{
							flag = true;
						}
					}
				}
				if (!flag && GenVars.numMushroomBiomes < GenVars.maxMushroomBiomes)
				{
					WorldGenHelper.ShroomPatch(ctx, num3, num4);
					for (int num7 = 0; num7 < 5; num7++)
					{
						int i2 = num3 + ctx.HashRange(k * 100 + num7, 4355, -40, 41);
						int j2 = num4 + ctx.HashRange(k * 100 + num7, 4356, -40, 41);
						WorldGenHelper.ShroomPatch(ctx, i2, j2);
					}
					GenVars.mushroomBiomesPosition[GenVars.numMushroomBiomes].X = num3;
					GenVars.mushroomBiomesPosition[GenVars.numMushroomBiomes].Y = num4;
					GenVars.numMushroomBiomes++;
				}
				num2++;
				if (num2 > Main.maxTilesX / 2)
				{
					break;
				}
			}
		}
		for (int num8 = 0; num8 < ctx.Geometry.Width; num8++)
		{
			for (int num9 = (int)Main.worldSurface; num9 < Main.maxTilesY; num9++)
			{
				if (WorldGenHelper.InWorld(ctx, num8, num9, 50) && Main.tile[num8, num9].HasTile)
				{
					grassSpread = 0;
					WorldGenHelper.SpreadGrass(ctx, num8, num9, 59, 70, repeat: false);
				}
			}
		}
		for (int num10 = 0; num10 < ctx.Geometry.Width; num10++)
		{
			long globalX2 = ctx.ChunkStartX + num10;
			for (int num11 = (int)Main.worldSurface; num11 < Main.maxTilesY; num11++)
			{
				if (Main.tile[num10, num11].HasTile && Main.tile[num10, num11].TileType == TileID.MushroomGrass)
				{
					int type = 59;
					for (int num12 = num10 - 1; num12 <= num10 + 1; num12++)
					{
						for (int num13 = num11 - 1; num13 <= num11 + 1; num13++)
						{
							if (Main.tile[num12, num13].HasTile)
							{
								if (!Main.tile[num12 - 1, num13].HasTile && !Main.tile[num12 + 1, num13].HasTile)
								{
									WorldGenHelper.KillTile(ctx, num12, num13);
								}
								else if (!Main.tile[num12, num13 - 1].HasTile && !Main.tile[num12, num13 + 1].HasTile)
								{
									WorldGenHelper.KillTile(ctx, num12, num13);
								}
							}
							else if (Main.tile[num12 - 1, num13].HasTile && Main.tile[num12 + 1, num13].HasTile)
							{
								WorldGenHelper.PlaceTile(ctx, num12, num13, type);
								if (Main.tile[num12 - 1, num11].TileType == TileID.MushroomGrass)
								{
									Main.tile[num12 - 1, num11].TileType = TileID.Mud;
								}
								if (Main.tile[num12 + 1, num11].TileType == TileID.MushroomGrass)
								{
									Main.tile[num12 + 1, num11].TileType = TileID.Mud;
								}
							}
							else if (Main.tile[num12, num13 - 1].HasTile && Main.tile[num12, num13 + 1].HasTile)
							{
								WorldGenHelper.PlaceTile(ctx, num12, num13, type);
								if (Main.tile[num12, num11 - 1].TileType == TileID.MushroomGrass)
								{
									Main.tile[num12, num11 - 1].TileType = TileID.Mud;
								}
								if (Main.tile[num12, num11 + 1].TileType == TileID.MushroomGrass)
								{
									Main.tile[num12, num11 + 1].TileType = TileID.Mud;
								}
							}
						}
					}
					if (ctx.HashRange(globalX2 * 10000 + num11, 4357, 0, 4) == 0)
					{
						int mx = num10 + ctx.HashRange(globalX2 * 10000 + num11, 4358, -20, 21);
						int my = num11 + ctx.HashRange(globalX2 * 10000 + num11, 4359, -20, 21);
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
		int num = ctx.HashRange(0, 5501, 4, 9);
		double num2 = (double)(Main.maxTilesX - 160) / (double)num;
		MarbleBiome marbleBiome = GenVars.configuration.CreateBiome<MarbleBiome>();
		int num3 = 0;
		int num4 = 0;
		while (num4 < num)
		{
			double num5 = (double)num4 / (double)num;
			Point val = RandomRectanglePoint((int)(num5 * (double)(Main.maxTilesX - 160)) + 80, (int)GenVars.rockLayer + 20, (int)num2, Main.maxTilesY - ((int)GenVars.rockLayer + 40) - 200);
			if (remixWorldGen)
			{
				val = RandomRectanglePoint((int)(num5 * (double)(Main.maxTilesX - 160)) + 80, (int)GenVars.worldSurface + 100, (int)num2, (int)GenVars.rockLayer - (int)GenVars.worldSurface - 100);
			}
			while ((double)val.X > (double)Main.maxTilesX * 0.45 && (double)val.X < (double)Main.maxTilesX * 0.55)
			{
				val.X = ctx.HashRange(num4 * 100 + num3, 5030, beachDistance, Main.maxTilesX - beachDistance);
			}
			num3++;
			if (marbleBiome.Place(val, GenVars.structures))
			{
				num4++;
				num3 = 0;
			}
			else if (num3 > Main.maxTilesX * 10)
			{
				num = num4;
				num4++;
				num3 = 0;
			}
		}
	}

	private void PassGranite(ChunkGenContext ctx)
	{
		// TODO: 原版使用 passConfig.Get<WorldGenRange>("Count") 按 WorldWidth 缩放，默认 Min=4, Max=8
		int num = ctx.HashRange(0, 5502, 4, 9);
		double num2 = (double)(Main.maxTilesX - 200) / (double)num;
		List<Point> list = new List<Point>(num);
		int num3 = 0;
		int num4 = 0;
		while (num4 < num)
		{
			double num5 = (double)num4 / (double)num;
			Point val = RandomRectanglePoint((int)(num5 * (double)(Main.maxTilesX - 200)) + 100, (int)GenVars.rockLayer + 20, (int)num2, Main.maxTilesY - ((int)GenVars.rockLayer + 40) - 200);
			if (remixWorldGen)
			{
				val = RandomRectanglePoint((int)(num5 * (double)(Main.maxTilesX - 200)) + 100, (int)GenVars.worldSurface + 100, (int)num2, (int)GenVars.rockLayer - (int)GenVars.worldSurface - 100);
			}
			while ((double)val.X > (double)Main.maxTilesX * 0.45 && (double)val.X < (double)Main.maxTilesX * 0.55)
			{
				val.X = ctx.HashRange(num4 * 100 + num3, 5031, beachDistance, Main.maxTilesX - beachDistance);
			}
			num3++;
			if (GraniteBiome.CanPlace(val, GenVars.structures))
			{
				list.Add(val);
				num4++;
			}
			else if (num3 > Main.maxTilesX * 10)
			{
				num = num4;
				num4++;
				num3 = 0;
			}
		}
		GraniteBiome graniteBiome = GenVars.configuration.CreateBiome<GraniteBiome>();
		for (int i = 0; i < num; i++)
		{
			graniteBiome.Place(list[i], GenVars.structures);
		}
	}

	private void PassDirtToMud(ChunkGenContext ctx)
	{
		double num = (double)(Main.maxTilesX * Main.maxTilesY) * 0.001;
		for (int i = 0; (double)i < num; i++)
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
			int num = ctx.HashRange(i, 4360, 0, Main.maxTilesX);
			int num2 = ctx.HashRange(i, 4361, (int)GenVars.rockLayerHigh, Main.maxTilesY);
			if (remixWorldGen)
			{
				num2 = ctx.HashRange(i, 4362, (int)Main.worldSurface, (int)Main.rockLayer);
			}
			if (Main.tile[num, num2].WallType != WallID.Sandstone && Main.tile[num, num2].WallType != WallID.HardenedSand)
			{
				WorldGenHelper.TileRunner(ctx, num, num2, ctx.HashRange(i, 4363, 5, 12), ctx.HashRange(i, 4364, 15, 50), 123);
			}
		}
		for (int j = 0; j < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 0.0005); j++)
		{
			int num3 = ctx.HashRange(j, 4365, 0, Main.maxTilesX);
			int num4 = ctx.HashRange(j, 4366, (int)GenVars.rockLayerHigh, Main.maxTilesY);
			if (remixWorldGen)
			{
				num4 = ctx.HashRange(j, 4367, (int)Main.worldSurface, (int)Main.rockLayer);
			}
			if (Main.tile[num3, num4].WallType != WallID.Sandstone && Main.tile[num3, num4].WallType != WallID.HardenedSand)
			{
				WorldGenHelper.TileRunner(ctx, num3, num4, ctx.HashRange(j, 4368, 2, 5), ctx.HashRange(j, 4369, 2, 5), 123);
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
			for (int num = 0; num < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 2.6E-05); num++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(num, 4430, 0, 2) == 0)
					{
						GenVars.silver = 9;
					}
					else
					{
						GenVars.silver = 168;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(num, 4431, 0, Main.maxTilesX), ctx.HashRange(num, 4432, (int)Main.rockLayer - 100, Main.maxTilesY - 250), ctx.HashRange(num, 4433, 3, 6), ctx.HashRange(num, 4434, 3, 6), GenVars.silver);
			}
			for (int num2 = 0; num2 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 0.00015); num2++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(num2, 4435, 0, 2) == 0)
					{
						GenVars.silver = 9;
					}
					else
					{
						GenVars.silver = 168;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(num2, 4436, 0, Main.maxTilesX), ctx.HashRange(num2, 4437, (int)Main.worldSurface, (int)Main.rockLayer), ctx.HashRange(num2, 4438, 4, 9), ctx.HashRange(num2, 4439, 4, 8), GenVars.silver);
			}
			for (int num3 = 0; num3 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 0.00017); num3++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(num3, 4440, 0, 2) == 0)
					{
						GenVars.silver = 9;
					}
					else
					{
						GenVars.silver = 168;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(num3, 4441, 0, Main.maxTilesX), ctx.HashRange(num3, 4442, 0, (int)GenVars.worldSurfaceLow), ctx.HashRange(num3, 4443, 4, 9), ctx.HashRange(num3, 4444, 4, 8), GenVars.silver);
			}
			for (int num4 = 0; num4 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 0.00012); num4++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(num4, 4445, 0, 2) == 0)
					{
						GenVars.gold = 8;
					}
					else
					{
						GenVars.gold = 169;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(num4, 4446, 0, Main.maxTilesX), ctx.HashRange(num4, 4447, (int)Main.worldSurface, (int)Main.rockLayer), ctx.HashRange(num4, 4448, 4, 8), ctx.HashRange(num4, 4449, 4, 8), GenVars.gold);
			}
			for (int num5 = 0; num5 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 0.00012); num5++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(num5, 4450, 0, 2) == 0)
					{
						GenVars.gold = 8;
					}
					else
					{
						GenVars.gold = 169;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(num5, 4451, 0, Main.maxTilesX), ctx.HashRange(num5, 4452, 0, (int)GenVars.worldSurfaceLow - 20), ctx.HashRange(num5, 4453, 4, 8), ctx.HashRange(num5, 4454, 4, 8), GenVars.gold);
			}
			if (drunkWorldGen)
			{
				for (int num6 = 0; num6 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 2.25E-05 / 2.0); num6++)
				{
					WorldGenHelper.TileRunner(ctx, ctx.HashRange(num6, 4455, 0, Main.maxTilesX), ctx.HashRange(num6, 4456, (int)Main.rockLayer, Main.maxTilesY), ctx.HashRange(num6, 4457, 3, 6), ctx.HashRange(num6, 4458, 4, 8), 204);
				}
				for (int num7 = 0; num7 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 2.25E-05 / 2.0); num7++)
				{
					WorldGenHelper.TileRunner(ctx, ctx.HashRange(num7, 4459, 0, Main.maxTilesX), ctx.HashRange(num7, 4460, (int)Main.rockLayer, Main.maxTilesY), ctx.HashRange(num7, 4461, 3, 6), ctx.HashRange(num7, 4462, 4, 8), 22);
				}
			}
			if (crimson)
			{
				for (int num8 = 0; num8 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 4.25E-05); num8++)
				{
					WorldGenHelper.TileRunner(ctx, ctx.HashRange(num8, 4463, 0, Main.maxTilesX), ctx.HashRange(num8, 4464, (int)Main.worldSurface, (int)Main.rockLayer), ctx.HashRange(num8, 4465, 3, 6), ctx.HashRange(num8, 4466, 4, 8), 204);
				}
			}
			else
			{
				for (int num9 = 0; num9 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 4.25E-05); num9++)
				{
					WorldGenHelper.TileRunner(ctx, ctx.HashRange(num9, 4467, 0, Main.maxTilesX), ctx.HashRange(num9, 4468, (int)Main.worldSurface, (int)Main.rockLayer), ctx.HashRange(num9, 4469, 3, 6), ctx.HashRange(num9, 4470, 4, 8), 22);
				}
			}
		}
		else
		{
			for (int num10 = 0; num10 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 6E-05); num10++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(num10, 4471, 0, 2) == 0)
					{
						GenVars.copper = 7;
					}
					else
					{
						GenVars.copper = 166;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(num10, 4472, 0, Main.maxTilesX), ctx.HashRange(num10, 4473, (int)GenVars.worldSurfaceLow, (int)GenVars.worldSurfaceHigh), ctx.HashRange(num10, 4474, 3, 6), ctx.HashRange(num10, 4475, 2, 6), GenVars.copper);
			}
			for (int num11 = 0; num11 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 8E-05); num11++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(num11, 4476, 0, 2) == 0)
					{
						GenVars.copper = 7;
					}
					else
					{
						GenVars.copper = 166;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(num11, 4477, 0, Main.maxTilesX), ctx.HashRange(num11, 4478, (int)GenVars.worldSurfaceHigh, (int)GenVars.rockLayerHigh), ctx.HashRange(num11, 4479, 3, 7), ctx.HashRange(num11, 4480, 3, 7), GenVars.copper);
			}
			for (int num12 = 0; num12 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 0.0002); num12++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(num12, 4481, 0, 2) == 0)
					{
						GenVars.copper = 7;
					}
					else
					{
						GenVars.copper = 166;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(num12, 4482, 0, Main.maxTilesX), ctx.HashRange(num12, 4483, (int)GenVars.rockLayerLow, Main.maxTilesY), ctx.HashRange(num12, 4484, 4, 9), ctx.HashRange(num12, 4485, 4, 8), GenVars.copper);
			}
			for (int num13 = 0; num13 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 3E-05); num13++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(num13, 4486, 0, 2) == 0)
					{
						GenVars.iron = 6;
					}
					else
					{
						GenVars.iron = 167;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(num13, 4487, 0, Main.maxTilesX), ctx.HashRange(num13, 4488, (int)GenVars.worldSurfaceLow, (int)GenVars.worldSurfaceHigh), ctx.HashRange(num13, 4489, 3, 7), ctx.HashRange(num13, 4490, 2, 5), GenVars.iron);
			}
			for (int num14 = 0; num14 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 8E-05); num14++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(num14, 4491, 0, 2) == 0)
					{
						GenVars.iron = 6;
					}
					else
					{
						GenVars.iron = 167;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(num14, 4492, 0, Main.maxTilesX), ctx.HashRange(num14, 4493, (int)GenVars.worldSurfaceHigh, (int)GenVars.rockLayerHigh), ctx.HashRange(num14, 4494, 3, 6), ctx.HashRange(num14, 4495, 3, 6), GenVars.iron);
			}
			for (int num15 = 0; num15 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 0.0002); num15++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(num15, 4496, 0, 2) == 0)
					{
						GenVars.iron = 6;
					}
					else
					{
						GenVars.iron = 167;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(num15, 4497, 0, Main.maxTilesX), ctx.HashRange(num15, 4498, (int)GenVars.rockLayerLow, Main.maxTilesY), ctx.HashRange(num15, 4499, 4, 9), ctx.HashRange(num15, 4500, 4, 8), GenVars.iron);
			}
			for (int num16 = 0; num16 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 2.6E-05); num16++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(num16, 4501, 0, 2) == 0)
					{
						GenVars.silver = 9;
					}
					else
					{
						GenVars.silver = 168;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(num16, 4502, 0, Main.maxTilesX), ctx.HashRange(num16, 4503, (int)GenVars.worldSurfaceHigh, (int)GenVars.rockLayerHigh), ctx.HashRange(num16, 4504, 3, 6), ctx.HashRange(num16, 4505, 3, 6), GenVars.silver);
			}
			for (int num17 = 0; num17 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 0.00015); num17++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(num17, 4506, 0, 2) == 0)
					{
						GenVars.silver = 9;
					}
					else
					{
						GenVars.silver = 168;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(num17, 4507, 0, Main.maxTilesX), ctx.HashRange(num17, 4508, (int)GenVars.rockLayerLow, Main.maxTilesY), ctx.HashRange(num17, 4509, 4, 9), ctx.HashRange(num17, 4510, 4, 8), GenVars.silver);
			}
			for (int num18 = 0; num18 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 0.00017); num18++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(num18, 4511, 0, 2) == 0)
					{
						GenVars.silver = 9;
					}
					else
					{
						GenVars.silver = 168;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(num18, 4512, 0, Main.maxTilesX), ctx.HashRange(num18, 4513, 0, (int)GenVars.worldSurfaceLow), ctx.HashRange(num18, 4514, 4, 9), ctx.HashRange(num18, 4515, 4, 8), GenVars.silver);
			}
			for (int num19 = 0; num19 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 0.00012); num19++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(num19, 4516, 0, 2) == 0)
					{
						GenVars.gold = 8;
					}
					else
					{
						GenVars.gold = 169;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(num19, 4517, 0, Main.maxTilesX), ctx.HashRange(num19, 4518, (int)GenVars.rockLayerLow, Main.maxTilesY), ctx.HashRange(num19, 4519, 4, 8), ctx.HashRange(num19, 4520, 4, 8), GenVars.gold);
			}
			for (int num20 = 0; num20 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 0.00012); num20++)
			{
				if (drunkWorldGen)
				{
					if (ctx.HashRange(num20, 4521, 0, 2) == 0)
					{
						GenVars.gold = 8;
					}
					else
					{
						GenVars.gold = 169;
					}
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(num20, 4522, 0, Main.maxTilesX), ctx.HashRange(num20, 4523, 0, (int)GenVars.worldSurfaceLow - 20), ctx.HashRange(num20, 4524, 4, 8), ctx.HashRange(num20, 4525, 4, 8), GenVars.gold);
			}
			if (drunkWorldGen)
			{
				for (int num21 = 0; num21 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 2.25E-05 / 2.0); num21++)
				{
					WorldGenHelper.TileRunner(ctx, ctx.HashRange(num21, 4526, 0, Main.maxTilesX), ctx.HashRange(num21, 4527, (int)Main.rockLayer, Main.maxTilesY), ctx.HashRange(num21, 4528, 3, 6), ctx.HashRange(num21, 4529, 4, 8), 204);
				}
				for (int num22 = 0; num22 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 2.25E-05 / 2.0); num22++)
				{
					WorldGenHelper.TileRunner(ctx, ctx.HashRange(num22, 4530, 0, Main.maxTilesX), ctx.HashRange(num22, 4531, (int)Main.rockLayer, Main.maxTilesY), ctx.HashRange(num22, 4532, 3, 6), ctx.HashRange(num22, 4533, 4, 8), 22);
				}
			}
			if (crimson)
			{
				for (int num23 = 0; num23 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 2.25E-05); num23++)
				{
					WorldGenHelper.TileRunner(ctx, ctx.HashRange(num23, 4534, 0, Main.maxTilesX), ctx.HashRange(num23, 4535, (int)Main.rockLayer, Main.maxTilesY), ctx.HashRange(num23, 4536, 3, 6), ctx.HashRange(num23, 4537, 4, 8), 204);
				}
			}
			else
			{
				for (int num24 = 0; num24 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 2.25E-05); num24++)
				{
					WorldGenHelper.TileRunner(ctx, ctx.HashRange(num24, 4538, 0, Main.maxTilesX), ctx.HashRange(num24, 4539, (int)Main.rockLayer, Main.maxTilesY), ctx.HashRange(num24, 4540, 3, 6), ctx.HashRange(num24, 4541, 4, 8), 22);
				}
			}
		}
	}

	private void PassWebs(ChunkGenContext ctx)
	{
		for (int i = 0; i < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 0.0006); i++)
		{
			int j = ctx.HashRange(i, 4550, 20, Main.maxTilesX - 20);
			int num = ctx.HashRange(i, 4551, (int)GenVars.worldSurfaceHigh, Main.maxTilesY - 20);
			if (i < GenVars.numMCaves)
			{
				j = GenVars.mCaveX[i];
				num = GenVars.mCaveY[i];
			}
			if (!Main.tile[j, num].HasTile && ((double)num > Main.worldSurface || Main.tile[j, num].WallType > WallID.None))
			{
				while (!Main.tile[j, num].HasTile && num > (int)GenVars.worldSurfaceLow)
				{
					num--;
				}
				num++;
				int num2 = 1;
				if (ctx.HashRange(i, 4552, 0, 2) == 0)
				{
					num2 = -1;
				}
				for (; !Main.tile[j, num].HasTile && j > 10 && j < Main.maxTilesX - 10; j += num2)
				{
				}
				j -= num2;
				if ((double)num > Main.worldSurface || Main.tile[j, num].WallType > WallID.None)
				{
					WorldGenHelper.TileRunner(ctx, j, num, ctx.HashRange(i, 4553, 4, 11), ctx.HashRange(i, 4554, 2, 4), 51, addTile: true, num2, -1.0, noYChange: false, overRide: false);
				}
			}
		}
	}

	private void PassUnderworld(ChunkGenContext ctx)
	{
		// 地狱地表曲线：使用 globalX 确定性哈希保证跨 chunk 连续性
		int num = Main.maxTilesY - ctx.HashRange(ctx.ChunkStartX, 4560, 150, 190);
		for (int x = 0; x < ctx.Geometry.Width; x++)
		{
			long globalX = ctx.ChunkStartX + x;
			num += ctx.HashRange(globalX, 4561, -3, 4);
			if (num < Main.maxTilesY - 190)
			{
				num = Main.maxTilesY - 190;
			}
			if (num > Main.maxTilesY - 160)
			{
				num = Main.maxTilesY - 160;
			}
			for (int j = num - 20 - ctx.HashRange(globalX, 4562, 0, 3); j < Main.maxTilesY; j++)
			{
				if (j >= num)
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
		int num2 = Main.maxTilesY - ctx.HashRange(ctx.ChunkStartX, 4563, 40, 70);
		for (int k = 10; k < Main.maxTilesX - 10; k++)
		{
			long globalK = ctx.ChunkStartX + k;
			num2 += ctx.HashRange(globalK, 4564, -10, 11);
			if (num2 > Main.maxTilesY - 60)
			{
				num2 = Main.maxTilesY - 60;
			}
			if (num2 < Main.maxTilesY - 100)
			{
				num2 = Main.maxTilesY - 120;
			}
			for (int l = num2; l < Main.maxTilesY - 10; l++)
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
				int num3 = Main.maxTilesY - 65;
				while (!Main.tile[m, num3].HasTile && num3 > Main.maxTilesY - 135)
				{
					num3--;
				}
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(globalM, 4566, 0, Main.maxTilesX), num3 + ctx.HashRange(globalM, 4567, 20, 50), ctx.HashRange(globalM, 4568, 15, 20), 1000, 57, addTile: true, 0.0, ctx.HashRange(globalM, 4569, 1, 3), noYChange: true);
			}
		}
		Liquid.QuickWater(-2);
		for (int n = 0; n < ctx.Geometry.Width; n++)
		{
			long globalN = ctx.ChunkStartX + n;
			if (ctx.HashRange(globalN, 4570, 0, 13) == 0)
			{
				int num5 = Main.maxTilesY - 65;
				while ((Main.tile[n, num5].LiquidAmount > 0 || Main.tile[n, num5].HasTile) && num5 > Main.maxTilesY - 140)
				{
					num5--;
				}
				if ((!drunkWorldGen && !remixWorldGen) || ctx.HashRange(globalN, 4571, 0, 3) == 0)
				{
					WorldGenHelper.TileRunner(ctx, n, num5 - ctx.HashRange(globalN, 4572, 2, 5), ctx.HashRange(globalN, 4573, 5, 30), 1000, 57, addTile: true, 0.0, ctx.HashRange(globalN, 4574, 1, 3), noYChange: true);
				}
				double num6 = ctx.HashRange(globalN, 4575, 1, 3);
				if (ctx.HashRange(globalN, 4576, 0, 3) == 0)
				{
					num6 *= 0.5;
				}
				if ((!drunkWorldGen && !remixWorldGen) || ctx.HashRange(globalN, 4577, 0, 3) == 0)
				{
					if (ctx.HashRange(globalN, 4578, 0, 2) == 0)
					{
						WorldGenHelper.TileRunner(ctx, n, num5 - ctx.HashRange(globalN, 4579, 2, 5), (int)((double)ctx.HashRange(globalN, 4580, 5, 15) * num6), (int)((double)ctx.HashRange(globalN, 4581, 10, 15) * num6), 57, addTile: true, 1.0, 0.3);
					}
					if (ctx.HashRange(globalN, 4582, 0, 2) == 0)
					{
						num6 = ctx.HashRange(globalN, 4583, 1, 3);
						WorldGenHelper.TileRunner(ctx, n, num5 - ctx.HashRange(globalN, 4584, 2, 5), (int)((double)ctx.HashRange(globalN, 4585, 5, 15) * num6), (int)((double)ctx.HashRange(globalN, 4586, 10, 15) * num6), 57, addTile: true, -1.0, 0.3);
					}
				}
				WorldGenHelper.TileRunner(ctx, n + ctx.HashRange(globalN, 4587, -10, 10), num5 + ctx.HashRange(globalN, 4588, -10, 10), ctx.HashRange(globalN, 4589, 5, 15), ctx.HashRange(globalN, 4590, 5, 10), -2, addTile: false, ctx.HashRange(globalN, 4591, -1, 3), ctx.HashRange(globalN, 4592, -1, 3));
				if (ctx.HashRange(globalN, 4593, 0, 3) == 0)
				{
					WorldGenHelper.TileRunner(ctx, n + ctx.HashRange(globalN, 4594, -10, 10), num5 + ctx.HashRange(globalN, 4595, -10, 10), ctx.HashRange(globalN, 4596, 10, 30), ctx.HashRange(globalN, 4597, 10, 20), -2, addTile: false, ctx.HashRange(globalN, 4598, -1, 3), ctx.HashRange(globalN, 4599, -1, 3));
				}
				if (ctx.HashRange(globalN, 4600, 0, 5) == 0)
				{
					WorldGenHelper.TileRunner(ctx, n + ctx.HashRange(globalN, 4601, -15, 15), num5 + ctx.HashRange(globalN, 4602, -15, 10), ctx.HashRange(globalN, 4603, 15, 30), ctx.HashRange(globalN, 4604, 5, 20), -2, addTile: false, ctx.HashRange(globalN, 4605, -1, 3), ctx.HashRange(globalN, 4606, -1, 3));
				}
			}
		}
		for (int num7 = 0; num7 < ctx.Geometry.Width; num7++)
		{
			WorldGenHelper.TileRunner(ctx, ctx.HashRange(num7, 4607, 20, Main.maxTilesX - 20), ctx.HashRange(num7, 4608, Main.maxTilesY - 180, Main.maxTilesY - 10), ctx.HashRange(num7, 4609, 2, 7), ctx.HashRange(num7, 4610, 2, 7), -2);
		}
		if (drunkWorldGen || remixWorldGen)
		{
			for (int num8 = 0; num8 < Main.maxTilesX * 2; num8++)
			{
				WorldGenHelper.TileRunner(ctx, ctx.HashRange(num8, 4611, (int)((double)Main.maxTilesX * 0.35), (int)((double)Main.maxTilesX * 0.65)), ctx.HashRange(num8, 4612, Main.maxTilesY - 180, Main.maxTilesY - 10), ctx.HashRange(num8, 4613, 5, 20), ctx.HashRange(num8, 4614, 5, 10), -2);
			}
		}
		for (int num9 = 0; num9 < ctx.Geometry.Width; num9++)
		{
			if (!Main.tile[num9, Main.maxTilesY - 145].HasTile)
			{
				Main.tile[num9, Main.maxTilesY - 145].LiquidAmount = byte.MaxValue;
				Tile t4 = Main.tile[num9,  Main.maxTilesY - 145];
				t4.LiquidType = LiquidID.Lava;
			}
			if (!Main.tile[num9, Main.maxTilesY - 144].HasTile)
			{
				Main.tile[num9, Main.maxTilesY - 144].LiquidAmount = byte.MaxValue;
				Tile t5 = Main.tile[num9,  Main.maxTilesY - 144];
				t5.LiquidType = LiquidID.Lava;
			}
		}
		for (int num10 = 0; num10 < (int)((double)(Main.maxTilesX * Main.maxTilesY) * 0.0008); num10++)
		{
			WorldGenHelper.TileRunner(ctx, ctx.HashRange(num10, 4615, 0, Main.maxTilesX), ctx.HashRange(num10, 4616, Main.maxTilesY - 140, Main.maxTilesY), ctx.HashRange(num10, 4617, 2, 7), ctx.HashRange(num10, 4618, 3, 7), 58);
		}
		if (remixWorldGen)
		{
			// remixWorldGen 地狱走廊：使用 chunk-local 坐标
			int num11 = (int)((double)Main.maxTilesX * 0.38);
			int num12 = (int)((double)Main.maxTilesX * 0.62);
			int num13 = num11;
			int num14 = Main.maxTilesY - 1;
			int num15 = Main.maxTilesY - 135;
			int num16 = Main.maxTilesY - 160;
			bool flag = false;
			Liquid.QuickWater(-2);
			for (; num14 < Main.maxTilesY - 1 || num13 < num12; num13++)
			{
				if (!flag)
				{
					num14 -= ctx.HashRange(num13, 4619, 1, 4);
					if (num14 < num15)
					{
						flag = true;
					}
				}
				else if (num13 >= num12)
				{
					num14 += ctx.HashRange(num13, 4620, 1, 4);
					if (num14 > Main.maxTilesY - 1)
					{
						num14 = Main.maxTilesY - 1;
					}
				}
				else
				{
					if ((num13 <= Main.maxTilesX / 2 - 5 || num13 >= Main.maxTilesX / 2 + 5) && ctx.HashRange(num13, 4621, 0, 4) == 0)
					{
						int subChoice = ctx.HashRange(num13, 4622, 0, 17);
						if (subChoice < 6) // ~1/3
						{
							num14 += ctx.HashRange(num13, 4623, -1, 2);
						}
						else if (subChoice < 8) // ~1/6
						{
							num14 += ctx.HashRange(num13, 4624, -2, 3);
						}
						else if (subChoice < 9) // ~1/8
						{
							num14 += ctx.HashRange(num13, 4625, -4, 5);
						}
					}
					if (num14 < num16)
					{
						num14 = num16;
					}
					if (num14 > num15)
					{
						num14 = num15;
					}
				}
				for (int num17 = num14; num17 > num14 - 20; num17--)
				{
					Main.tile[num13, num17].LiquidAmount = 0;
				}
				for (int num18 = num14; num18 < Main.maxTilesY; num18++)
				{
					Main.tile[num13, num18].Clear(TileDataType.All);
					Tile t6 = Main.tile[num13,  num18];
					t6.HasTile = true;
					t6.TileType = TileID.Ash;
				}
			}
			Liquid.QuickWater(-2);
			for (int num19 = num11; num19 < num12 + 15; num19++)
			{
				for (int num20 = Main.maxTilesY - 300; num20 < num15 + 20; num20++)
				{
					Main.tile[num19, num20].LiquidAmount = 0;
					if (Main.tile[num19, num20].TileType == TileID.Ash && Main.tile[num19, num20].HasTile && (!Main.tile[num19 - 1, num20 - 1].HasTile || !Main.tile[num19, num20 - 1].HasTile || !Main.tile[num19 + 1, num20 - 1].HasTile || !Main.tile[num19 - 1, num20].HasTile || !Main.tile[num19 + 1, num20].HasTile || !Main.tile[num19 - 1, num20 + 1].HasTile || !Main.tile[num19, num20 + 1].HasTile || !Main.tile[num19 + 1, num20 + 1].HasTile))
					{
						Main.tile[num19, num20].TileType = TileID.AshGrass;
					}
				}
			}
			for (int num21 = num11; num21 < num12 + 15; num21++)
			{
				for (int num22 = Main.maxTilesY - 200; num22 < num15 + 20; num22++)
				{
					if (Main.tile[num21, num22].TileType == TileID.AshGrass && Main.tile[num21, num22].HasTile && !Main.tile[num21, num22 - 1].HasTile && ctx.HashRange(num21, 4626, 0, 3) == 0)
					{
						TryGrowingTreeByType(634, num21, num22);
					}
				}
			}
		}
		else if (!drunkWorldGen)
		{
			for (int num23 = 25; num23 < Main.maxTilesX - 25; num23++)
			{
				// 无限世界中无固定边界，AshGrass 在整个 chunk 范围内生成
				for (int num24 = Main.maxTilesY - 300; num24 < Main.maxTilesY - 100 + ctx.HashRange(num23, 4627, -1, 2); num24++)
				{
					if (Main.tile[num23, num24].TileType == TileID.Ash && Main.tile[num23, num24].HasTile && (!Main.tile[num23 - 1, num24 - 1].HasTile || !Main.tile[num23, num24 - 1].HasTile || !Main.tile[num23 + 1, num24 - 1].HasTile || !Main.tile[num23 - 1, num24].HasTile || !Main.tile[num23 + 1, num24].HasTile || !Main.tile[num23 - 1, num24 + 1].HasTile || !Main.tile[num23, num24 + 1].HasTile || !Main.tile[num23 + 1, num24 + 1].HasTile))
					{
						Main.tile[num23, num24].TileType = TileID.AshGrass;
					}
				}
			}
			for (int num25 = 25; num25 < Main.maxTilesX - 25; num25++)
			{
				for (int num26 = Main.maxTilesY - 200; num26 < Main.maxTilesY - 50; num26++)
				{
					if (Main.tile[num25, num26].TileType == TileID.AshGrass && Main.tile[num25, num26].HasTile && !Main.tile[num25, num26 - 1].HasTile && ctx.HashRange(num25, 4628, 0, 3) == 0)
					{
						TryGrowingTreeByType(634, num25, num26);
					}
				}
			}
		}
		AddHellHouses();
		if (drunkWorldGen)
		{
			for (int num27 = 25; num27 < Main.maxTilesX - 25; num27++)
			{
				for (int num28 = Main.maxTilesY - 300; num28 < Main.maxTilesY - 100 + ctx.HashRange(num27, 4629, -1, 2); num28++)
				{
					if (Main.tile[num27, num28].TileType == TileID.Ash && Main.tile[num27, num28].HasTile && (!Main.tile[num27 - 1, num28 - 1].HasTile || !Main.tile[num27, num28 - 1].HasTile || !Main.tile[num27 + 1, num28 - 1].HasTile || !Main.tile[num27 - 1, num28].HasTile || !Main.tile[num27 + 1, num28].HasTile || !Main.tile[num27 - 1, num28 + 1].HasTile || !Main.tile[num27, num28 + 1].HasTile || !Main.tile[num27 + 1, num28 + 1].HasTile))
					{
						Main.tile[num27, num28].TileType = TileID.AshGrass;
					}
				}
			}
			for (int num29 = 25; num29 < Main.maxTilesX - 25; num29++)
			{
				for (int num30 = Main.maxTilesY - 200; num30 < Main.maxTilesY - 50; num30++)
				{
					if (Main.tile[num29, num30].TileType == TileID.AshGrass && Main.tile[num29, num30].HasTile && !Main.tile[num29, num30 - 1].HasTile && ctx.HashRange(num29, 4630, 0, 3) == 0)
					{
						TryGrowingTreeByType(634, num29, num30);
					}
				}
			}
		}
	}

	private void PassCorruption(ChunkGenContext ctx)
	{
		int num = Main.maxTilesX;
		int num2 = 0;
		int num3 = Main.maxTilesX;
		int num4 = 0;
		for (int i = 0; i < ctx.Geometry.Width; i++)
		{
			for (int j = 0; (double)j < Main.worldSurface; j++)
			{
				if (Main.tile[i, j].HasTile)
				{
					if (Main.tile[i, j].TileType == TileID.JungleGrass)
					{
						if (i < num)
						{
							num = i;
						}
						if (i > num2)
						{
							num2 = i;
						}
					}
					else if (Main.tile[i, j].TileType == TileID.SnowBlock || Main.tile[i, j].TileType == TileID.IceBlock)
					{
						if (i < num3)
						{
							num3 = i;
						}
						if (i > num4)
						{
							num4 = i;
						}
					}
				}
			}
		}
		int num5 = 10;
		num -= num5;
		num2 += num5;
		num3 -= num5;
		num4 += num5;
		int num6 = 500;
		int num7 = 100;
		bool flag = crimson;
		double num8 = (double)Main.maxTilesX * 0.00045;
		if (remixWorldGen)
		{
			num8 *= 2.0;
		}
		else if (tenthAnniversaryWorldGen)
		{
			num6 *= 2;
			num7 *= 2;
		}
		if (drunkWorldGen)
		{
			flag = true;
			num8 /= 2.0;
		}
		if (flag)
		{
			for (int k = 0; (double)k < num8; k++)
			{
				int num9 = num3;
				int num10 = num4;
				int num11 = num;
				int num12 = num2;
				double value = (double)k / num8;
				bool flag2 = false;
				int num13 = 0;
				int num14 = 0;
				int num15 = 0;
				int whileAttempt = 0;
				while (!flag2)
				{
					flag2 = true;
					int num16 = Main.maxTilesX / 2;
					int num17 = 200;
					if (drunkWorldGen)
					{
						num17 = 100;
						num13 = ((!GenVars.crimsonLeft) ? ctx.HashRange(k * 1000 + whileAttempt, 4976, (int)((double)Main.maxTilesX * 0.5), Main.maxTilesX - num6) : ctx.HashRange(k * 1000 + whileAttempt, 4977, num6, (int)((double)Main.maxTilesX * 0.5)));
					}
					else
					{
						num13 = ctx.HashRange(k * 1000 + whileAttempt, 4978, num6, Main.maxTilesX - num6);
					}
					num14 = num13 - ctx.HashRange(k * 1000 + whileAttempt, 4979, 0, 200) - 100;
					num15 = num13 + ctx.HashRange(k * 1000 + whileAttempt, 4980, 0, 200) + 100;
					if (num14 < GenVars.evilBiomeBeachAvoidance)
					{
						num14 = GenVars.evilBiomeBeachAvoidance;
					}
					if (num15 > Main.maxTilesX - GenVars.evilBiomeBeachAvoidance)
					{
						num15 = Main.maxTilesX - GenVars.evilBiomeBeachAvoidance;
					}
					if (num13 < num14 + GenVars.evilBiomeAvoidanceMidFixer)
					{
						num13 = num14 + GenVars.evilBiomeAvoidanceMidFixer;
					}
					if (num13 > num15 - GenVars.evilBiomeAvoidanceMidFixer)
					{
						num13 = num15 - GenVars.evilBiomeAvoidanceMidFixer;
					}
					if (GenVars.dungeonSide < 0 && num14 < 400)
					{
						num14 = 400;
					}
					else if (GenVars.dungeonSide > 0 && num14 > Main.maxTilesX - 400)
					{
						num14 = Main.maxTilesX - 400;
					}
					if (num14 < GenVars.dungeonLocation + num7 && num15 > GenVars.dungeonLocation - num7)
					{
						flag2 = false;
					}
					if (!remixWorldGen)
					{
						if (!tenthAnniversaryWorldGen)
						{
							if (num13 > num16 - num17 && num13 < num16 + num17)
							{
								flag2 = false;
							}
							if (num14 > num16 - num17 && num14 < num16 + num17)
							{
								flag2 = false;
							}
							if (num15 > num16 - num17 && num15 < num16 + num17)
							{
								flag2 = false;
							}
						}
						if (num13 > GenVars.UndergroundDesertLocation.X && num13 < GenVars.UndergroundDesertLocation.X + GenVars.UndergroundDesertLocation.Width)
						{
							flag2 = false;
						}
						if (num14 > GenVars.UndergroundDesertLocation.X && num14 < GenVars.UndergroundDesertLocation.X + GenVars.UndergroundDesertLocation.Width)
						{
							flag2 = false;
						}
						if (num15 > GenVars.UndergroundDesertLocation.X && num15 < GenVars.UndergroundDesertLocation.X + GenVars.UndergroundDesertLocation.Width)
						{
							flag2 = false;
						}
						if (num14 < num10 && num15 > num9)
						{
							num9++;
							num10--;
							flag2 = false;
						}
						if (num14 < num12 && num15 > num11)
						{
							num11++;
							num12--;
							flag2 = false;
						}
					}
					if (!flag2) whileAttempt++;
				}
				CrimStart(num13, (int)GenVars.worldSurfaceLow - 10);
				for (int l = num14; l < num15; l++)
				{
					for (int m = (int)GenVars.worldSurfaceLow; (double)m < Main.worldSurface - 1.0; m++)
					{
						if (Main.tile[l, m].HasTile)
						{
							int num18 = m + ctx.HashRange(l * 100 + m, 4981, 10, 14);
							for (int n = m; n < num18; n++)
							{
								if (Main.tile[l, n].TileType == TileID.JungleGrass && l >= num14 + ctx.HashRange(l * 100 + n, 4982, 0, 5) && l < num15 - ctx.HashRange(l * 100 + n, 4983, 0, 5))
								{
									Main.tile[l, n].TileType = TileID.CrimsonJungleGrass;
								}
							}
							break;
						}
					}
				}
				double num19 = Main.worldSurface + 40.0;
				for (int num20 = num14; num20 < num15; num20++)
				{
					num19 += (double)ctx.HashRange(num20, 4984, -2, 3);
					if (num19 < Main.worldSurface + 30.0)
					{
						num19 = Main.worldSurface + 30.0;
					}
					if (num19 > Main.worldSurface + 50.0)
					{
						num19 = Main.worldSurface + 50.0;
					}
					bool flag3 = false;
					for (int num21 = (int)GenVars.worldSurfaceLow; (double)num21 < num19; num21++)
					{
						if (Main.tile[num20, num21].HasTile)
						{
							if (Main.tile[num20, num21].TileType == TileID.Sand && num20 >= num14 + ctx.HashRange(num20, 4985, 0, 5) && num20 <= num15 - ctx.HashRange(num20, 4986, 0, 5))
							{
								Main.tile[num20, num21].TileType = TileID.Crimsand;
							}
							if ((double)num21 < Main.worldSurface - 1.0 && !flag3)
							{
								if (Main.tile[num20, num21].TileType == TileID.Dirt)
								{
									grassSpread = 0;
									WorldGenHelper.SpreadGrass(ctx, num20, num21, 0, 199);
								}
								else if (Main.tile[num20, num21].TileType == TileID.Mud)
								{
									grassSpread = 0;
									WorldGenHelper.SpreadGrass(ctx, num20, num21, 59, 662);
								}
							}
							flag3 = true;
							if (Main.tile[num20, num21].WallType == WallID.HardenedSand)
							{
								Main.tile[num20, num21].WallType = WallID.CrimsonHardenedSand;
							}
							else if (Main.tile[num20, num21].WallType == WallID.Sandstone)
							{
								Main.tile[num20, num21].WallType = WallID.CrimsonSandstone;
							}
							if (Main.tile[num20, num21].TileType == TileID.Stone)
							{
								if (num20 >= num14 + ctx.HashRange(num20, 4987, 0, 5) && num20 <= num15 - ctx.HashRange(num20, 4988, 0, 5))
								{
									Main.tile[num20, num21].TileType = TileID.Crimstone;
								}
							}
							else if (Main.tile[num20, num21].TileType == TileID.Grass)
							{
								Main.tile[num20, num21].TileType = TileID.CrimsonGrass;
							}
							else if (Main.tile[num20, num21].TileType == TileID.JungleGrass)
							{
								Main.tile[num20, num21].TileType = TileID.CrimsonJungleGrass;
							}
							else if (Main.tile[num20, num21].TileType == TileID.IceBlock)
							{
								Main.tile[num20, num21].TileType = TileID.FleshIce;
							}
							else if (Main.tile[num20, num21].TileType == TileID.Sandstone)
							{
								Main.tile[num20, num21].TileType = TileID.CrimsonSandstone;
							}
							else if (Main.tile[num20, num21].TileType == TileID.HardenedSand)
							{
								Main.tile[num20, num21].TileType = TileID.CrimsonHardenedSand;
							}
						}
					}
				}
				int num22 = ctx.HashRange(k, 4989, 10, 15);
				for (int num23 = 0; num23 < num22; num23++)
				{
					int num24 = 0;
					bool flag4 = false;
					int num25 = 0;
					while (!flag4)
					{
						num24++;
						int x = ctx.HashRange(num23 * 100 + num24, 4990, num14 - num25, num15 + num25);
						int num26 = ctx.HashRange(num23 * 100 + num24, 4991, (int)(Main.worldSurface - (double)(num25 / 2)), (int)(Main.worldSurface + 100.0 + (double)num25));
						while (WorldGenHelper.OceanDepths(ctx, x, num26))
						{
							x = ctx.HashRange(num23 * 100 + num24 + 50, 4992, num14 - num25, num15 + num25);
							num26 = ctx.HashRange(num23 * 100 + num24 + 50, 4993, (int)(Main.worldSurface - (double)(num25 / 2)), (int)(Main.worldSurface + 100.0 + (double)num25));
						}
						if (num24 > 100)
						{
							num25++;
							num24 = 0;
						}
						if (!Main.tile[x, num26].HasTile)
						{
							for (; !Main.tile[x, num26].HasTile; num26++)
							{
							}
							num26--;
						}
						else
						{
							while (Main.tile[x, num26].HasTile && (double)num26 > Main.worldSurface)
							{
								num26--;
							}
						}
						if ((num25 > 10 || (Main.tile[x, num26 + 1].HasTile && Main.tile[x, num26 + 1].TileType == TileID.Crimstone)) && !IsTileNearby(x, num26, 26, 3))
						{
							WorldGenHelper.Place3x2(ctx, x, num26, 26, 1);
							if (Main.tile[x, num26].TileType == TileID.DemonAltar)
							{
								flag4 = true;
							}
						}
						if (num25 > 100)
						{
							flag4 = true;
						}
					}
				}
			}
			CrimPlaceHearts();
		}
		if (drunkWorldGen)
		{
			flag = false;
		}
		if (!flag)
		{
			for (int num27 = 0; (double)num27 < num8; num27++)
			{
				int num28 = num3;
				int num29 = num4;
				int num30 = num;
				int num31 = num2;
				double value2 = (double)num27 / num8;
				bool flag5 = false;
				int num32 = 0;
				int num33 = 0;
				int num34 = 0;
				int whileAttempt2 = 0;
				while (!flag5)
				{
					flag5 = true;
					int num35 = Main.maxTilesX / 2;
					int num36 = 200;
					num32 = ((!drunkWorldGen) ? ctx.HashRange(num27 * 1000 + whileAttempt2, 4994, num6, Main.maxTilesX - num6) : (GenVars.crimsonLeft ? ctx.HashRange(num27 * 1000 + whileAttempt2, 4995, (int)((double)Main.maxTilesX * 0.5), Main.maxTilesX - num6) : ctx.HashRange(num27 * 1000 + whileAttempt2, 4996, num6, (int)((double)Main.maxTilesX * 0.5))));
					num33 = num32 - ctx.HashRange(num27 * 1000 + whileAttempt2, 4997, 0, 200) - 100;
					num34 = num32 + ctx.HashRange(num27 * 1000 + whileAttempt2, 4998, 0, 200) + 100;
					if (num33 < GenVars.evilBiomeBeachAvoidance)
					{
						num33 = GenVars.evilBiomeBeachAvoidance;
					}
					if (num34 > Main.maxTilesX - GenVars.evilBiomeBeachAvoidance)
					{
						num34 = Main.maxTilesX - GenVars.evilBiomeBeachAvoidance;
					}
					if (num32 < num33 + GenVars.evilBiomeAvoidanceMidFixer)
					{
						num32 = num33 + GenVars.evilBiomeAvoidanceMidFixer;
					}
					if (num32 > num34 - GenVars.evilBiomeAvoidanceMidFixer)
					{
						num32 = num34 - GenVars.evilBiomeAvoidanceMidFixer;
					}
					if (num33 < GenVars.dungeonLocation + num7 && num34 > GenVars.dungeonLocation - num7)
					{
						flag5 = false;
					}
					if (!remixWorldGen)
					{
						if (!tenthAnniversaryWorldGen)
						{
							if (num32 > num35 - num36 && num32 < num35 + num36)
							{
								flag5 = false;
							}
							if (num33 > num35 - num36 && num33 < num35 + num36)
							{
								flag5 = false;
							}
							if (num34 > num35 - num36 && num34 < num35 + num36)
							{
								flag5 = false;
							}
						}
						if (num32 > GenVars.UndergroundDesertLocation.X && num32 < GenVars.UndergroundDesertLocation.X + GenVars.UndergroundDesertLocation.Width)
						{
							flag5 = false;
						}
						if (num33 > GenVars.UndergroundDesertLocation.X && num33 < GenVars.UndergroundDesertLocation.X + GenVars.UndergroundDesertLocation.Width)
						{
							flag5 = false;
						}
						if (num34 > GenVars.UndergroundDesertLocation.X && num34 < GenVars.UndergroundDesertLocation.X + GenVars.UndergroundDesertLocation.Width)
						{
							flag5 = false;
						}
						if (num33 < num29 && num34 > num28)
						{
							num28++;
							num29--;
							flag5 = false;
						}
						if (num33 < num31 && num34 > num30)
						{
							num30++;
							num31--;
							flag5 = false;
						}
					}
					if (!flag5) whileAttempt2++;
				}
				int num37 = 0;
				for (int num38 = num33; num38 < num34; num38++)
				{
					if (num37 > 0)
					{
						num37--;
					}
					if (num38 == num32 || num37 == 0)
					{
						for (int num39 = (int)GenVars.worldSurfaceLow; (double)num39 < Main.worldSurface - 1.0; num39++)
						{
							if (Main.tile[num38, num39].HasTile || Main.tile[num38, num39].WallType > WallID.None)
							{
								if (num38 == num32)
								{
									num37 = 20;
									ChasmRunner(num38, num39, ctx.HashRange(num38, 4999, 0, 150) + 150, makeOrb: true);
								}
								else if (ctx.HashRange(num38, 5000, 0, 35) == 0 && num37 == 0)
								{
									num37 = 30;
									bool makeOrb = true;
									ChasmRunner(num38, num39, ctx.HashRange(num38, 5001, 0, 50) + 50, makeOrb);
								}
								break;
							}
						}
					}
					for (int num40 = (int)GenVars.worldSurfaceLow; (double)num40 < Main.worldSurface - 1.0; num40++)
					{
						if (Main.tile[num38, num40].HasTile)
						{
							int num41 = num40 + ctx.HashRange(num38, 5002, 10, 14);
							for (int num42 = num40; num42 < num41; num42++)
							{
								if (Main.tile[num38, num42].TileType == TileID.JungleGrass && num38 >= num33 + ctx.HashRange(num38, 5003, 0, 5) && num38 < num34 - ctx.HashRange(num38, 5004, 0, 5))
								{
									Main.tile[num38, num42].TileType = TileID.CorruptJungleGrass;
								}
							}
							break;
						}
					}
				}
				double num43 = Main.worldSurface + 40.0;
				for (int num44 = num33; num44 < num34; num44++)
				{
					num43 += (double)ctx.HashRange(num44, 5005, -2, 3);
					if (num43 < Main.worldSurface + 30.0)
					{
						num43 = Main.worldSurface + 30.0;
					}
					if (num43 > Main.worldSurface + 50.0)
					{
						num43 = Main.worldSurface + 50.0;
					}
					bool flag6 = false;
					for (int num45 = (int)GenVars.worldSurfaceLow; (double)num45 < num43; num45++)
					{
						if (Main.tile[num44, num45].HasTile)
						{
							if (Main.tile[num44, num45].TileType == TileID.Sand && num44 >= num33 + ctx.HashRange(num44, 5006, 0, 5) && num44 <= num34 - ctx.HashRange(num44, 5007, 0, 5))
							{
								Main.tile[num44, num45].TileType = TileID.Ebonsand;
							}
							if ((double)num45 < Main.worldSurface - 1.0 && !flag6)
							{
								if (Main.tile[num44, num45].TileType == TileID.Dirt)
								{
									grassSpread = 0;
									WorldGenHelper.SpreadGrass(ctx, num44, num45, 0, 23);
								}
								else if (Main.tile[num44, num45].TileType == TileID.Mud)
								{
									grassSpread = 0;
									WorldGenHelper.SpreadGrass(ctx, num44, num45, 59, 661);
								}
							}
							flag6 = true;
							if (Main.tile[num44, num45].WallType == WallID.HardenedSand)
							{
								Main.tile[num44, num45].WallType = WallID.CorruptHardenedSand;
							}
							else if (Main.tile[num44, num45].WallType == WallID.Sandstone)
							{
								Main.tile[num44, num45].WallType = WallID.CorruptSandstone;
							}
							if (Main.tile[num44, num45].TileType == TileID.Stone)
							{
								if (num44 >= num33 + ctx.HashRange(num44, 5008, 0, 5) && num44 <= num34 - ctx.HashRange(num44, 5009, 0, 5))
								{
									Main.tile[num44, num45].TileType = TileID.Ebonstone;
								}
							}
							else if (Main.tile[num44, num45].TileType == TileID.Grass)
							{
								Main.tile[num44, num45].TileType = TileID.CorruptGrass;
							}
							else if (Main.tile[num44, num45].TileType == TileID.JungleGrass)
							{
								Main.tile[num44, num45].TileType = TileID.CorruptJungleGrass;
							}
							else if (Main.tile[num44, num45].TileType == TileID.IceBlock)
							{
								Main.tile[num44, num45].TileType = TileID.CorruptIce;
							}
							else if (Main.tile[num44, num45].TileType == TileID.Sandstone)
							{
								Main.tile[num44, num45].TileType = TileID.CorruptSandstone;
							}
							else if (Main.tile[num44, num45].TileType == TileID.HardenedSand)
							{
								Main.tile[num44, num45].TileType = TileID.CorruptHardenedSand;
							}
						}
					}
				}
				for (int num46 = num33; num46 < num34; num46++)
				{
					for (int num47 = 0; num47 < Main.maxTilesY - 50; num47++)
					{
						if (Main.tile[num46, num47].HasTile && Main.tile[num46, num47].TileType == TileID.ShadowOrbs)
						{
							int num48 = num46 - 13;
							int num49 = num46 + 13;
							int num50 = num47 - 13;
							int num51 = num47 + 13;
							for (int num52 = num48; num52 < num49; num52++)
							{
								if (num52 > 10 && num52 < Main.maxTilesX - 10)
								{
									for (int num53 = num50; num53 < num51; num53++)
									{
										if (Math.Abs(num52 - num46) + Math.Abs(num53 - num47) < 9 + ctx.HashRange(num52 * 100 + num53, 5010, 0, 11) && ctx.HashRange(num52 * 100 + num53, 5011, 0, 3) != 0 && Main.tile[num52, num53].TileType != TileID.ShadowOrbs)
										{
											Tile t7 = Main.tile[num52,  num53];
											t7.HasTile = true;
											t7.TileType = TileID.Ebonstone;
											if (Math.Abs(num52 - num46) <= 1 && Math.Abs(num53 - num47) <= 1)
											{
												Tile t8 = Main.tile[num52,  num53];
												t8.HasTile = false;
											}
										}
										if (Main.tile[num52, num53].TileType != TileID.ShadowOrbs && Math.Abs(num52 - num46) <= 2 + ctx.HashRange(num52 * 100 + num53, 5012, 0, 3) && Math.Abs(num53 - num47) <= 2 + ctx.HashRange(num52 * 100 + num53, 5013, 0, 3))
										{
											Tile t9 = Main.tile[num52,  num53];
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
		double num = (double)Main.maxTilesX / 4200.0;
		int num2 = ctx.HashRange(0, 5014, (int)(num * 3.0), (int)(num * 6.0));
		for (int i = 0; i < num2; i++)
		{
			int num3 = Main.maxTilesX / 4;
			if (GenVars.numLakes >= GenVars.maxLakes - 1)
			{
				break;
			}
			double value = (double)i / (double)num2;
			while (num3 > 0)
			{
				bool flag = false;
				num3--;
				int num4 = ctx.HashRange(i * 100 + num3, 5015, GenVars.lakesBeachAvoidance, Main.maxTilesX - GenVars.lakesBeachAvoidance);
				if (tenthAnniversaryWorldGen && !remixWorldGen)
				{
					num4 = ctx.HashRange(i * 100 + num3, 5016, (int)((double)Main.maxTilesX * 0.15), (int)((double)Main.maxTilesX * 0.85));
				}
				else
				{
					while ((double)num4 > (double)Main.maxTilesX * 0.45 && (double)num4 < (double)Main.maxTilesX * 0.55)
					{
						num4 = ctx.HashRange(i * 100 + num3, 5017, GenVars.lakesBeachAvoidance, Main.maxTilesX - GenVars.lakesBeachAvoidance);
					}
				}
				for (int j = 0; j < GenVars.numLakes; j++)
				{
					if (Math.Abs(num4 - GenVars.LakeX[j]) < 150)
					{
						flag = true;
						break;
					}
				}
				for (int k = 0; k < GenVars.numMCaves; k++)
				{
					if (Math.Abs(num4 - GenVars.mCaveX[k]) < 100)
					{
						flag = true;
						break;
					}
				}
				for (int l = 0; l < GenVars.numTunnels; l++)
				{
					if (Math.Abs(num4 - GenVars.tunnelX[l]) < 100)
					{
						flag = true;
						break;
					}
				}
				if (!flag)
				{
					int num5 = (int)GenVars.worldSurfaceLow - 20;
					while (!Main.tile[num4, num5].HasTile)
					{
						num5++;
						if ((double)num5 >= Main.worldSurface || Main.tile[num4, num5].WallType > WallID.None)
						{
							flag = true;
							break;
						}
					}
					if (Main.tile[num4, num5].TileType == TileID.Sand)
					{
						flag = true;
					}
					if (!flag)
					{
						int num6 = 50;
						for (int m = num4 - num6; m <= num4 + num6; m++)
						{
							for (int n = num5 - num6; n <= num5 + num6; n++)
							{
								if (Main.tile[m, n].TileType == TileID.Crimstone || Main.tile[m, n].TileType == TileID.Ebonstone)
								{
									flag = true;
									break;
								}
							}
						}
						if (!flag)
						{
							int num7 = num5;
							num6 = 20;
							while (!WorldGenHelper.SolidTile(ctx, num4 - num6, num5) || !WorldGenHelper.SolidTile(ctx, num4 + num6, num5))
							{
								num5++;
								if ((double)num5 > Main.worldSurface - 50.0)
								{
									flag = true;
								}
							}
							if (num5 - num7 <= 10)
							{
								num6 = 60;
								for (int num8 = num4 - num6; num8 <= num4 + num6; num8++)
								{
									int y = num5 - 20;
									if (Main.tile[num8, y].HasTile || Main.tile[num8, y].WallType > WallID.None)
									{
										flag = true;
									}
								}
								if (!flag)
								{
									int num9 = 0;
									for (int num10 = num4 - num6; num10 <= num4 + num6; num10++)
									{
										for (int num11 = num5; num11 <= num5 + num6 * 2; num11++)
										{
											if (WorldGenHelper.SolidTile(ctx, num10, num11))
											{
												num9++;
											}
										}
									}
									int num12 = (num6 * 2 + 1) * (num6 * 2 + 1);
									if (!((double)num9 < (double)num12 * 0.8) && !GenVars.UndergroundDesertLocation.Intersects(new Rectangle(num4 - 8, num5 - 8, 16, 16)))
									{
										SonOfLakinater(num4, num5);
										GenVars.LakeX[GenVars.numLakes] = num4;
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
		int num = (int)((Main.worldSurface + Main.rockLayer) / 2.0) + ctx.HashRange(0, 5142, -200, 200);
		int num2 = (int)((Main.worldSurface + Main.rockLayer) / 2.0) + 200;
		int i = num;
		bool flag = false;
		for (int j = 0; j < 10; j++)
		{
			if (WorldGenHelper.SolidTile(ctx, dungeonLocation, i + j))
			{
				flag = true;
				break;
			}
		}
		if (!flag)
		{
			for (; i < num2 && !WorldGenHelper.SolidTile(ctx, dungeonLocation, i + 10); i++)
			{
			}
		}
		if (drunkWorldGen)
		{
			i = (int)Main.worldSurface + 70;
		}
		MakeDungeon(dungeonLocation, i);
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
					int num = 3;
					for (int k = j - num; k <= j + num; k++)
					{
						for (int l = i - num; l <= i + num; l++)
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
		int num = 50;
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
		for (int i = 0; i < 2; i++)
		{
			int num2 = 0;
			int num3 = 0;
			if (i == 0)
			{
				num2 = 0;
				num3 = ctx.HashRange(i, 5020, GenVars.oceanWaterStartRandomMin, GenVars.oceanWaterStartRandomMax);
				if (GenVars.dungeonSide == 1)
				{
					num3 = GenVars.oceanWaterForcedJungleLength;
				}
				int num4 = GenVars.leftBeachEnd - num;
				if (num3 > num4)
				{
					num3 = num4;
				}
				int num5 = 0;
				double num6 = 1.0;
				int j;
				for (j = 0; !Main.tile[num3 - 1, j].HasTile; j++)
				{
				}
				GenVars.shellStartYLeft = j;
				j += ctx.HashRange(i, 5021, 1, 5);
				for (int num7 = num3 - 1; num7 >= num2; num7--)
				{
					if (num7 > 30)
					{
						num5++;
						num6 = WorldGenHelper.TuneOceanDepth(ctx, num5, num5, num6, floridaStyle);
					}
					else
					{
						num6 += 1.0;
					}
					int num8 = ctx.HashRange(num7, 5022, 15, 20);
					for (int k = 0; (double)k < (double)j + num6 + (double)num8; k++)
					{
						if ((double)k < (double)j + num6 * 0.75 - 3.0)
						{
							Tile t10 = Main.tile[num7,  k];
							t10.HasTile = false;
							if (k > j)
							{
								Main.tile[num7, k].LiquidAmount = byte.MaxValue;
								Tile t11 = Main.tile[num7,  k];
								t11.LiquidType = LiquidID.Water;
							}
							else if (k == j)
							{
								Main.tile[num7, k].LiquidAmount = 127;
								if (GenVars.shellStartXLeft == 0)
								{
									GenVars.shellStartXLeft = num7;
								}
							}
						}
						else if (k > j)
						{
							Main.tile[num7, k].TileType = TileID.Sand;
							Tile t12 = Main.tile[num7,  k];
							t12.HasTile = true;
						}
						Main.tile[num7, k].WallType = WallID.None;
					}
				}
			}
			else
			{
				num2 = Main.maxTilesX - ctx.HashRange(i, 5023, GenVars.oceanWaterStartRandomMin, GenVars.oceanWaterStartRandomMax);
				num3 = Main.maxTilesX;
				if (GenVars.dungeonSide == -1)
				{
					num2 = Main.maxTilesX - GenVars.oceanWaterForcedJungleLength;
				}
				int num9 = GenVars.rightBeachStart + num;
				if (num2 < num9)
				{
					num2 = num9;
				}
				double num10 = 1.0;
				int num11 = 0;
				int l;
				for (l = 0; !Main.tile[num2, l].HasTile; l++)
				{
				}
				GenVars.shellStartXRight = 0;
				GenVars.shellStartYRight = l;
				l += ctx.HashRange(i, 5024, 1, 5);
				for (int m = num2; m < num3; m++)
				{
					if (m < num3 - 30)
					{
						num11++;
						num10 = WorldGenHelper.TuneOceanDepth(ctx, num11, num11, num10, floridaStyle2);
					}
					else
					{
						num10 += 1.0;
					}
					int num12 = ctx.HashRange(m, 5025, 15, 20);
					for (int n = 0; (double)n < (double)l + num10 + (double)num12; n++)
					{
						if ((double)n < (double)l + num10 * 0.75 - 3.0)
						{
							Tile t13 = Main.tile[m,  n];
							t13.HasTile = false;
							if (n > l)
							{
								Main.tile[m, n].LiquidAmount = byte.MaxValue;
								Tile t14 = Main.tile[m,  n];
								t14.LiquidType = LiquidID.Water;
							}
							else if (n == l)
							{
								Main.tile[m, n].LiquidAmount = 127;
								if (GenVars.shellStartXRight == 0)
								{
									GenVars.shellStartXRight = m;
								}
							}
						}
						else if (n > l)
						{
							Main.tile[m, n].TileType = TileID.Sand;
							Tile t15 = Main.tile[m,  n];
							t15.HasTile = true;
						}
						Main.tile[m, n].WallType = WallID.None;
					}
				}
			}
		}
	}

	private void PassGems(ChunkGenContext ctx)
	{
		Main.tileSolid[484] = false;
		for (int i = 63; i <= 68; i++)
		{
			double value = (double)(i - 63) / 6.0;
			double num = 0.0;
			switch (i)
			{
			case 67:
				num = (double)Main.maxTilesX * 0.5;
				break;
			case 66:
				num = (double)Main.maxTilesX * 0.45;
				break;
			case 63:
				num = (double)Main.maxTilesX * 0.3;
				break;
			case 65:
				num = (double)Main.maxTilesX * 0.25;
				break;
			case 64:
				num = (double)Main.maxTilesX * 0.1;
				break;
			case 68:
				num = (double)Main.maxTilesX * 0.05;
				break;
			}
			num *= 0.2;
			for (int j = 0; (double)j < num; j++)
			{
				int num2 = ctx.HashRange(i * 10000 + j, 4641, 0, Main.maxTilesX);
				int num3 = ctx.HashRange(i * 10000 + j, 4642, (int)Main.worldSurface, Main.maxTilesY);
				int attempts = 0;
				while (Main.tile[num2, num3].TileType != TileID.Stone && attempts < 50)
				{
					num2 = ctx.HashRange(i * 10000 + j + attempts, 4643, 0, Main.maxTilesX);
					num3 = ctx.HashRange(i * 10000 + j + attempts, 4644, (int)Main.worldSurface, Main.maxTilesY);
					attempts++;
				}
				if (attempts < 50)
				{
					WorldGenHelper.TileRunner(ctx, num2, num3, ctx.HashRange(i * 10000 + j, 4645, 2, 6), ctx.HashRange(i * 10000 + j, 4646, 3, 7), i);
				}
			}
		}
		// 宝石沙滑落：使用 chunk-local 坐标
		for (int k = 0; k < 2; k++)
		{
			int num4 = 1;
			int num5 = 5;
			int num6 = Main.maxTilesX - 5;
			if (k == 1)
			{
				num4 = -1;
				num5 = Main.maxTilesX - 5;
				num6 = 5;
			}
			for (int l = num5; l != num6; l += num4)
			{
				if (l <= GenVars.UndergroundDesertLocation.Left || l >= GenVars.UndergroundDesertLocation.Right)
				{
					for (int m = 10; m < Main.maxTilesY - 10; m++)
					{
						if (Main.tile[l, m].HasTile && Main.tile[l, m + 1].HasTile && Main.tileSand[Main.tile[l, m].TileType] && Main.tileSand[Main.tile[l, m + 1].TileType])
						{
							ushort type = Main.tile[l, m].TileType;
							int x = l + num4;
							int n = m + 1;
							if (!Main.tile[x, m].HasTile && !Main.tile[x, n].HasTile)
							{
								for (; !Main.tile[x, n].HasTile; n++)
								{
								}
								n--;
								Tile t16 = Main.tile[l,  m];
								t16.HasTile = false;
								Tile t17 = Main.tile[x,  n];
								t17.HasTile = true;
								t17.TileType = type;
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
			bool flag = false;
			int num = 0;
			for (int num2 = Main.maxTilesY - 1; num2 > 0; num2--)
			{
				if (WorldGenHelper.SolidOrSlopedTile(ctx, i, num2))
				{
					ushort type = Main.tile[i, num2].TileType;
					if (flag && num2 < (int)Main.worldSurface && num2 != num - 1 && TileID.Sets.Falling[type])
					{
						for (int j = num2; j < num; j++)
						{
							Main.tile[i, j].ResetToType(type);
						}
					}
					flag = true;
					num = num2;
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
				int num = ctx.HashRange(i, 4648, 55, 95);
				if (i == 1)
				{
					num = ctx.HashRange(i, 4649, Main.maxTilesX - 95, Main.maxTilesX - 55);
				}
				int j;
				for (j = 0; !Main.tile[num, j].HasTile; j++)
				{
				}
				oceanCave(num, j);
			}
		}
	}

	private void PassShimmer(ChunkGenContext ctx)
	{
		int num = 50;
		int num2 = (int)(Main.worldSurface + Main.rockLayer) / 2 + num;
		int num3 = (int)((double)((Main.maxTilesY - 250) * 2) + Main.rockLayer) / 3;
		if (num3 > Main.maxTilesY - 330 - 100 - 30)
		{
			num3 = Main.maxTilesY - 330 - 100 - 30;
		}
		if (num3 <= num2)
		{
			num3 = num2 + 50;
		}
		int num4 = ctx.HashRange(0, 5040, num2, num3);
		int num5 = ((GenVars.dungeonSide < 0) ? ctx.HashRange(0, 5041, (int)((double)Main.maxTilesX * 0.89), Main.maxTilesX - 200) : ctx.HashRange(0, 5042, 200, (int)((double)Main.maxTilesX * 0.11)));
		int num6 = (int)Main.worldSurface + 150;
		int num7 = (int)(Main.rockLayer + Main.worldSurface + 200.0) / 2;
		if (num7 <= num6)
		{
			num7 = num6 + 50;
		}
		if (tenthAnniversaryWorldGen)
		{
			num4 = ctx.HashRange(1, 5043, num6, num7);
		}
		int num8 = 0;
		while (!ShimmerMakeBiome(num5, num4))
		{
			num8++;
			if (tenthAnniversaryWorldGen && num8 < 10000)
			{
				num4 = ctx.HashRange(num8 * 2, 5044, num6, num7);
				num5 = ((GenVars.dungeonSide < 0) ? ctx.HashRange(num8 * 2, 5045, (int)((double)Main.maxTilesX * 0.89), Main.maxTilesX - 200) : ctx.HashRange(num8 * 2, 5046, 200, (int)((double)Main.maxTilesX * 0.11)));
			}
			else if (num8 > 20000)
			{
				num4 = ctx.HashRange(num8 * 2 + 1, 5047, (int)Main.worldSurface + 100 + 20, num3);
				num5 = ((GenVars.dungeonSide < 0) ? ctx.HashRange(num8 * 2 + 1, 5048, (int)((double)Main.maxTilesX * 0.8), Main.maxTilesX - 200) : ctx.HashRange(num8 * 2 + 1, 5049, 200, (int)((double)Main.maxTilesX * 0.2)));
			}
			else
			{
				num4 = ctx.HashRange(num8 * 2 + 2, 5050, (int)(Main.worldSurface + Main.rockLayer) / 2 + 20, num3);
				num5 = ((GenVars.dungeonSide < 0) ? ctx.HashRange(num8 * 2 + 2, 5051, (int)((double)Main.maxTilesX * 0.89), Main.maxTilesX - 200) : ctx.HashRange(num8 * 2 + 2, 5052, 200, (int)((double)Main.maxTilesX * 0.11)));
			}
		}
		GenVars.shimmerPosition = new Vector2D((double)num5, (double)num4);
		int num9 = 200;
		GenVars.structures.AddProtectedStructure(new Rectangle(num5 - num9 / 2, num4 - num9 / 2, num9, num9));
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
		if (Main.tenthAnniversaryWorld)
		{
			int x = undergroundDesertLocation.Center.X;
			int j = undergroundDesertLocation.Top - 10;
			Pyramid(x, j);
		}
		for (int i = 0; i < GenVars.numPyr; i++)
		{
			int num = GenVars.PyrX[i];
			int k = GenVars.PyrY[i];
			if (num > 300 && num < Main.maxTilesX - 300 && (GenVars.dungeonSide >= 0 || !((double)num < (double)GenVars.dungeonX + (double)Main.maxTilesX * 0.15)) && (GenVars.dungeonSide <= 0 || !((double)num > (double)GenVars.dungeonX - (double)Main.maxTilesX * 0.15)) && (!Main.tenthAnniversaryWorld || !undergroundDesertLocation.Contains(num, k)))
			{
				for (; !Main.tile[num, k].HasTile && (double)k < Main.worldSurface; k++)
				{
				}
				if (!((double)k >= Main.worldSurface) && Main.tile[num, k].TileType == TileID.Sand)
				{
					int num2 = Main.maxTilesX;
					for (int l = 0; l < i; l++)
					{
						int num3 = Math.Abs(num - GenVars.PyrX[l]);
						if (num3 < num2)
						{
							num2 = num3;
						}
					}
					int num4 = 220;
					if (drunkWorldGen)
					{
						num4 /= 2;
					}
					if (num2 >= num4)
					{
						k--;
						Pyramid(num, k);
					}
				}
			}
		}
	}

	private void PassDirtRockWallRunner(ChunkGenContext ctx)
	{
		for (int i = 0; i < ctx.Geometry.Width; i++)
		{
			int num = ctx.HashRange(i, 5053, 10, Main.maxTilesX - 10);
			int num2 = ctx.HashRange(i, 5054, 10, (int)Main.worldSurface);
			if (Main.tile[num, num2].WallType == WallID.DirtUnsafe)
			{
				DirtyRockRunner(num, num2);
			}
		}
	}

	private void PassLivingTrees(ChunkGenContext ctx)
	{
		int num = 200;
		double num2 = (double)Main.maxTilesX / 4200.0;
		int num3 = ctx.HashRange(0, 5055, 0, (int)(2.0 * num2) + 1);
		if (num3 == 0 && ctx.HashRange(0, 5056, 0, 2) == 0)
		{
			num3++;
		}
		if (drunkWorldGen)
		{
			num3 += (int)(2.0 * num2);
		}
		else if (Main.tenthAnniversaryWorld)
		{
			num3 += (int)(3.0 * num2);
		}
		else if (remixWorldGen)
		{
			num3 += (int)(2.0 * num2);
		}
		for (int i = 0; i < num3; i++)
		{
			bool flag = false;
			int num4 = 0;
			while (!flag)
			{
				num4++;
				if (num4 > Main.maxTilesX / 2)
				{
					flag = true;
				}
				int num5 = ctx.HashRange(i * 1000 + num4, 5057, beachDistance, Main.maxTilesX - beachDistance);
				if (tenthAnniversaryWorldGen && !remixWorldGen)
				{
					num5 = ctx.HashRange(i * 1000 + num4, 5058, (int)((double)Main.maxTilesX * 0.15), (int)((float)Main.maxTilesX * 0.85f));
				}
				if (num5 <= Main.maxTilesX / 2 - num || num5 >= Main.maxTilesX / 2 + num)
				{
					int j;
					for (j = 0; !Main.tile[num5, j].HasTile && (double)j < Main.worldSurface; j++)
					{
					}
					if (Main.tile[num5, j].TileType == TileID.Dirt)
					{
						j--;
						if (j > 150)
						{
							bool flag2 = true;
							for (int k = num5 - 50; k < num5 + 50; k++)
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
											flag2 = false;
											break;
										}
									}
								}
							}
							for (int m = 0; m < GenVars.numMCaves; m++)
							{
								if (num5 > GenVars.mCaveX[m] - 50 && num5 < GenVars.mCaveX[m] + 50)
								{
									flag2 = false;
									break;
								}
							}
							if (flag2)
							{
								flag = GrowLivingTree(num5, j);
								if (flag)
								{
									for (int n = -1; n <= 1; n++)
									{
										if (n != 0)
										{
											int num6 = num5;
											int num7 = ctx.HashRange(i * 100 + n, 5057, 0, 4);
											if (drunkWorldGen || Main.tenthAnniversaryWorld)
											{
												num7 += ctx.HashRange(i * 100 + n, 5058, 2, 5);
											}
											else if (remixWorldGen)
											{
												num7 += ctx.HashRange(i * 100, 5059, 1, 6);
											}
											for (int num8 = 0; num8 < num7; num8++)
											{
												num6 += ctx.HashRange(i * 100 + num8, 5060, 13, 31) * n;
												if (num6 <= Main.maxTilesX / 2 - num || num6 >= Main.maxTilesX / 2 + num)
												{
													int num9 = j;
													if (Main.tile[num6, num9].HasTile)
													{
														while (Main.tile[num6, num9].HasTile)
														{
															num9--;
														}
													}
													else
													{
														for (; !Main.tile[num6, num9].HasTile; num9++)
														{
														}
														num9--;
													}
													flag2 = true;
													for (int num10 = num5 - 50; num10 < num5 + 50; num10++)
													{
														for (int num11 = j - 50; num11 < j + 50; num11++)
														{
															if (Main.tile[num10, num11].HasTile)
															{
																switch (Main.tile[num10, num11].TileType)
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
																	flag2 = false;
																	break;
																}
															}
														}
													}
													if (flag2)
													{
														GrowLivingTree(num6, num9, patch: true);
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
		int num = (int)((double)(Main.maxTilesX * Main.maxTilesY) * 3.3E-06);
		if (remixWorldGen)
		{
			num *= 3;
		}
		for (int i = 0; i < num; i++)
		{
			for (int j = 0; j < 10000; j++)
			{
				int num2 = ctx.HashRange(i * 10000 + j, 5061, 281, Main.maxTilesX - 3 - 280);
				while ((double)num2 > (double)Main.maxTilesX * 0.45 && (double)num2 < (double)Main.maxTilesX * 0.55)
				{
					num2 = ctx.HashRange(i * 10000 + j, 5062, 281, Main.maxTilesX - 3 - 280);
				}
				int num3 = ctx.HashRange(i * 10000 + j, 5063, (int)(Main.worldSurface * 2.0 + Main.rockLayer) / 3, (int)(Main.rockLayer + (double)((Main.maxTilesY - 350) * 2)) / 3);
				if (remixWorldGen)
				{
					num3 = ctx.HashRange(i * 10000 + j, 5064, 100, (int)((double)Main.maxTilesY * 0.9));
				}
				while (WorldGenHelper.OceanDepths(ctx, num2, num3) || Vector2D.Distance(new Vector2D((double)num2, (double)num3), GenVars.shimmerPosition) < (double)shimmerSafetyDistance)
				{
					num2 = ctx.HashRange(i * 10000 + j, 5065, 281, Main.maxTilesX - 3 - 280);
					while ((double)num2 > (double)Main.maxTilesX * 0.45 && (double)num2 < (double)Main.maxTilesX * 0.55)
					{
						num2 = ctx.HashRange(i * 10000 + j, 5066, 281, Main.maxTilesX - 3 - 280);
					}
					num3 = ctx.HashRange(i * 10000 + j, 5067, (int)(Main.worldSurface * 2.0 + Main.rockLayer) / 3, (int)(Main.rockLayer + (double)((Main.maxTilesY - 350) * 2)) / 3);
					if (remixWorldGen)
					{
						num3 = ctx.HashRange(i * 10000 + j, 5068, 100, (int)((double)Main.maxTilesY * 0.9));
					}
				}
				int style = (crimson ? 1 : 0);
				if (drunkWorldGen)
				{
					style = ((GenVars.crimsonLeft ? (num2 < Main.maxTilesX / 2) : (num2 >= Main.maxTilesX / 2)) ? 1 : 0);
				}
				if (!IsTileNearby(num2, num3, 26, 3))
				{
					WorldGenHelper.Place3x2(ctx, num2, num3, 26, style);
				}
				if (Main.tile[num2, num3].TileType == TileID.DemonAltar)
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
		int num = 0;
		long num2 = 0L;
		double num3 = 0.25;
		bool flag = false;
		while (true)
		{
			int num4 = (int)Main.rockLayer;
			int num5 = Main.maxTilesY - 500;
			if (num4 > num5 - 1)
			{
				num4 = num5 - 1;
			}
			int num6 = ctx.HashRange(num, 5069, num4, num5);
			int x = (int)(((ctx.HashDouble(num, 5070) * num3 + 0.1) * (double)(-GenVars.dungeonSide) + 0.5) * (double)Main.maxTilesX);
			if (remixWorldGen)
			{
				if (notTheBees)
				{
					x = ((GenVars.dungeonSide <= 0) ? ctx.HashRange(num, 5071, (int)((double)Main.maxTilesX * 0.6), (int)((double)Main.maxTilesX * 0.8)) : ctx.HashRange(num, 5072, (int)((double)Main.maxTilesX * 0.2), (int)((double)Main.maxTilesX * 0.4)));
				}
				else
				{
					x = ctx.HashRange(num, 5073, (int)((double)Main.maxTilesX * 0.2), (int)((double)Main.maxTilesX * 0.8));
					while ((double)x > (double)Main.maxTilesX * 0.4 && (double)x < (double)Main.maxTilesX * 0.6)
					{
						x = ctx.HashRange(num, 5074, (int)((double)Main.maxTilesX * 0.2), (int)((double)Main.maxTilesX * 0.8));
					}
				}
				while (Main.tile[x, num6].HasTile || Main.tile[x, num6].WallType > WallID.None || (double)num6 > Main.worldSurface - 5.0)
				{
					num6--;
				}
				num6++;
				if (Main.tile[x, num6].HasTile && (Main.tile[x, num6].TileType == TileID.JungleGrass || Main.tile[x, num6].TileType == TileID.Mud))
				{
					int num7 = 10;
					bool flag2 = false;
					for (int i = x - num7; i <= i + num7; i++)
					{
						for (int j = num6 - num7; j < num7; j++)
						{
							if (Main.tile[i, j].TileType == TileID.LivingWood || Main.tileDungeon[Main.tile[i, j].TileType])
							{
								flag2 = true;
							}
						}
					}
					if (!flag2)
					{
						flag = true;
						num6 -= 10 + ctx.HashRange(num, 5075, 0, 10);
						makeTemple(x, num6);
						break;
					}
				}
			}
			else if (Main.tile[x, num6].HasTile && Main.tile[x, num6].TileType == TileID.JungleGrass)
			{
				flag = true;
				makeTemple(x, num6);
				break;
			}
			if (num2++ > 2000000)
			{
				if (num3 == 0.35)
				{
					num++;
					if (num > 10)
					{
						break;
					}
				}
				num3 = Math.Min(0.35, num3 + 0.05);
				num2 = 0L;
			}
		}
		if (!flag)
		{
			int x2 = Main.maxTilesX - GenVars.dungeonX;
			int y = (int)Main.rockLayer + 100;
			if (remixWorldGen)
			{
				x2 = (notTheBees ? ((GenVars.dungeonSide > 0) ? ((int)((double)Main.maxTilesX * 0.3)) : ((int)((double)Main.maxTilesX * 0.7))) : ((GenVars.dungeonSide > 0) ? ((int)((double)Main.maxTilesX * 0.4)) : ((int)((double)Main.maxTilesX * 0.6))));
			}
			makeTemple(x2, y);
		}
	}

	private void PassHives(ChunkGenContext ctx)
	{
		double num = (double)Main.maxTilesX / 4200.0;
		double num2 = 1 + ctx.HashRange(0, 5100, (int)(5.0 * num), (int)(8.0 * num));
		if (drunkWorldGen)
		{
			num2 *= 0.667;
		}
		int num3 = 10000;
		HiveBiome hiveBiome = GenVars.configuration.CreateBiome<HiveBiome>();
		HoneyPatchBiome honeyPatchBiome = GenVars.configuration.CreateBiome<HoneyPatchBiome>();
		while (num2 > 0.0 && num3 > 0)
		{
			num3--;
			Point val = RandomWorldPoint((int)(Main.worldSurface + Main.rockLayer) >> 1, 20, 300, 20);
			if (drunkWorldGen)
			{
				RandomWorldPoint((int)Main.worldSurface, 20, 300, 20);
			}
			if (hiveBiome.Place(val, GenVars.structures))
			{
				num2 -= 1.0;
				int num4 = ctx.HashRange(num3, 5101, 0, 5);
				int num5 = 0;
				int num6 = 10000;
				while (num5 < num4 && num6 > 0)
				{
					double num7 = ctx.HashRange(num5 * 100 + num6, 5102, 30, 91);
					double num8 = ctx.HashRange(num5 * 100 + num6, 5103, 0, 6283) / 1000.0;
					int num9 = (int)(Math.Cos(num8) * num7) + val.X;
					int num10 = (int)(Math.Sin(num8) * num7) + val.Y;
					num6--;
					if (num9 > 50 && num9 < Main.maxTilesX - 50 && honeyPatchBiome.Place(new Point(num9, num10), GenVars.structures))
					{
						num5++;
					}
				}
			}
		}
	}

	private void PassJungleChests(ChunkGenContext ctx)
	{
		int num = ctx.HashRange(0, 5110, 40, Main.maxTilesX - 40);
		int num2 = ctx.HashRange(0, 5111, (int)(Main.worldSurface + Main.rockLayer) / 2, Main.maxTilesY - 400);
		double num3 = ctx.HashRange(0, 5112, 7, 12);
		num3 *= (double)Main.maxTilesX / 4200.0;
		int num4 = 0;
		Rectangle area = default(Rectangle);
		for (int i = 0; (double)i < num3; i++)
		{
			bool flag = true;
			while (flag)
			{
				num4++;
				num = ctx.HashRange(i * 100 + num4, 5083, 40, Main.maxTilesX / 2 - 40);
				if (GenVars.dungeonSide < 0)
				{
					num += Main.maxTilesX / 2;
				}
				num2 = ctx.HashRange(i * 100 + num4, 5084, (int)(Main.worldSurface + Main.rockLayer) / 2, Main.maxTilesY - 400);
				int num5 = ctx.HashRange(i * 100 + num4, 5085, 2, 4);
				int num6 = ctx.HashRange(i * 100 + num4, 5086, 2, 4);
				area = new Rectangle(num - num5 - 1, num2 - num6 - 1, num5 + 1, num6 + 1);
				if (Main.tile[num, num2].TileType == TileID.JungleGrass)
				{
					int num7 = 30;
					flag = false;
					for (int j = num - num7; j < num + num7; j += 3)
					{
						for (int k = num2 - num7; k < num2 + num7; k += 3)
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
					ushort num8 = 0;
					if (GenVars.jungleHut == 119)
					{
						num8 = 23;
					}
					else if (GenVars.jungleHut == 120)
					{
						num8 = 24;
					}
					else if (GenVars.jungleHut == 158)
					{
						num8 = 42;
					}
					else if (GenVars.jungleHut == 175)
					{
						num8 = 45;
					}
					else if (GenVars.jungleHut == 45)
					{
						num8 = 10;
					}
					for (int l = num - num5 - 1; l <= num + num5 + 1; l++)
					{
						for (int m = num2 - num6 - 1; m <= num2 + num6 + 1; m++)
						{
							Tile t18 = Main.tile[l,  m];
							t18.HasTile = true;
							t18.TileType = GenVars.jungleHut;
							t18.LiquidAmount = 0;
							t18.LiquidType = LiquidID.Water;
						}
					}
					for (int n = num - num5; n <= num + num5; n++)
					{
						for (int num9 = num2 - num6; num9 <= num2 + num6; num9++)
						{
							Tile t19 = Main.tile[n,  num9];
							t19.HasTile = false;
							t19.WallType = num8;
						}
					}
					bool flag2 = false;
					int num10 = 0;
					while (!flag2 && num10 < 100)
					{
						num10++;
						int num11 = ctx.HashRange(i * 100 + num10, 5087, num - num5, num + num5 + 1);
						int num12 = ctx.HashRange(i * 100 + num10, 5088, num2 - num6, num2 + num6 - 2);
						WorldGenHelper.PlaceTile(ctx, num11, num12, 4, mute: true, forced: false, -1, 3);
						if (TileID.Sets.Torch[Main.tile[num11, num12].TileType])
						{
							flag2 = true;
						}
					}
					for (int num13 = num - num5 - 1; num13 <= num + num5 + 1; num13++)
					{
						for (int num14 = num2 + num6 - 2; num14 <= num2 + num6; num14++)
						{
							Tile t20 = Main.tile[num13,  num14];
							t20.HasTile = false;
						}
					}
					for (int num15 = num - num5 - 1; num15 <= num + num5 + 1; num15++)
					{
						for (int num16 = num2 + num6 - 2; num16 <= num2 + num6 - 1; num16++)
						{
							Tile t21 = Main.tile[num15,  num16];
							t21.HasTile = false;
						}
					}
					for (int num17 = num - num5 - 1; num17 <= num + num5 + 1; num17++)
					{
						int num18 = 4;
						int num19 = num2 + num6 + 2;
						while (!Main.tile[num17, num19].HasTile && num19 < Main.maxTilesY && num18 > 0)
						{
							Tile t22 = Main.tile[num17,  num19];
							t22.HasTile = true;
							t22.TileType = TileID.Mud;
							num19++;
							num18--;
						}
					}
					num5 -= ctx.HashRange(i * 100, 5089, 1, 3);
					int num20 = num2 - num6 - 2;
					while (num5 > -1)
					{
						for (int num21 = num - num5 - 1; num21 <= num + num5 + 1; num21++)
						{
							Tile t23 = Main.tile[num21,  num20];
							t23.HasTile = true;
							t23.TileType = GenVars.jungleHut;
						}
						num5 -= ctx.HashRange(i * 100 + num20, 5090, 1, 3);
						num20--;
					}
					GenVars.JChestX[GenVars.numJChests] = num;
					GenVars.JChestY[GenVars.numJChests] = num2;
					GenVars.structures.AddProtectedStructure(area);
					GenVars.numJChests++;
					num4 = 0;
				}
				else if (num4 > Main.maxTilesX * 10)
				{
					i++;
					num4 = 0;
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
		Liquid.QuickWater(3);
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
				int num7 = 10;
				if (num > num7)
				{
					num7 = num;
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
						int num = j;
						while (num > 100)
						{
							num--;
							if (Main.tile[x, num].HasTile)
							{
								break;
							}
							Main.tile[x, num].LiquidAmount = 0;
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
			int num = Main.maxTilesX / 2100;
			num += ctx.HashRange(0, 4650, 0, 2);
			for (int i = 0; i < num; i++)
			{
				int num2 = beachDistance + 300;
				int num3 = Main.maxTilesX * 2;
				while (num3 > 0)
				{
					num3--;
					int x = ctx.HashRange(i * 1000 + num3, 4651, num2, Main.maxTilesX - num2);
					int y = ctx.HashRange(i * 1000 + num3, 4652, 100, (int)Main.worldSurface);
					if (PlaceOasis(x, y))
					{
						num3 = -1;
					}
				}
			}
		}
	}

	private void PassShellPiles(ChunkGenContext ctx)
	{
		if (dontStarveWorldGen)
		{
			int num = (int)(5.0 * ((double)Main.maxTilesX / 4200.0));
			int num2 = 0;
			int num3 = 100;
			int num4 = Main.maxTilesX / 2;
			int num5 = num4 - num3;
			int num6 = num4 + num3;
			for (int i = 0; i < 80; i++)
			{
				int num7 = ctx.HashRange(i, 4653, 100, Main.maxTilesX - 100);
				if (num7 >= num5 && num7 <= num6)
				{
					num7 = ctx.HashRange(i + 100, 4654, 100, Main.maxTilesX - 100);
					if (num7 >= num5 && num7 <= num6)
					{
						continue;
					}
				}
				int y = (int)Main.worldSurface / 2;
				if (MarblePileWithStatues(num7, y))
				{
					num2++;
					if (num2 >= num)
					{
						break;
					}
				}
			}
		}
		if (!notTheBees)
		{
			if (ctx.HashRange(0, 4655, 0, 2) == 0)
			{
				int shellStartXLeft = GenVars.shellStartXLeft;
				int shellStartYLeft = GenVars.shellStartYLeft;
				for (int j = shellStartXLeft - 20; j <= shellStartXLeft + 20; j++)
				{
					for (int k = shellStartYLeft - 10; k <= shellStartYLeft + 10; k++)
					{
						if (Main.tile[j, k].HasTile && Main.tile[j, k].TileType == TileID.Sand && !Main.tile[j, k - 1].HasTile && Main.tile[j, k - 1].LiquidAmount == 0 && !Main.tile[j - 1, k].HasTile && Main.tile[j - 1, k].LiquidAmount > 0)
						{
							GenVars.shellStartXLeft = j;
							GenVars.shellStartYLeft = k;
						}
					}
				}
				GenVars.shellStartYLeft -= 50;
				GenVars.shellStartXLeft -= ctx.HashRange(0, 4656, 0, 5);
				if (ctx.HashRange(0, 4657, 0, 2) == 0)
				{
					GenVars.shellStartXLeft -= ctx.HashRange(0, 4658, 0, 10);
				}
				if (ctx.HashRange(0, 4659, 0, 3) == 0)
				{
					GenVars.shellStartXLeft -= ctx.HashRange(0, 4660, 0, 15);
				}
				if (ctx.HashRange(0, 4661, 0, 4) != 0)
				{
					ShellPile(GenVars.shellStartXLeft, GenVars.shellStartYLeft);
				}
				int maxValue = ctx.HashRange(0, 4662, 2, 4);
				if (ctx.HashRange(0, 4663, 0, maxValue) == 0)
				{
					ShellPile(GenVars.shellStartXLeft - ctx.HashRange(0, 4664, 10, 35), GenVars.shellStartYLeft);
				}
				if (ctx.HashRange(0, 4665, 0, maxValue) == 0)
				{
					ShellPile(GenVars.shellStartXLeft - ctx.HashRange(0, 4666, 40, 65), GenVars.shellStartYLeft);
				}
				if (ctx.HashRange(0, 4667, 0, maxValue) == 0)
				{
					ShellPile(GenVars.shellStartXLeft - ctx.HashRange(0, 4668, 70, 95), GenVars.shellStartYLeft);
				}
				if (ctx.HashRange(0, 4669, 0, maxValue) == 0)
				{
					ShellPile(GenVars.shellStartXLeft - ctx.HashRange(0, 4670, 100, 125), GenVars.shellStartYLeft);
				}
				if (ctx.HashRange(0, 4671, 0, maxValue) == 0)
				{
					ShellPile(GenVars.shellStartXLeft + ctx.HashRange(0, 4672, 10, 25), GenVars.shellStartYLeft);
				}
			}
			if (ctx.HashRange(1, 4673, 0, 2) == 0)
			{
				int shellStartXRight = GenVars.shellStartXRight;
				int shellStartYRight = GenVars.shellStartYRight;
				for (int l = shellStartXRight - 20; l <= shellStartXRight + 20; l++)
				{
					for (int m = shellStartYRight - 10; m <= shellStartYRight + 10; m++)
					{
						if (Main.tile[l, m].HasTile && Main.tile[l, m].TileType == TileID.Sand && !Main.tile[l, m - 1].HasTile && Main.tile[l, m - 1].LiquidAmount == 0 && !Main.tile[l + 1, m].HasTile && Main.tile[l + 1, m].LiquidAmount > 0)
						{
							GenVars.shellStartXRight = l;
							GenVars.shellStartYRight = m;
						}
					}
				}
				GenVars.shellStartYRight -= 50;
				GenVars.shellStartXRight += ctx.HashRange(1, 4674, 0, 5);
				if (ctx.HashRange(1, 4675, 0, 2) == 0)
				{
					GenVars.shellStartXLeft += ctx.HashRange(1, 4676, 0, 10);
				}
				if (ctx.HashRange(1, 4677, 0, 3) == 0)
				{
					GenVars.shellStartXLeft += ctx.HashRange(1, 4678, 0, 15);
				}
				if (ctx.HashRange(1, 4679, 0, 4) != 0)
				{
					ShellPile(GenVars.shellStartXRight, GenVars.shellStartYRight);
				}
				int maxValue2 = ctx.HashRange(1, 4680, 2, 4);
				if (ctx.HashRange(1, 4681, 0, maxValue2) == 0)
				{
					ShellPile(GenVars.shellStartXRight + ctx.HashRange(1, 4682, 10, 35), GenVars.shellStartYRight);
				}
				if (ctx.HashRange(1, 4683, 0, maxValue2) == 0)
				{
					ShellPile(GenVars.shellStartXRight + ctx.HashRange(1, 4684, 40, 65), GenVars.shellStartYRight);
				}
				if (ctx.HashRange(1, 4685, 0, maxValue2) == 0)
				{
					ShellPile(GenVars.shellStartXRight + ctx.HashRange(1, 4686, 70, 95), GenVars.shellStartYRight);
				}
				if (ctx.HashRange(1, 4687, 0, maxValue2) == 0)
				{
					ShellPile(GenVars.shellStartXRight + ctx.HashRange(1, 4688, 100, 125), GenVars.shellStartYRight);
				}
				if (ctx.HashRange(1, 4689, 0, maxValue2) == 0)
				{
					ShellPile(GenVars.shellStartXRight - ctx.HashRange(1, 4690, 10, 25), GenVars.shellStartYRight);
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
			double num = (double)i / (double)ctx.Geometry.Width;
			for (int j = 20; j < Main.maxTilesY - 20; j++)
			{
				if (WorldGenHelper.SolidTile(ctx, i, j) && !Main.tile[i - 1, j].HasTile && WorldGenHelper.SolidTile(ctx, i, j + 1) && !Main.tile[i + 1, j].HasTile && (Main.tile[i - 1, j].LiquidAmount > 0 || Main.tile[i + 1, j].LiquidAmount > 0))
				{
					bool flag = true;
					int num2 = ctx.HashRange(i * 100 + j, 5091, 8, 20);
					int num3 = ctx.HashRange(i * 100 + j, 5092, 8, 20);
					num2 = j - num2;
					num3 += j;
					for (int k = num2; k <= num3; k++)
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
			double num4 = (double)l / (double)ctx.Geometry.Width;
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
		double num = (double)(Main.maxTilesX * Main.maxTilesY) / 5040000.0;
		int num2 = (int)(300.0 * num);
		int num3 = num2;
		ShapeData shapeData = new ShapeData();
		int attemptIdx = 0;
		while (num2 > 0 && attemptIdx < num3 * 10)
		{
			attemptIdx++;
			Point val = RandomWorldPoint((int)GenVars.worldSurface, 2, 190, 2);
			while (Vector2D.Distance(new Vector2D((double)val.X, (double)val.Y), GenVars.shimmerPosition) < (double)shimmerSafetyDistance)
			{
				val = RandomWorldPoint((int)GenVars.worldSurface, 2, 190, 2);
			}
			Tile tile = Main.tile[val.X, val.Y];
			Tile tile2 = Main.tile[val.X, val.Y - 1];
			ushort num4 = 0;
			if (tile.TileType == TileID.JungleGrass)
			{
				num4 = (ushort)(204 + ctx.HashRange(attemptIdx, 4691, 0, 4));
			}
			else if (tile.TileType == TileID.Stone && tile2.WallType == WallID.None)
			{
				num4 = ((!remixWorldGen) ? (((double)val.Y < GenVars.rockLayer) ? ((ushort)(196 + ctx.HashRange(attemptIdx, 4692, 0, 4))) : ((val.Y >= GenVars.lavaLine) ? ((ushort)(208 + ctx.HashRange(attemptIdx, 4693, 0, 4))) : ((ushort)(212 + ctx.HashRange(attemptIdx, 4694, 0, 4))))) : (((double)val.Y > GenVars.rockLayer) ? ((ushort)(196 + ctx.HashRange(attemptIdx, 4695, 0, 4))) : ((val.Y <= GenVars.lavaLine || ctx.HashRange(attemptIdx, 4696, 0, 2) != 0) ? ((ushort)(212 + ctx.HashRange(attemptIdx, 4697, 0, 4))) : ((ushort)(208 + ctx.HashRange(attemptIdx, 4698, 0, 4))))));
			}
			if (tile.HasTile && num4 != 0 && !tile2.HasTile)
			{
				bool foundInvalidTile = false;
				bool flag = ((tile.TileType != TileID.JungleGrass) ? WorldUtils.Gen(new Point(val.X, val.Y - 1), new ShapeFloodFill(1000), Actions.Chain(new Modifiers.IsNotSolid(), new Actions.Blank().Output(shapeData), new Actions.ContinueWrapper(Actions.Chain(new Modifiers.IsTouching(true, 60, 147, 161, 396, 397, 70, 191), new Modifiers.IsTouching(true, 147, 161, 396, 397, 70, 191), new Actions.Custom(delegate
				{
					foundInvalidTile = true;
					return true;
				}))))) : WorldUtils.Gen(new Point(val.X, val.Y - 1), new ShapeFloodFill(1000), Actions.Chain(new Modifiers.IsNotSolid(), new Actions.Blank().Output(shapeData), new Actions.ContinueWrapper(Actions.Chain(new Modifiers.IsTouching(true, 147, 161, 396, 397, 70, 191), new Actions.Custom(delegate
				{
					foundInvalidTile = true;
					return true;
				}))))));
				if (shapeData.Count > 50 && flag && !foundInvalidTile)
				{
					WorldUtils.Gen(new Point(val.X, val.Y), new ModShapes.OuterOutline(shapeData, useDiagonals: true, useInterior: true), Actions.Chain(new Modifiers.SkipWalls(87), new Actions.PlaceWall(num4)));
					num2--;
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
		double num = (double)(Main.maxTilesX * Main.maxTilesY) * 2E-05;
		if (tenthAnniversaryWorldGen)
		{
			num *= 1.2;
		}
		if (Main.starGame)
		{
			num *= Main.starGameMath(0.2);
		}
		for (int i = 0; i < (int)num; i++)
		{
			bool flag = false;
			int num2 = 0;
			while (!flag)
			{
				int j = ctx.HashRange(i * 100 + num2, 4699, (int)(Main.worldSurface * 2.0 + Main.rockLayer) / 3, Main.maxTilesY - 300);
				if (remixWorldGen)
				{
					j = ctx.HashRange(i * 100 + num2, 4700, (int)Main.worldSurface, Main.maxTilesY - 400);
				}
				if (AddLifeCrystal(ctx.HashRange(i * 100 + num2, 4701, Main.offLimitBorderTiles, Main.maxTilesX - Main.offLimitBorderTiles), j))
				{
					flag = true;
				}
				else
				{
					num2++;
					if (num2 >= 10000)
					{
						flag = true;
					}
				}
			}
		}
		Main.tileSolid[225] = false;
	}

	private void PassStatues(ChunkGenContext ctx)
	{
		int num = 0;
		double num2 = (double)Main.maxTilesX / 4200.0;
		int num3 = (int)((double)(GenVars.statueList.Length * 2) * num2);
		if (noTrapsWorldGen)
		{
			num3 *= 15;
			if (tenthAnniversaryWorldGen || notTheBees)
			{
				num3 /= 5;
			}
		}
		if (Main.starGame)
		{
			num3 = (int)((double)num3 * Main.starGameMath(0.2));
		}
		for (int i = 0; i < num3; i++)
		{
			if (num >= GenVars.statueList.Length)
			{
				num = 0;
			}
			int x = GenVars.statueList[num].X;
			int y = GenVars.statueList[num].Y;
			bool flag = false;
			int num4 = 0;
			while (!flag)
			{
				int num5 = ctx.HashRange(i * 100 + num4, 4702, 20, Main.maxTilesX - 20);
				int num6 = ctx.HashRange(i * 100 + num4, 4703, (int)(Main.worldSurface * 2.0 + Main.rockLayer) / 3, Main.maxTilesY - 300);
				if (remixWorldGen)
				{
					ctx.HashRange(i * 100 + num4, 4704, (int)Main.worldSurface, Main.maxTilesY - 400);
				}
				while (WorldGenHelper.OceanDepths(ctx, num5, num6))
				{
					num5 = ctx.HashRange(i * 100 + num4, 4705, 20, Main.maxTilesX - 20);
					num6 = ctx.HashRange(i * 100 + num4, 4706, (int)(Main.worldSurface * 2.0 + Main.rockLayer) / 3, Main.maxTilesY - 300);
					if (remixWorldGen)
					{
						ctx.HashRange(i * 100 + num4, 4707, (int)Main.worldSurface, Main.maxTilesY - 400);
					}
				}
				while (!Main.tile[num5, num6].HasTile)
				{
					num6++;
					if (num6 >= Main.maxTilesY)
					{
						break;
					}
				}
				if (num6 < Main.maxTilesY)
				{
					num6--;
					if (Main.tile[num5, num6].LiquidType != LiquidID.Shimmer)
					{
						WorldGenHelper.PlaceTile(ctx, num5, num6, x, mute: true, forced: true, -1, y);
					}
					if (Main.tile[num5, num6].HasTile && Main.tile[num5, num6].TileType == x)
					{
						flag = true;
						if (GenVars.StatuesWithTraps.Contains(num))
						{
							PlaceStatueTrap(num5, num6);
						}
						num++;
					}
					else
					{
						num4++;
						if (num4 >= 10000)
						{
							flag = true;
						}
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
		CaveHouseBiome caveHouseBiome = GenVars.configuration.CreateBiome<CaveHouseBiome>();
		// TODO: 原版使用 passConfig 获取各 WorldGenRange，按 WorldArea/WorldWidth 缩放
		// CaveHouseCount: Min=35, Max=40 (WorldArea)
		int random = ctx.HashRange(0, 5503, 35, 41);
		// UnderworldChestCount: Min=10, Max=15 (WorldWidth)
		int random2 = ctx.HashRange(0, 5504, 10, 16);
		// CaveChestCount: Min=35, Max=40 (WorldArea)
		int num = ctx.HashRange(0, 5505, 35, 41);
		// AdditionalDesertHouseCount: Min=2, Max=2 (WorldArea)
		int random3 = ctx.HashRange(0, 5506, 2, 3);
		if (Main.starGame)
		{
			num = (int)((double)num * Main.starGameMath(0.2));
		}
		int num2 = random + random2 + num + random3;
		int num3 = 10000;
		for (int i = 0; i < num; i++)
		{
			if (num3 <= 0)
			{
				break;
			}
			int num4 = ctx.HashRange(i, 4708, 20, Main.maxTilesX - 20);
			int num5 = ctx.HashRange(i, 4709, (int)((GenVars.worldSurfaceHigh + 20.0 + Main.rockLayer) / 2.0), Main.maxTilesY - 230);
			if (remixWorldGen)
			{
				num5 = ctx.HashRange(i, 4710, (int)Main.worldSurface, Main.maxTilesY - 400);
			}
			ushort wall = Main.tile[num4, num5].WallType;
			if (Main.wallDungeon[wall] || wall == 87 || WorldGenHelper.OceanDepths(ctx, num4, num5) || !WorldGenHelper.AddBuriedChest(ctx, num4, num5, 0, notNearOtherChests: false, -1, trySlope: false, 0))
			{
				num3--;
				i--;
			}
		}
		num3 = 10000;
		for (int j = 0; j < random2; j++)
		{
			if (num3 <= 0)
			{
				break;
			}
			int num6 = ctx.HashRange(j, 4711, 20, Main.maxTilesX - 20);
			int num7 = ctx.HashRange(j, 4712, Main.UnderworldLayer, Main.maxTilesY - 50);
			if (Main.wallDungeon[Main.tile[num6, num7].WallType] || !WorldGenHelper.AddBuriedChest(ctx, num6, num7, 0, notNearOtherChests: false, -1, trySlope: false, 0))
			{
				num3--;
				j--;
			}
		}
		num3 = 10000;
		for (int k = 0; k < random; k++)
		{
			if (num3 <= 0)
			{
				break;
			}
			int num8 = ctx.HashRange(k, 4713, 80, Main.maxTilesX - 80);
			int num9 = ctx.HashRange(k, 4714, (int)(GenVars.worldSurfaceHigh + 20.0), Main.maxTilesY - 230);
			if (remixWorldGen)
			{
				num9 = ctx.HashRange(k, 4715, (int)Main.worldSurface, Main.maxTilesY - 400);
			}
			if (WorldGenHelper.OceanDepths(ctx, num8, num9) || !caveHouseBiome.Place(new Point(num8, num9), GenVars.structures))
			{
				num3--;
				k--;
			}
		}
		num3 = 10000;
		Rectangle undergroundDesertHiveLocation = GenVars.UndergroundDesertHiveLocation;
		if ((double)undergroundDesertHiveLocation.Y < Main.worldSurface + 26.0)
		{
			int num10 = (int)Main.worldSurface + 26 - undergroundDesertHiveLocation.Y;
			undergroundDesertHiveLocation.Y += num10;
			undergroundDesertHiveLocation.Height -= num10;
		}
		for (int l = 0; l < random3; l++)
		{
			if (num3 <= 0)
			{
				break;
			}
			if (!caveHouseBiome.Place(RandomRectanglePoint(undergroundDesertHiveLocation), GenVars.structures))
			{
				num3--;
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
			bool flag = false;
			int num = 0;
			while (!flag)
			{
				int num2 = ctx.HashRange(i * 100 + num, 4716, 200, Main.maxTilesX - 200);
				int num3 = ctx.HashRange(i * 100 + num, 4717, (int)GenVars.worldSurfaceLow, (int)Main.worldSurface);
				if (remixWorldGen)
				{
					num3 = ctx.HashRange(i * 100 + num, 4718, Main.maxTilesY - 400, Main.maxTilesY - 150);
				}
				else
				{
					while (WorldGenHelper.OceanDepths(ctx, num2, num3))
					{
						num2 = ctx.HashRange(i * 100 + num, 4719, 300, Main.maxTilesX - 300);
						num3 = ctx.HashRange(i * 100 + num, 4720, (int)GenVars.worldSurfaceLow, (int)Main.worldSurface);
					}
				}
				bool flag2 = false;
				if (!Main.tile[num2, num3].HasTile)
				{
					if (Main.tile[num2, num3].WallType == WallID.DirtUnsafe || Main.tile[num2, num3].WallType == WallID.Cave6Unsafe || Main.tile[num2, num3].WallType == WallID.LivingWoodUnsafe || remixWorldGen)
					{
						flag2 = true;
					}
				}
				else
				{
					int num4 = 50;
					int num5 = num2;
					int num6 = num3;
					int num7 = 1;
					for (int j = num5 - num4; j <= num5 + num4; j += 2)
					{
						for (int k = num6 - num4; k <= num6 + num4; k += 2)
						{
							if ((double)k < Main.worldSurface && !Main.tile[j, k].HasTile && Main.tile[j, k].WallType == WallID.LivingWoodUnsafe && ctx.HashRange(j * 1000 + k, 4721, 0, num7) == 0)
							{
								num7++;
								flag2 = true;
								num2 = j;
								num3 = k;
							}
						}
					}
				}
				if (flag2 && WorldGenHelper.AddBuriedChest(ctx, num2, num3, 0, notNearOtherChests: true, -1, trySlope: false, 0))
				{
					flag = true;
				}
				else
				{
					num++;
					if (num >= 2000)
					{
						flag = true;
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
			double num = 2.0;
			while (!flag && num < 50.0)
			{
				num += 0.1;
				int num2 = ctx.HashRange(i * 100 + (int)num, 5121, GenVars.oceanCaveTreasure[i].X - (int)num, GenVars.oceanCaveTreasure[i].X + (int)num + 1);
				int num3 = ctx.HashRange(i * 100 + (int)num, 5122, GenVars.oceanCaveTreasure[i].Y - (int)num / 2, GenVars.oceanCaveTreasure[i].Y + (int)num / 2 + 1);
				num2 = ((num2 >= Main.maxTilesX) ? ((int)((double)num2 + num / 2.0)) : ((int)((double)num2 - num / 2.0)));
				Tile t29 = Main.tile[num2,  num3];
				if (t29.LiquidAmount > 250 && (t29.LiquidType == LiquidID.Water || notTheBees || remixWorldGen))
				{
					flag = WorldGenHelper.AddBuriedChest(ctx, num2, num3, contain, notNearOtherChests: false, 17, trySlope: true, 0);
				}
			}
		}
		int num4 = 0;
		double num5 = (double)Main.maxTilesX / 4200.0;
		for (int j = 0; (double)j < 9.0 * num5; j++)
		{
			int num6 = 0;
			num4++;
			int maxValue = 10;
			if (tenthAnniversaryWorldGen)
			{
				maxValue = 7;
			}
			if (ctx.HashRange(j, 4723, 0, maxValue) == 0)
			{
				num6 = 863;
			}
			else
			{
				switch (num4)
				{
				case 1:
					num6 = 186;
					break;
				case 2:
					num6 = 4404;
					break;
				case 3:
					num6 = 277;
					break;
				default:
					num6 = 187;
					num4 = 0;
					break;
				}
			}
			bool flag2 = false;
			int num7 = 0;
			while (!flag2)
			{
				int num8 = ctx.HashRange(j * 100 + num7, 4724, 50, Main.maxTilesX - 50);
				int num9 = ctx.HashRange(j * 100 + num7, 4725, 1, Main.UnderworldLayer);
				while (Main.tile[num8, num9].LiquidAmount < 250 || (Main.tile[num8, num9].LiquidType != LiquidID.Water && !notTheBees && !remixWorldGen))
				{
					num7++;
					num8 = ctx.HashRange(j * 100 + num7, 4726, 50, Main.maxTilesX - 50);
					num9 = ctx.HashRange(j * 100 + num7, 4727, 50, Main.UnderworldLayer);
				}
				flag2 = WorldGenHelper.AddBuriedChest(ctx, num8, num9, num6, notNearOtherChests: false, 17, num8 < beachDistance || num8 > Main.maxTilesX - beachDistance, 0);
				num7++;
				if (num7 > 10000)
				{
					break;
				}
			}
			flag2 = false;
			num7 = 0;
			while (!flag2)
			{
				int num10 = ctx.HashRange(j * 100 + num7, 4728, 50, Main.maxTilesX - 50);
				int num11 = ctx.HashRange(j * 100 + num7, 4729, (int)Main.worldSurface, Main.UnderworldLayer);
				while (Main.tile[num10, num11].LiquidAmount < 250 || (Main.tile[num10, num11].LiquidType != LiquidID.Water && !notTheBees))
				{
					num7++;
					num10 = ctx.HashRange(j * 100 + num7, 4730, 50, Main.maxTilesX - 50);
					num11 = ctx.HashRange(j * 100 + num7, 4731, (int)Main.worldSurface, Main.UnderworldLayer);
				}
				flag2 = WorldGenHelper.AddBuriedChest(ctx, num10, num11, num6, notNearOtherChests: false, 17, num10 < beachDistance || num10 > Main.maxTilesX - beachDistance, 0);
				num7++;
				if (num7 > 10000)
				{
					break;
				}
			}
		}
	}

	private void PassSpiderCaves(ChunkGenContext ctx)
	{
		maxTileCount = 3500;
		int num = Main.maxTilesX / 2;
		int num2 = (int)((double)Main.maxTilesX * 0.005);
		if (getGoodWorldGen)
		{
			num2 *= 3;
		}
		if (notTheBees)
		{
			Main.tileSolid[225] = true;
		}
		for (int i = 0; i < num2; i++)
		{
			int num3 = 0;
			int x = ctx.HashRange(i, 4732, 200, Main.maxTilesX - 200);
			int y = ctx.HashRange(i, 4733, (int)(Main.worldSurface + Main.rockLayer) / 2, Main.maxTilesY - 230);
			if (remixWorldGen)
			{
				y = ctx.HashRange(i, 4734, (int)Main.worldSurface, (int)Main.rockLayer);
			}
			int num4 = countTiles(x, y, jungle: false, lavaOk: true);
			while ((num4 >= 3500 || num4 < 500) && num3 < num)
			{
				num3++;
				x = ctx.HashRange(i * 100 + num3, 4735, 200, Main.maxTilesX - 200);
				y = ctx.HashRange(i * 100 + num3, 4736, (int)Main.rockLayer + 30, Main.maxTilesY - 230);
				if (remixWorldGen)
				{
					y = ctx.HashRange(i * 100 + num3, 4737, (int)Main.worldSurface, (int)Main.rockLayer);
				}
				num4 = countTiles(x, y, jungle: false, lavaOk: true);
				if (shroomCount > 1)
				{
					num4 = 0;
				}
			}
			if (num3 < num)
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
			double num = (double)Main.maxTilesX * 0.003;
			if (tenthAnniversaryWorldGen)
			{
				num *= 1.5;
			}
			if (Main.starGame)
			{
				num *= Main.starGameMath(0.2);
			}
			for (int i = 0; (double)i < num; i++)
			{
				int num2 = 0;
				int x = ctx.HashRange(i, 4738, 200, Main.maxTilesX - 200);
				int y = ctx.HashRange(i, 4739, (int)Main.rockLayer + 30, Main.maxTilesY - 230);
				if (remixWorldGen)
				{
					y = ctx.HashRange(i, 4740, (int)Main.worldSurface + 30, (int)Main.rockLayer - 30);
				}
				int num3 = countTiles(x, y);
				while ((num3 >= 300 || num3 < 50 || lavaCount > 0 || iceCount > 0 || rockCount == 0) && num2 < 1000)
				{
					num2++;
					x = ctx.HashRange(i * 100 + num2, 4741, 200, Main.maxTilesX - 200);
					y = ctx.HashRange(i * 100 + num2, 4742, (int)Main.rockLayer + 30, Main.maxTilesY - 230);
					if (remixWorldGen)
					{
						y = ctx.HashRange(i * 100 + num2, 4743, (int)Main.worldSurface + 30, (int)Main.rockLayer - 30);
					}
					num3 = countTiles(x, y);
				}
				if (num2 < 1000)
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
			int num = Main.maxTilesX / 2100;
			if (remixWorldGen)
			{
				num = (int)((double)num * 1.5);
			}
			else if (tenthAnniversaryWorldGen)
			{
				num *= 2;
			}
			int num2 = 0;
			int num3 = 0;
			while (num3 < num)
			{
				int num4 = ctx.HashRange(num3, 4744, 100, Main.maxTilesX - 100);
				if (remixWorldGen)
				{
					num4 = ctx.HashRange(num3, 4745, (int)((double)Main.maxTilesX * 0.3), (int)((double)Main.maxTilesX * 0.7));
				}
				else if (tenthAnniversaryWorldGen)
				{
					if (ctx.HashRange(num3, 4746, 0, 2) == 0)
					{
						randMoss(justNeon: true);
					}
				}
				else if (getGoodWorldGen)
				{
					while ((double)num4 > (double)Main.maxTilesX * 0.42 && (double)num4 < (double)Main.maxTilesX * 0.48)
					{
						num4 = ctx.HashRange(num3 * 100 + num2, 4747, 100, Main.maxTilesX - 100);
					}
				}
				else if (!drunkWorldGen)
				{
					while ((double)num4 > (double)Main.maxTilesX * 0.38 && (double)num4 < (double)Main.maxTilesX * 0.62)
					{
						num4 = ctx.HashRange(num3 * 100 + num2, 4748, 100, Main.maxTilesX - 100);
					}
				}
				int num5 = ((!remixWorldGen) ? ctx.HashRange(num3, 4749, (int)Main.rockLayer + 40, GenVars.lavaLine - 40) : ctx.HashRange(num3, 4750, (int)Main.worldSurface + 50, (int)Main.rockLayer - 50));
				bool flag = false;
				int num6 = 50;
				for (int i = num4 - num6; i <= num4 + num6; i++)
				{
					for (int j = num5 - num6; j <= num5 + num6; j++)
					{
						if (Main.tile[i, j].HasTile)
						{
							int type = Main.tile[i, j].TileType;
							if (remixWorldGen)
							{
								if (type == 60 || type == 161 || type == 147 || Main.tileDungeon[type] || type == 25 || type == 203)
								{
									flag = true;
									i = num4 + num6 + 1;
									break;
								}
							}
							else if (type == 70 || type == 60 || type == 367 || type == 368 || type == 161 || type == 147 || type == 396 || type == 397 || Main.tileDungeon[type])
							{
								flag = true;
								i = num4 + num6 + 1;
								break;
							}
						}
					}
				}
				if (flag)
				{
					num2++;
					if (num2 > Main.maxTilesX) // REVIEW: world-scale comparison (vanilla: PassMoss)
					{
						num3++;
					}
				}
				else
				{
					num2 = 0;
					num3++;
					int maxY = GenVars.lavaLine;
					if (remixWorldGen)
					{
						maxY = (int)Main.rockLayer + 50;
					}
					neonMossBiome(num4, num5, maxY);
				}
			}
			maxTileCount = 2500;
			for (int k = 0; k < (int)((double)Main.maxTilesX * 0.01); k++)
			{
				int num7 = 0;
				int num8 = ctx.HashRange(k, 4751, 200, Main.maxTilesX - 200);
				int num9 = ctx.HashRange(k, 4752, (int)(Main.worldSurface + Main.rockLayer) / 2, GenVars.waterLine);
				if (remixWorldGen)
				{
					num9 = ctx.HashRange(k, 4753, (int)Main.worldSurface, (int)Main.rockLayer);
				}
				if (!(Vector2D.Distance(new Vector2D((double)num8, (double)num9), GenVars.shimmerPosition) < (double)shimmerSafetyDistance))
				{
					int num10 = countTiles(num8, num9);
					while ((num10 >= 2500 || num10 < 10 || lavaCount > 0 || iceCount > 0 || rockCount == 0 || shroomCount > 0) && num7 < 1000)
					{
						num7++;
						num8 = ctx.HashRange(k * 100 + num7, 4754, 200, Main.maxTilesX - 200);
						num9 = ctx.HashRange(k * 100 + num7, 4755, (int)Main.rockLayer + 30, Main.maxTilesY - 230);
						num10 = countTiles(num8, num9);
					}
					if (num7 < 1000)
					{
						setMoss(num8, num9);
						Spread.Moss(num8, num9);
					}
				}
			}
			for (int l = 0; l < ctx.Geometry.Width; l++)
			{
				int num11 = ctx.HashRange(l, 4756, 50, Main.maxTilesX - 50);
				int num12 = ((!remixWorldGen) ? ctx.HashRange(l, 4757, (int)(Main.worldSurface + Main.rockLayer) / 2, GenVars.lavaLine) : ctx.HashRange(l, 4758, (int)Main.worldSurface, Main.maxTilesY - 300));
				if (!(Vector2D.Distance(new Vector2D((double)num11, (double)num12), GenVars.shimmerPosition) < (double)shimmerSafetyDistance) && Main.tile[num11, num12].TileType == TileID.Stone)
				{
					setMoss(num11, num12);
					Main.tile[num11, num12].TileType = GenVars.mossTile;
				}
			}
			double num13 = (double)Main.maxTilesX * 0.05;
			while (num13 > 0.0)
			{
				int num14 = ctx.HashRange((int)(num13 * 1000), 4759, 50, Main.maxTilesX - 50);
				int num15 = ((!remixWorldGen) ? ctx.HashRange((int)(num13 * 1000), 4760, (int)(Main.worldSurface + Main.rockLayer) / 2, GenVars.lavaLine) : ctx.HashRange((int)(num13 * 1000), 4761, (int)Main.worldSurface, Main.maxTilesY - 300));
				if (!(Vector2D.Distance(new Vector2D((double)num14, (double)num15), GenVars.shimmerPosition) < (double)shimmerSafetyDistance) && Main.tile[num14, num15].TileType == TileID.Stone && (!Main.tile[num14 - 1, num15].HasTile || !Main.tile[num14 + 1, num15].HasTile || !Main.tile[num14, num15 - 1].HasTile || !Main.tile[num14, num15 + 1].HasTile))
				{
					setMoss(num14, num15);
					Main.tile[num14, num15].TileType = GenVars.mossTile;
					num13 -= 1.0;
				}
			}
			num13 = (double)Main.maxTilesX * 0.065;
			if (remixWorldGen)
			{
				num13 *= 2.0;
			}
			while (num13 > 0.0)
			{
				int num16 = ctx.HashRange((int)(num13 * 1000), 4762, 50, Main.maxTilesX - 50);
				int num17 = ((!remixWorldGen) ? ctx.HashRange((int)(num13 * 1000), 4763, GenVars.waterLine, Main.UnderworldLayer) : ctx.HashRange((int)(num13 * 1000), 4764, GenVars.lavaLine, (int)Main.rockLayer + 50));
				if (Main.tile[num16, num17].TileType == TileID.Stone && (!Main.tile[num16 - 1, num17].HasTile || !Main.tile[num16 + 1, num17].HasTile || !Main.tile[num16, num17 - 1].HasTile || !Main.tile[num16, num17 + 1].HasTile))
				{
					int num18 = 25;
					int num19 = 0;
					for (int m = num16 - num18; m < num16 + num18; m++)
					{
						for (int n = num17 - num18; n < num17 + num18; n++)
						{
							Tile t30 = Main.tile[m,  n];
							if (t30.LiquidAmount > 0 && t30.LiquidType == LiquidID.Lava)
							{
								num19++;
							}
						}
					}
					if (num19 > 20)
					{
						Main.tile[num16, num17].TileType = TileID.LavaMoss;
						num13 -= 1.0;
					}
					else
					{
						num13 -= 0.002;
					}
				}
				num13 -= 0.001;
			}
			for (int num20 = 0; num20 < ctx.Geometry.Width; num20++)
			{
				for (int num21 = 0; num21 < Main.maxTilesY; num21++)
				{
					if (Main.tile[num20, num21].HasTile && Main.tileMoss[Main.tile[num20, num21].TileType])
					{
						for (int num22 = 0; num22 < 4; num22++)
						{
							int num23 = num20;
							int num24 = num21;
							if (num22 == 0)
							{
								num23--;
							}
							if (num22 == 1)
							{
								num23++;
							}
							if (num22 == 2)
							{
								num24--;
							}
							if (num22 == 3)
							{
								num24++;
							}
							try
							{
								grassSpread = 0;
								WorldGenHelper.SpreadGrass(ctx, num23, num24, 1, Main.tile[num20, num21].TileType);
							}
							catch
							{
								grassSpread = 0;
								WorldGenHelper.SpreadGrass(ctx, num23, num24, 1, Main.tile[num20, num21].TileType, repeat: false);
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
		templePart2();
		Main.tileSolid[232] = false;
	}

	private void PassCaveWalls(ChunkGenContext ctx)
	{
		maxTileCount = 1500;
		for (int i = 0; i < (int)((double)Main.maxTilesX * 0.04); i++)
		{
			int num2 = 0;
			int x = ctx.HashRange(i, 4765, 200, Main.maxTilesX - 200);
			int y = ctx.HashRange(i, 4766, (int)(Main.worldSurface + Main.rockLayer) / 2, Main.maxTilesY - 220);
			if (remixWorldGen)
			{
				y = ctx.HashRange(i, 4767, (int)Main.worldSurface + 25, (int)Main.rockLayer);
			}
			int num3 = countTiles(x, y, jungle: false, lavaOk: true);
			while ((num3 >= maxTileCount || num3 < 10) && num2 < 500)
			{
				num2++;
				x = ctx.HashRange(i * 100 + num2, 4768, 200, Main.maxTilesX - 200);
				y = ctx.HashRange(i * 100 + num2, 4769, (int)(Main.worldSurface + Main.rockLayer) / 2, Main.maxTilesY - 220);
				if (remixWorldGen)
				{
					y = ctx.HashRange(i * 100 + num2, 4770, (int)Main.worldSurface + 25, (int)Main.rockLayer);
				}
				num3 = countTiles(x, y, jungle: false, lavaOk: true);
			}
			if (num2 < 500)
			{
				int num4 = ctx.HashRange(i, 4771, 0, 2);
				if ((double)shroomCount > (double)rockCount * 0.75)
				{
					num4 = 80;
				}
				else if (iceCount > 0)
				{
					switch (num4)
					{
					case 0:
						num4 = 40;
						break;
					case 1:
						num4 = 71;
						break;
					}
				}
				else if (lavaCount > 0)
				{
					num4 = 79;
				}
				else
				{
					num4 = ctx.HashRange(i, 4772, 0, 4);
					switch (num4)
					{
					case 0:
						num4 = 59;
						break;
					case 1:
						num4 = 61;
						break;
					case 2:
						num4 = 170;
						break;
					case 3:
						num4 = 171;
						break;
					}
				}
				Spread.Wall(x, y, num4);
			}
		}
		if (remixWorldGen)
		{
			maxTileCount = 1500;
			for (int j = 0; j < (int)((double)Main.maxTilesX * 0.04); j++)
			{
				int num6 = 0;
				int x2 = ctx.HashRange(j, 4773, 200, Main.maxTilesX - 200);
				int y2 = ctx.HashRange(j, 4774, (int)Main.rockLayer, Main.maxTilesY - 350);
				int num7 = countTiles(x2, y2, jungle: false, lavaOk: true);
				while ((num7 >= maxTileCount || num7 < 10) && num6 < 500)
				{
					num6++;
					x2 = ctx.HashRange(j * 100 + num6, 4775, 200, Main.maxTilesX - 200);
					y2 = ctx.HashRange(j * 100 + num6, 4776, (int)Main.rockLayer, Main.maxTilesY - 350);
					num7 = countTiles(x2, y2, jungle: false, lavaOk: true);
				}
				if (num6 < 500 && iceCount == 0 && lavaCount == 0 && sandCount == 0)
				{
					int wallType = ((ctx.HashRange(j, 4777, 0, 2) != 0) ? 63 : 2);
					Spread.Wall(x2, y2, wallType);
				}
			}
		}
		maxTileCount = 1500;
		double num8 = (double)Main.maxTilesX * 0.02;
		for (int k = 0; (double)k < num8; k++)
		{
			int num10 = 0;
			int x3 = ctx.HashRange(k, 4778, 200, Main.maxTilesX - 200);
			int y3 = ctx.HashRange(k, 4779, (int)Main.worldSurface, GenVars.lavaLine);
			int num11 = 0;
			if (Main.tile[x3, y3].WallType == WallID.JungleUnsafe)
			{
				num11 = countTiles(x3, y3, jungle: true);
			}
			while ((num11 >= maxTileCount || num11 < 10) && num10 < 1000)
			{
				num10++;
				x3 = ctx.HashRange(k * 100 + num10, 4780, 200, Main.maxTilesX - 200);
				y3 = ctx.HashRange(k * 100 + num10, 4781, (int)Main.worldSurface, GenVars.lavaLine);
				if (!Main.wallHouse[Main.tile[x3, y3].WallType] && Main.tile[x3, y3].WallType != WallID.LivingWoodUnsafe)
				{
					num11 = ((Main.tile[x3, y3].WallType == WallID.JungleUnsafe) ? countTiles(x3, y3, jungle: true) : 0);
				}
			}
			if (num10 < 1000)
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
		for (int i = 0; i < GenVars.numIslandHouses; i++)
		{
			if (!GenVars.skyLake[i])
			{
				IslandHouse(GenVars.floatingIslandHouseX[i], GenVars.floatingIslandHouseY[i], GenVars.floatingIslandStyle[i]);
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
					ushort num = 0;
					int num2 = 3;
					for (int l = i - num2; l <= i + num2; l++)
					{
						for (int m = j - num2; m <= j + num2; m++)
						{
							if (Main.tile[l, m].WallType > WallID.None)
							{
								num = Main.tile[l, m].WallType;
								break;
							}
						}
					}
					if (num > 0)
					{
						Main.tile[i, j + 1].WallType = num;
						if (Main.tile[i, j].WallType == WallID.None)
						{
							Main.tile[i, j].WallType = num;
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
			int num = (int)((double)(Main.maxTilesX * Main.maxTilesY) * 0.0004);
			if (remixWorldGen)
			{
				num /= 2;
			}
			for (int i = 0; i < num; i++)
			{
				int num2 = ctx.HashRange(i, 4836, 50, Main.maxTilesX - 50);
				int j;
				for (j = ctx.HashRange(i, 4837, (int)Main.worldSurface, Main.maxTilesY - 250); !Main.tile[num2, j].HasTile && j < Main.maxTilesY - 250; j++)
				{
				}
				j--;
				if (Main.tile[num2, j].LiquidType != LiquidID.Shimmer)
				{
					WorldGenHelper.PlaceTile(ctx, num2, j, 138, mute: true);
					WorldGenHelper.PlaceTile(ctx, num2 + 2, j, 138, mute: true);
					WorldGenHelper.PlaceTile(ctx, num2 + 1, j - 2, 138, mute: true);
				}
			}
			Main.tileSolid[138] = false;
		}
		double num3 = (double)(Main.maxTilesX * Main.maxTilesY) * 0.0008;
		if (Main.starGame)
		{
			num3 *= Main.starGameMath(0.2);
		}
		for (int k = 0; (double)k < num3; k++)
		{
			double num4 = (double)k / num3;
			bool flag = false;
			int num5 = 0;
			while (!flag)
			{
				int num6 = ctx.HashRange(k * 100 + num5, 4838, (int)GenVars.worldSurfaceHigh, Main.maxTilesY - 10);
				if (num4 > 0.93)
				{
					num6 = Main.maxTilesY - 150;
				}
				else if (num4 > 0.75)
				{
					num6 = (int)GenVars.worldSurfaceLow;
				}
				int x = ctx.HashRange(k * 100 + num5, 4839, 20, Main.maxTilesX - 20);
				bool flag2 = false;
				for (int l = num6; l < Main.maxTilesY - 20; l++)
				{
					if (!flag2)
					{
						if (Main.tile[x, l].HasTile && Main.tileSolid[Main.tile[x, l].TileType] && Main.tile[x, l - 1].LiquidType != LiquidID.Lava && Main.tile[x, l - 1].LiquidType != LiquidID.Shimmer)
						{
							flag2 = true;
						}
					}
					else if (!((double)l < Main.worldSurface) || Main.tile[x, l].WallType != WallID.None)
					{
						int style = ctx.HashRange(k * 10000 + l, 4840, 0, 4);
						int num7 = 0;
						int num8 = 0;
						if (l < Main.maxTilesY - 5)
						{
							num7 = Main.tile[x, l + 1].TileType;
							num8 = Main.tile[x, l].WallType;
						}
						if (num7 == 147 || num7 == 161 || num7 == 162)
						{
							style = ctx.HashRange(k * 10000 + l, 4841, 4, 7);
						}
						if (num7 == 60)
						{
							style = ctx.HashRange(k * 10000 + l, 4842, 7, 10);
						}
						if (Main.wallDungeon[Main.tile[x, l].WallType])
						{
							style = ctx.HashRange(k * 10000 + l, 4843, 10, 13);
						}
						if (num7 == 41 || num7 == 43 || num7 == 44 || num7 == 481 || num7 == 482 || num7 == 483)
						{
							style = ctx.HashRange(k * 10000 + l, 4844, 10, 13);
						}
						if (num7 == 22 || num7 == 23 || num7 == 25)
						{
							style = ctx.HashRange(k * 10000 + l, 4845, 16, 19);
						}
						if (num7 == 199 || num7 == 203 || num7 == 204 || num7 == 200)
						{
							style = ctx.HashRange(k * 10000 + l, 4865, 22, 25);
						}
						if (num7 == 367)
						{
							style = ctx.HashRange(k * 10000 + l, 4854, 31, 34);
						}
						if (num7 == 226)
						{
							style = ctx.HashRange(k * 10000 + l, 4855, 28, 31);
						}
						if (num8 == 187 || num8 == 216)
						{
							style = ctx.HashRange(k * 10000 + l, 4856, 34, 37);
						}
						if (l > Main.UnderworldLayer)
						{
							style = ctx.HashRange(k * 10000 + l, 4857, 13, 16);
						}
						if (!WorldGenHelper.OceanDepths(ctx, x, l) && Main.tile[x, l].LiquidType != LiquidID.Shimmer && WorldGenHelper.PlacePot(ctx, x, l, 28, style))
						{
							flag = true;
							break;
						}
						num5++;
						if (num5 >= 10000)
						{
							flag = true;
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
			bool flag = false;
			int num = 0;
			while (!flag)
			{
				int num2 = ctx.HashRange(i * 100 + num, 4852, 1, Main.maxTilesX); // REVIEW: world-scale position (vanilla: PassHellforge)
				int j = ctx.HashRange(i * 100 + num, 4853, Main.maxTilesY - 250, Main.maxTilesY - 30);
				try
				{
					if (Main.tile[num2, j].WallType == WallID.HellstoneBrickUnsafe || Main.tile[num2, j].WallType == WallID.ObsidianBrickUnsafe)
					{
						for (; !Main.tile[num2, j].HasTile && j < Main.maxTilesY - 20; j++)
						{
						}
						j--;
						WorldGenHelper.PlaceTile(ctx, num2, j, 77);
						if (Main.tile[num2, j].TileType == TileID.Hellforge)
						{
							flag = true;
						}
						else
						{
							num++;
							if (num >= 10000)
							{
								flag = true;
							}
						}
					}
				}
				catch
				{
					num++;
					if (num >= 10000)
					{
						flag = true;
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
							int num = 3;
							bool flag = false;
							ushort num2 = 0;
							for (int m = x - num; m <= x + num; m++)
							{
								for (int n = j - num; n <= j + num; n++)
								{
									if (Main.tile[m, n].HasTile)
									{
										if (Main.tile[m, n].TileType == TileID.Sand || num2 == 53)
										{
											num2 = 53;
										}
										else if (Main.tile[m, n].TileType == TileID.Mud || Main.tile[m, n].TileType == TileID.JungleGrass || Main.tile[m, n].TileType == TileID.SnowBlock || Main.tile[m, n].TileType == TileID.IceBlock || Main.tile[m, n].TileType == TileID.CrimsonGrass || Main.tile[m, n].TileType == TileID.CorruptGrass)
										{
											num2 = Main.tile[m, n].TileType;
										}
									}
									else if (n < j && Main.tile[m, n].WallType == WallID.None)
									{
										flag = true;
									}
								}
							}
							if (flag)
							{
								switch (num2)
								{
								case 23:
								case 199:
									if (Main.tile[x, j - 1].HasTile)
									{
										num2 = 0;
									}
									break;
								case 59:
								case 60:
									if (globalX >= GenVars.jungleMinX && globalX <= GenVars.jungleMaxX)
									{
										num2 = (ushort)(Main.tile[x, j - 1].HasTile ? 59u : 60u);
									}
									break;
								}
								Main.tile[x, j].TileType = num2;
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
				for (int num4 = 0; (double)num4 < Main.worldSurface - 1.0; num4++)
				{
					if (Main.tile[x2, num4].HasTile)
					{
						if (flag2 && Main.tile[x2, num4].TileType == TileID.Dirt)
						{
							try
							{
								grassSpread = 0;
								WorldGenHelper.SpreadGrass(ctx, x2, num4);
							}
							catch
							{
								grassSpread = 0;
								WorldGenHelper.SpreadGrass(ctx, x2, num4, 0, 2, repeat: false);
							}
						}
						if ((double)num4 > GenVars.worldSurfaceHigh)
						{
							break;
						}
						flag2 = false;
					}
					else if (Main.tile[x2, num4].WallType == WallID.None)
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
					for (int num6 = (int)GenVars.rockLayerLow + ctx.HashRange(globalX3, 3700, -1, 2); num6 < Main.maxTilesY - 200; num6++)
					{
						if (Main.tile[x3, num6].TileType == TileID.Dirt && Main.tile[x3, num6].HasTile && (!Main.tile[x3 - 1, num6 - 1].HasTile || !Main.tile[x3, num6 - 1].HasTile || !Main.tile[x3 + 1, num6 - 1].HasTile || !Main.tile[x3 - 1, num6].HasTile || !Main.tile[x3 + 1, num6].HasTile || !Main.tile[x3 - 1, num6 + 1].HasTile || !Main.tile[x3, num6 + 1].HasTile || !Main.tile[x3 + 1, num6 + 1].HasTile))
						{
							Main.tile[x3, num6].TileType = TileID.Grass;
						}
					}
				}
				for (int x4 = 0; x4 < ctx.Geometry.Width; x4++)
				{
					long globalX4 = ctx.ChunkStartX + x4;
					if (x4 < 5 || x4 >= Main.maxTilesX - 5)
						continue;
					for (int num8 = (int)GenVars.rockLayerLow + ctx.HashRange(globalX4, 3701, -1, 2); num8 < Main.maxTilesY - 200; num8++)
					{
						if (Main.tile[x4, num8].TileType == TileID.Grass && !Main.tile[x4, num8 - 1].HasTile && ctx.HashRange(globalX4 * 10000 + num8, 3702, 0, 20) == 0)
						{
							WorldGenHelper.PlaceTile(ctx, x4, num8 - 1, 27, mute: true);
						}
					}
				}
				int conversionType = 1;
				if (crimson)
				{
					conversionType = 4;
				}
				int num9 = 4200 / 7; // 固定世界宽度比例
				for (int x5 = 0; x5 < ctx.Geometry.Width; x5++)
				{
					long globalX5 = ctx.ChunkStartX + x5;
					if (x5 < 10 || x5 >= Main.maxTilesX - 10)
						continue;
					for (int num11 = 10; num11 < Main.maxTilesY - 10; num11++)
					{
						if ((double)num11 < Main.worldSurface + (double)ctx.HashRange(globalX5 * 10000 + num11, 3703, 0, 3) || globalX5 < num9 + ctx.HashRange(globalX5, 3704, 0, 3) || globalX5 >= 4200 - num9 - ctx.HashRange(globalX5, 3705, 0, 3))
						{
							if (drunkWorldGen)
							{
								if (GenVars.crimsonLeft)
								{
									if (globalX5 < 4200 / 2 + ctx.HashRange(globalX5 * 10000 + num11, 3706, -2, 3))
									{
										WorldGenHelper.Convert(ctx, x5, num11, 4, 1, tiles: true, walls: true);
									}
									else
									{
										WorldGenHelper.Convert(ctx, x5, num11, 1, 1);
									}
								}
								else if (globalX5 < 4200 / 2 + ctx.HashRange(globalX5 * 10000 + num11, 3707, -2, 3))
								{
									WorldGenHelper.Convert(ctx, x5, num11, 1, 1);
								}
								else
								{
									WorldGenHelper.Convert(ctx, x5, num11, 4, 1, tiles: true, walls: true);
								}
							}
							else
							{
								WorldGenHelper.Convert(ctx, x5, num11, conversionType, 1);
							}
							Tile t38 = Main.tile[x5,  num11];
							t38.TileColor = PaintID.None;
							t38.WallColor = PaintID.None;
						}
					}
				}
				if (remixWorldGen)
				{
					Main.tileSolid[225] = true;
					int num12 = (int)((double)4200 * 0.31);
					int num13 = (int)((double)4200 * 0.69);
					_ = Main.maxTilesY;
					int num14 = Main.maxTilesY - 135;
					_ = Main.maxTilesY;
					Liquid.QuickWater(-2);
					for (int x6 = 0; x6 < ctx.Geometry.Width; x6++)
					{
						long globalX6 = ctx.ChunkStartX + x6;
						if (globalX6 < num12 || globalX6 >= num13 + 15)
							continue;
						for (int num16 = Main.maxTilesY - 200; num16 < num14; num16++)
						{
							Main.tile[x6, num16].LiquidAmount = 0;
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
		int num = ctx.HashRange(0, 5094, Main.maxTilesX * 5 / 4200, Main.maxTilesX * 10 / 4200);
		for (int i = 0; i < num; i++)
		{
			int num2 = Main.maxTilesX / 420;
			while (num2 > 0)
			{
				num2--;
				int num3 = ctx.HashRange(i * 100 + num2, 5095, beachDistance, Main.maxTilesX - beachDistance);
				while ((double)num3 >= (double)Main.maxTilesX * 0.48 && (double)num3 <= (double)Main.maxTilesX * 0.52)
				{
					num3 = ctx.HashRange(i * 100 + num2, 5096, beachDistance, Main.maxTilesX - beachDistance);
				}
				int y = ctx.HashRange(i * 100 + num2, 5097, (int)GenVars.worldSurfaceLow, (int)GenVars.worldSurface);
				bool flag = false;
				for (int j = 0; j < GenVars.numOrePatch; j++)
				{
					if (Math.Abs(num3 - GenVars.orePatchX[j]) < 200)
					{
						flag = true;
					}
				}
				if (!flag && OrePatch(num3, y))
				{
					if (GenVars.numOrePatch < GenVars.maxOrePatch - 1)
					{
						GenVars.orePatchX[GenVars.numOrePatch] = num3;
						GenVars.numOrePatch++;
					}
					break;
				}
			}
		}
		num = ctx.HashRange(1, 5098, 1, Main.maxTilesX * 7 / 4200);
		for (int k = 0; k < num; k++)
		{
			int num4 = Main.maxTilesX / 420;
			while (num4 > 0)
			{
				num4--;
				int num5 = ctx.HashRange(k * 100 + num4, 5099, beachDistance, Main.maxTilesX - beachDistance);
				while ((double)num5 >= (double)Main.maxTilesX * 0.47 && (double)num5 <= (double)Main.maxTilesX * 0.53)
				{
					num5 = ctx.HashRange(k * 100 + num4, 5100, beachDistance, Main.maxTilesX - beachDistance);
				}
				int y2 = ctx.HashRange(k * 100 + num4, 5101, (int)GenVars.worldSurfaceLow, (int)GenVars.worldSurface);
				bool flag2 = false;
				for (int l = 0; l < GenVars.numOrePatch; l++)
				{
					if (Math.Abs(num5 - GenVars.orePatchX[l]) < 100)
					{
						flag2 = true;
					}
				}
				if (!flag2 && StonePatch(num5, y2))
				{
					break;
				}
			}
		}
	}

	private void PassPlaceFallenLog(ChunkGenContext ctx)
	{
		int num = Main.maxTilesX / 2100;
		num = ((!remixWorldGen) ? (num + ctx.HashRange(0, 5102, -1, 2)) : (num + ctx.HashRange(0, 5103, 0, 2)));
		for (int i = 0; i < num; i++)
		{
			int num2 = beachDistance + 20;
			int num3 = 50000;
			int num4 = 5000;
			while (num3 > 0)
			{
				num3--;
				int num5 = ctx.HashRange(i * 1000 + num3, 5104, num2, Main.maxTilesX - num2);
				int j = ctx.HashRange(i * 1000 + num3, 5105, 10, (int)Main.worldSurface);
				if (remixWorldGen)
				{
					j = ctx.HashRange(i * 1000 + num3, 5106, (int)GenVars.rockLayerLow, Main.maxTilesY - 350);
				}
				bool flag = false;
				if (num3 < num4)
				{
					flag = true;
				}
				if (num3 > num4 / 2)
				{
					while ((double)num5 > (double)Main.maxTilesX * 0.4 && (double)num5 < (double)Main.maxTilesX * 0.6)
					{
						num5 = ctx.HashRange(i * 1000 + num3, 5107, num2, Main.maxTilesX - num2);
					}
				}
				if (!Main.tile[num5, j].HasTile && Main.tile[num5, j].WallType == WallID.None)
				{
					bool flag2 = true;
					if (remixWorldGen)
					{
						for (; !Main.tile[num5, j].HasTile && Main.tile[num5, j].WallType == WallID.None && j <= Main.maxTilesY - 350; j++)
						{
						}
					}
					else
					{
						for (; !Main.tile[num5, j].HasTile && Main.tile[num5, j].WallType == WallID.None && (double)j <= Main.worldSurface; j++)
						{
						}
					}
					if ((double)j > Main.worldSurface - 10.0 && !remixWorldGen)
					{
						flag2 = false;
					}
					else if (!flag)
					{
						int num6 = 50;
						for (int k = num5 - num6; k < num5 + num6; k++)
						{
							if (k > 10 && k < Main.maxTilesX - 10)
							{
								for (int l = j - num6; l < j + num6; l++)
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
							int num7 = 10;
							int num8 = 10;
							for (int m = num5 - num7; m < num5 + num7; m++)
							{
								for (int n = j - num8; n < j - 1; n++)
								{
									if (Main.tile[m, n].HasTile && Main.tileSolid[Main.tile[m, n].TileType])
									{
										flag2 = false;
									}
									if (Main.tile[m, n].WallType != WallID.None)
									{
										flag2 = false;
									}
								}
							}
						}
					}
					if (flag2 && (Main.tile[num5, j - 1].LiquidAmount == 0 || num3 < num4 / 5) && (Main.tile[num5, j].TileType == TileID.Grass || (notTheBees && Main.tile[num5, j].TileType == TileID.JungleGrass)) && (Main.tile[num5 - 1, j].TileType == TileID.Grass || (notTheBees && Main.tile[num5 - 1, j].TileType == TileID.JungleGrass)) && (Main.tile[num5 + 1, j].TileType == TileID.Grass || (notTheBees && Main.tile[num5 + 1, j].TileType == TileID.JungleGrass)))
					{
						j--;
						WorldGenHelper.PlaceTile(ctx, num5, j, 488);
						if (Main.tile[num5, j].HasTile && Main.tile[num5, j].TileType == TileID.FallenLog)
						{
							if (ctx.HashRange(num5 * 100 + j, 5108, 0, 2) == 0)
							{
								GenVars.logX = num5;
								GenVars.logY = j;
							}
							num3 = -1;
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
			double num = (double)Main.maxTilesX * 0.05;
			if (noTrapsWorldGen)
			{
				num = ((!tenthAnniversaryWorldGen && !notTheBees) ? (num * 100.0) : (num * 5.0));
			}
			else if (getGoodWorldGen)
			{
				num *= 1.5;
			}
			if (Main.starGame)
			{
				num *= Main.starGameMath(0.2);
			}
			for (int i = 0; (double)i < num; i++)
			{
				for (int j = 0; j < 1150; j++)
				{
					if (noTrapsWorldGen)
					{
						int num2 = ctx.HashRange(i * 1000 + j, 5109, 50, Main.maxTilesX - 50);
						int num3 = ctx.HashRange(i * 1000 + j, 5110, 50, Main.maxTilesY - 50);
						if (remixWorldGen)
						{
							num3 = ctx.HashRange(i * 1000 + j, 5111, 50, Main.maxTilesY - 210);
						}
						if (((double)num3 > Main.worldSurface || Main.tile[num2, num3].WallType > WallID.None) && WorldGenHelper.PlaceTrap(ctx, num2, num3))
						{
							break;
						}
					}
					else
					{
						int num4 = ctx.HashRange(i * 1000 + j, 5112, 200, Main.maxTilesX - 200);
						int num5 = ctx.HashRange(i * 1000 + j, 5113, (int)Main.worldSurface, Main.maxTilesY - 210);
						while (WorldGenHelper.OceanDepths(ctx, num4, num5))
						{
							num4 = ctx.HashRange(i * 1000 + j, 5114, 200, Main.maxTilesX - 200);
							num5 = ctx.HashRange(i * 1000 + j, 5115, (int)Main.worldSurface, Main.maxTilesY - 210);
						}
						if (Main.tile[num4, num5].WallType == WallID.None && WorldGenHelper.PlaceTrap(ctx, num4, num5))
						{
							break;
						}
					}
				}
			}
			if (noTrapsWorldGen)
			{
				num = Main.maxTilesX * 3;
				if (Main.remixWorld)
				{
					num = Main.maxTilesX / 3;
				}
				if (Main.starGame)
				{
					num *= Main.starGameMath(0.2);
				}
				for (int k = 0; (double)k < num; k++)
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
			num = (double)Main.maxTilesX * 0.003;
			if (noTrapsWorldGen)
			{
				num *= 5.0;
			}
			else if (getGoodWorldGen)
			{
				num *= 1.5;
			}
			for (int l = 0; (double)l < num; l++)
			{
				for (int m = 0; m < 20000; m++)
				{
					int num6 = ctx.HashRange(l * 100 + m, 5130, (int)((double)Main.maxTilesX * 0.15), (int)((double)Main.maxTilesX * 0.85));
					int num7 = ctx.HashRange(l * 100 + m, 5131, (int)Main.worldSurface + 20, Main.maxTilesY - 210);
					if (Main.tile[num6, num7].WallType == WallID.Sandstone && PlaceSandTrap(num6, num7))
					{
						break;
					}
				}
			}
			if (drunkWorldGen && !noTrapsWorldGen && !notTheBees)
			{
				for (int n = 0; n < 8; n++)
				{
					num = 100.0;
					for (int num8 = 0; (double)num8 < num; num8++)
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
			int num = Main.maxTilesX / 2;
			bool flag = false;
			while (!flag && num > 0)
			{
				num--;
				int num2 = ctx.HashRange(num, 5122, 25, Main.maxTilesX - 25);
				int j = ctx.HashRange(num, 5123, (int)Main.worldSurface, Main.maxTilesY - 300);
				while (WorldGenHelper.OceanDepths(ctx, num2, j))
				{
					num2 = ctx.HashRange(num, 5124, 25, Main.maxTilesX - 25);
					j = ctx.HashRange(num, 5125, (int)Main.worldSurface, Main.maxTilesY - 300);
				}
				if (!Main.tile[num2, j].HasTile)
				{
					int num3 = 186;
					for (; !Main.tile[num2, j + 1].HasTile && j < Main.maxTilesY - 5; j++)
					{
					}
					int num4 = ctx.HashRange(num * 100 + num2, 5126, 0, 22);
					if (num4 >= 16 && num4 <= 22)
					{
						num4 = ctx.HashRange(num * 100 + num2, 5127, 0, 22);
					}
					if ((Main.tile[num2, j + 1].TileType == TileID.Dirt || Main.tile[num2, j + 1].TileType == TileID.Stone || Main.tileMoss[Main.tile[num2, j + 1].TileType]) && ctx.HashRange(num * 100 + num2, 5128, 0, 5) == 0)
					{
						num4 = ctx.HashRange(num * 100 + num2, 5129, 23, 29);
						num3 = 187;
					}
					if (j > Main.maxTilesY - 300 || Main.wallDungeon[Main.tile[num2, j].WallType] || Main.tile[num2, j + 1].TileType == TileID.WoodBlock || Main.tile[num2, j + 1].TileType == TileID.Platforms || Main.tile[num2, j + 1].TileType == TileID.Ebonstone || Main.tile[num2, j + 1].TileType == TileID.Crimstone)
					{
						num4 = ctx.HashRange(num * 100 + num2, 5130, 0, 7);
						num3 = 186;
					}
					if (Main.tile[num2, j + 1].TileType == TileID.SnowBlock || Main.tile[num2, j + 1].TileType == TileID.IceBlock || Main.tile[num2, j + 1].TileType == TileID.BreakableIce)
					{
						num4 = ctx.HashRange(num * 100 + num2, 5131, 26, 32);
						num3 = 186;
					}
					if (Main.tile[num2, j + 1].TileType == TileID.JungleGrass)
					{
						num3 = 187;
						num4 = ctx.HashRange(num * 100 + num2, 5132, 0, 6);
					}
					if ((Main.tile[num2, j + 1].TileType == TileID.Ash || Main.tile[num2, j + 1].TileType == TileID.Hellstone) && ctx.HashRange(num * 100 + num2, 5133, 0, 3) < 2)
					{
						num3 = 187;
						num4 = ctx.HashRange(num * 100 + num2, 5134, 6, 9);
					}
					if (Main.tile[num2, j + 1].TileType == TileID.LihzahrdBrick)
					{
						num3 = 187;
						num4 = ctx.HashRange(num * 100 + num2, 5135, 18, 23);
					}
					if (Main.tile[num2, j + 1].TileType == TileID.MushroomGrass)
					{
						num4 = ctx.HashRange(num * 100 + num2, 5136, 32, 35);
						num3 = 186;
					}
					if (Main.tile[num2, j + 1].TileType == TileID.Sandstone || Main.tile[num2, j + 1].TileType == TileID.HardenedSand || Main.tile[num2, j + 1].TileType == TileID.DesertFossil)
					{
						num4 = ctx.HashRange(num * 100 + num2, 5137, 29, 35);
						num3 = 187;
					}
					if (Main.tile[num2, j + 1].TileType == TileID.Granite)
					{
						num4 = ctx.HashRange(num * 100 + num2, 5138, 35, 41);
						num3 = 187;
					}
					if (Main.tile[num2, j + 1].TileType == TileID.Marble)
					{
						num4 = ctx.HashRange(num * 100 + num2, 5139, 41, 47);
						num3 = 187;
					}
					if (num3 == 186 && num4 >= 7 && num4 <= 15 && ctx.HashRange(num * 100 + num2, 5140, 0, 75) == 0)
					{
						num3 = 187;
						num4 = 17;
					}
					if (Main.wallDungeon[Main.tile[num2, j].WallType] && ctx.HashRange(num * 100 + num2, 5141, 0, 3) != 0)
					{
						flag = true;
					}
					else
					{
						if (Main.tile[num2, j].LiquidType != LiquidID.Shimmer)
						{
							WorldGenHelper.PlaceTile(ctx, num2, j, num3, mute: true, forced: false, -1, num4);
						}
						if (Main.tile[num2, j].TileType == TileID.LargePiles || Main.tile[num2, j].TileType == TileID.LargePiles2)
						{
							flag = true;
						}
						if (flag && num3 == 186 && num4 <= 7)
						{
							int num5 = ctx.HashRange(i * 100, 5200, 1, 5);
							for (int k = 0; k < num5; k++)
							{
								int num6 = num2 + ctx.HashRange(i * 100 + k, 5201, -10, 11);
								int l = j - ctx.HashRange(i * 100 + k, 5202, 0, 5);
								if (!Main.tile[num6, l].HasTile)
								{
									for (; !Main.tile[num6, l + 1].HasTile && l < Main.maxTilesY - 5; l++)
									{
									}
									int x = ctx.HashRange(i * 100 + k, 5203, 12, 36);
									WorldGenHelper.PlaceSmallPile(ctx, num6, l, x, 0, 185);
								}
							}
						}
					}
				}
			}
		}
		for (int m = 0; (double)m < (double)Main.maxTilesX * 0.01; m++)
		{
			int num7 = Main.maxTilesX / 2;
			bool flag2 = false;
			while (!flag2 && num7 > 0)
			{
				num7--;
				int num8 = ctx.HashRange(m * 100 + num7, 5210, 25, Main.maxTilesX - 25);
				int n = ctx.HashRange(m * 100 + num7, 5211, Main.maxTilesY - 300, Main.maxTilesY - 10);
				if (!Main.tile[num8, n].HasTile)
				{
					int num9 = 186;
					for (; !Main.tile[num8, n + 1].HasTile && n < Main.maxTilesY - 5; n++)
					{
					}
					int num10 = ctx.HashRange(m * 100 + num7, 5212, 0, 22);
					if (num10 >= 16 && num10 <= 22)
					{
						num10 = ctx.HashRange(m * 100 + num7, 5213, 0, 22);
					}
					if (n > Main.maxTilesY - 300 || Main.wallDungeon[Main.tile[num8, n].WallType] || Main.tile[num8, n + 1].TileType == TileID.WoodBlock || Main.tile[num8, n + 1].TileType == TileID.Platforms)
					{
						num10 = ctx.HashRange(m * 100 + num7, 5214, 0, 7);
					}
					if ((Main.tile[num8, n + 1].TileType == TileID.Ash || Main.tile[num8, n + 1].TileType == TileID.Hellstone) && ctx.HashRange(m * 100 + num7, 5215, 0, 3) < 2)
					{
						num9 = 187;
						num10 = ctx.HashRange(m * 100 + num7, 5216, 6, 9);
					}
					if (Main.tile[num8, n + 1].TileType == TileID.SnowBlock || Main.tile[num8, n + 1].TileType == TileID.IceBlock || Main.tile[num8, n + 1].TileType == TileID.BreakableIce)
					{
						num10 = ctx.HashRange(m * 100 + num7, 5217, 26, 32);
					}
					WorldGenHelper.PlaceTile(ctx, num8, n, num9, mute: true, forced: false, -1, num10);
					if (Main.tile[num8, n].TileType == TileID.LargePiles || Main.tile[num8, n].TileType == TileID.LargePiles2)
					{
						flag2 = true;
					}
					if (flag2 && num9 == 186 && num10 <= 7)
					{
						int num11 = ctx.HashRange(m * 100 + num7, 5218, 1, 5);
						for (int num12 = 0; num12 < num11; num12++)
						{
							int num13 = num8 + ctx.HashRange(m * 100 + num7 + num12, 5219, -10, 11);
							int num14 = n - ctx.HashRange(m * 100 + num7 + num12, 5220, 0, 5);
							if (!Main.tile[num13, num14].HasTile)
							{
								for (; !Main.tile[num13, num14 + 1].HasTile && num14 < Main.maxTilesY - 5; num14++)
								{
								}
								int x2 = ctx.HashRange(m * 100 + num7 + num12, 5221, 12, 36);
								WorldGenHelper.PlaceSmallPile(ctx, num13, num14, x2, 0, 185);
							}
						}
					}
				}
			}
		}
		for (int num15 = 0; (double)num15 < (double)Main.maxTilesX * 0.003; num15++)
		{
			int num16 = Main.maxTilesX / 2;
			bool flag3 = false;
			while (!flag3 && num16 > 0)
			{
				num16--;
				int num17 = 186;
				int num18 = ctx.HashRange(num15 * 100 + num16, 5230, 25, Main.maxTilesX - 25);
				int num19 = ctx.HashRange(num15 * 100 + num16, 5231, 10, (int)Main.worldSurface);
				while (WorldGenHelper.OceanDepths(ctx, num18, num19))
				{
					num18 = ctx.HashRange(num15 * 100 + num16 + 1000, 5232, 25, Main.maxTilesX - 25);
					num19 = ctx.HashRange(num15 * 100 + num16 + 1000, 5233, 10, (int)Main.worldSurface);
				}
				if (!Main.tile[num18, num19].HasTile)
				{
					for (; !Main.tile[num18, num19 + 1].HasTile && num19 < Main.maxTilesY - 5; num19++)
					{
					}
					int num20 = ctx.HashRange(num15 * 100 + num16, 5234, 7, 13);
					if (num19 > Main.maxTilesY - 300 || Main.wallDungeon[Main.tile[num18, num19].WallType] || Main.tile[num18, num19 + 1].TileType == TileID.WoodBlock || Main.tile[num18, num19 + 1].TileType == TileID.Platforms || Main.tile[num18, num19 + 1].TileType == TileID.Ebonstone || Main.tile[num18, num19 + 1].TileType == TileID.Crimstone || Main.tile[num18, num19 + 1].TileType == TileID.Crimsand || Main.tile[num18, num19 + 1].TileType == TileID.Ebonsand)
					{
						num20 = -1;
					}
					if (Main.tile[num18, num19 + 1].TileType == TileID.SnowBlock || Main.tile[num18, num19 + 1].TileType == TileID.IceBlock || Main.tile[num18, num19 + 1].TileType == TileID.BreakableIce)
					{
						num20 = ctx.HashRange(num15 * 100 + num16, 5235, 26, 32);
					}
					if (Main.tile[num18, num19 + 1].TileType == TileID.Sand)
					{
						num17 = 187;
						num20 = ctx.HashRange(num15 * 100 + num16, 5236, 52, 55);
					}
					if (Main.tile[num18, num19 + 1].TileType == TileID.Grass || Main.tile[num18 - 1, num19 + 1].TileType == TileID.Grass || Main.tile[num18 + 1, num19 + 1].TileType == TileID.Grass)
					{
						num17 = 187;
						num20 = ctx.HashRange(num15 * 100 + num16, 5237, 14, 17);
					}
					if (Main.tile[num18, num19 + 1].TileType == TileID.SandstoneBrick || Main.tile[num18, num19 + 1].TileType == TileID.SandStoneSlab)
					{
						num17 = 186;
						num20 = ctx.HashRange(num15 * 100 + num16, 5238, 0, 7);
					}
					if (num20 >= 0)
					{
						WorldGenHelper.PlaceTile(ctx, num18, num19, num17, mute: true, forced: false, -1, num20);
					}
					if (Main.tile[num18, num19].TileType == num17)
					{
						flag3 = true;
					}
				}
			}
		}
		for (int num21 = 0; (double)num21 < (double)Main.maxTilesX * 0.0035; num21++)
		{
			int num22 = Main.maxTilesX / 2;
			bool flag4 = false;
			while (!flag4 && num22 > 0)
			{
				num22--;
				int num23 = ctx.HashRange(num21 * 100 + num22, 5240, 25, Main.maxTilesX - 25);
				int num24 = ctx.HashRange(num21 * 100 + num22, 5241, 10, (int)Main.worldSurface);
				if (!Main.tile[num23, num24].HasTile && Main.tile[num23, num24].WallType > WallID.None)
				{
					int num25 = 186;
					for (; !Main.tile[num23, num24 + 1].HasTile && num24 < Main.maxTilesY - 5; num24++)
					{
					}
					int num26 = ctx.HashRange(num21 * 100 + num22, 5242, 7, 13);
					if (num24 > Main.maxTilesY - 300 || Main.wallDungeon[Main.tile[num23, num24].WallType] || Main.tile[num23, num24 + 1].TileType == TileID.WoodBlock || Main.tile[num23, num24 + 1].TileType == TileID.Platforms)
					{
						num26 = -1;
					}
					if (Main.tile[num23, num24 + 1].TileType == TileID.Ebonstone)
					{
						num26 = ctx.HashRange(num21 * 100 + num22, 5243, 0, 7);
					}
					if (Main.tile[num23, num24 + 1].TileType == TileID.SnowBlock || Main.tile[num23, num24 + 1].TileType == TileID.IceBlock || Main.tile[num23, num24 + 1].TileType == TileID.BreakableIce)
					{
						num26 = ctx.HashRange(num21 * 100 + num22, 5244, 26, 32);
					}
					if (Main.tile[num23, num24 + 1].TileType == TileID.Grass || Main.tile[num23 - 1, num24 + 1].TileType == TileID.Grass || Main.tile[num23 + 1, num24 + 1].TileType == TileID.Grass)
					{
						num25 = 187;
						num26 = ctx.HashRange(num21 * 100 + num22, 5245, 14, 17);
					}
					if (Main.tile[num23, num24 + 1].TileType == TileID.SandstoneBrick || Main.tile[num23, num24 + 1].TileType == TileID.SandStoneSlab)
					{
						num25 = 186;
						num26 = ctx.HashRange(num21 * 100 + num22, 5246, 0, 7);
					}
					if (num26 >= 0)
					{
						WorldGenHelper.PlaceTile(ctx, num23, num24, num25, mute: true, forced: false, -1, num26);
					}
					if (Main.tile[num23, num24].TileType == num25)
					{
						flag4 = true;
					}
					if (flag4 && num26 <= 7)
					{
						int num27 = ctx.HashRange(num21 * 100 + num22, 5247, 1, 5);
						for (int num28 = 0; num28 < num27; num28++)
						{
							int num29 = num23 + ctx.HashRange(num21 * 100 + num22 + num28, 5248, -10, 11);
							int num30 = num24 - ctx.HashRange(num21 * 100 + num22 + num28, 5249, 0, 5);
							if (!Main.tile[num29, num30].HasTile)
							{
								for (; !Main.tile[num29, num30 + 1].HasTile && num30 < Main.maxTilesY - 5; num30++)
								{
								}
								int x3 = ctx.HashRange(num21 * 100 + num22 + num28, 5250, 12, 36);
								WorldGenHelper.PlaceSmallPile(ctx, num29, num30, x3, 0, 185);
							}
						}
					}
				}
			}
		}
		for (int num31 = 0; (double)num31 < (double)Main.maxTilesX * 0.6; num31++)
		{
			int num32 = Main.maxTilesX / 2;
			bool flag5 = false;
			while (!flag5 && num32 > 0)
			{
				num32--;
				int num33 = ctx.HashRange(num31 * 100 + num32, 5260, 25, Main.maxTilesX - 25);
				int num34 = ctx.HashRange(num31 * 100 + num32, 5261, (int)Main.worldSurface, Main.maxTilesY - 20);
				if (Main.tile[num33, num34].WallType == WallID.LihzahrdBrickUnsafe && ctx.HashRange(num31 * 100 + num32, 5262, 0, 2) == 0)
				{
					num33 = ctx.HashRange(num31 * 100 + num32 + 1000, 5263, 25, Main.maxTilesX - 25);
					num34 = ctx.HashRange(num31 * 100 + num32 + 1000, 5264, (int)Main.worldSurface, Main.maxTilesY - 20);
				}
				while (WorldGenHelper.OceanDepths(ctx, num33, num34))
				{
					num33 = ctx.HashRange(num31 * 100 + num32 + 2000, 5265, 25, Main.maxTilesX - 25);
					num34 = ctx.HashRange(num31 * 100 + num32 + 2000, 5266, (int)Main.worldSurface, Main.maxTilesY - 20);
				}
				if (!Main.tile[num33, num34].HasTile)
				{
					for (; !Main.tile[num33, num34 + 1].HasTile && num34 < Main.maxTilesY - 5; num34++)
					{
					}
					int num35 = ctx.HashRange(num31 * 100 + num32, 5267, 0, 2);
					int num36 = ctx.HashRange(num31 * 100 + num32, 5268, 0, 36);
					if (num36 >= 28 && num36 <= 35)
					{
						num36 = ctx.HashRange(num31 * 100 + num32, 5269, 0, 36);
					}
					if (num35 == 1)
					{
						num36 = ctx.HashRange(num31 * 100 + num32, 5270, 0, 25);
						if (num36 >= 16 && num36 <= 24)
						{
							num36 = ctx.HashRange(num31 * 100 + num32, 5271, 0, 25);
						}
					}
					if (num34 > Main.maxTilesY - 300)
					{
						if (num35 == 0)
						{
							num36 = ctx.HashRange(num31 * 100 + num32, 5272, 12, 28);
						}
						if (num35 == 1)
						{
							num36 = ctx.HashRange(num31 * 100 + num32, 5273, 6, 16);
						}
					}
					if (Main.wallDungeon[Main.tile[num33, num34].WallType] || Main.tile[num33, num34 + 1].TileType == TileID.WoodBlock || Main.tile[num33, num34 + 1].TileType == TileID.Platforms || Main.tile[num33, num34 + 1].TileType == TileID.Ebonstone || Main.tile[num33, num34 + 1].TileType == TileID.Crimstone || Main.tile[num33, num34].WallType == WallID.LihzahrdBrickUnsafe)
					{
						if (num35 == 0 && num36 < 12)
						{
							num36 += 12;
						}
						if (num35 == 1 && num36 < 6)
						{
							num36 += 6;
						}
						if (num35 == 1 && num36 >= 17)
						{
							num36 -= 10;
						}
					}
					if (Main.tile[num33, num34 + 1].TileType == TileID.SnowBlock || Main.tile[num33, num34 + 1].TileType == TileID.IceBlock || Main.tile[num33, num34 + 1].TileType == TileID.BreakableIce)
					{
						if (num35 == 0 && num36 < 12)
						{
							num36 += 36;
						}
						if (num35 == 1 && num36 >= 20)
						{
							num36 += 6;
						}
						if (num35 == 1 && num36 < 6)
						{
							num36 += 25;
						}
					}
					if (Main.tile[num33, num34 + 1].TileType == TileID.SandstoneBrick || Main.tile[num33, num34 + 1].TileType == TileID.SandStoneSlab)
					{
						if (num35 == 0)
						{
							num36 = ctx.HashRange(num31 * 100 + num32, 5274, 12, 28);
						}
						if (num35 == 1)
						{
							num36 = ctx.HashRange(num31 * 100 + num32, 5275, 12, 19);
						}
					}
					if (Main.tile[num33, num34 + 1].TileType == TileID.Granite)
					{
						if (num35 == 0)
						{
							num36 = ctx.HashRange(num31 * 100 + num32, 5276, 60, 66);
						}
						if (num35 == 1)
						{
							num36 = ctx.HashRange(num31 * 100 + num32, 5277, 47, 53);
						}
					}
					if (Main.tile[num33, num34 + 1].TileType == TileID.Marble)
					{
						if (num35 == 0)
						{
							num36 = ctx.HashRange(num31 * 100 + num32, 5278, 66, 72);
						}
						if (num35 == 1)
						{
							num36 = ctx.HashRange(num31 * 100 + num32, 5279, 53, 59);
						}
					}
					if (Main.wallDungeon[Main.tile[num33, num34].WallType] && ctx.HashRange(num31 * 100 + num32, 5280, 0, 3) != 0)
					{
						flag5 = true;
					}
					else if (Main.tile[num33, num34].LiquidType != LiquidID.Shimmer)
					{
						flag5 = WorldGenHelper.PlaceSmallPile(ctx, num33, num34, num36, num35, 185);
					}
					if (flag5 && num35 == 1 && num36 >= 6 && num36 <= 15)
					{
						int num37 = ctx.HashRange(num31 * 100 + num32, 5281, 1, 5);
						for (int num38 = 0; num38 < num37; num38++)
						{
							int num39 = num33 + ctx.HashRange(num31 * 100 + num32 + num38, 5282, -10, 11);
							int num40 = num34 - ctx.HashRange(num31 * 100 + num32 + num38, 5283, 0, 5);
							if (!Main.tile[num39, num40].HasTile)
							{
								for (; !Main.tile[num39, num40 + 1].HasTile && num40 < Main.maxTilesY - 5; num40++)
								{
								}
								int x4 = ctx.HashRange(num31 * 100 + num32 + num38, 5284, 12, 36);
								WorldGenHelper.PlaceSmallPile(ctx, num39, num40, x4, 0, 185);
							}
						}
					}
				}
			}
		}
		for (int num41 = 0; (double)num41 < (double)Main.maxTilesX * 0.02; num41++)
		{
			int num42 = Main.maxTilesX / 2;
			bool flag6 = false;
			while (!flag6 && num42 > 0)
			{
				num42--;
				int num43 = ctx.HashRange(num41 * 100 + num42, 5290, 25, Main.maxTilesX - 25);
				int num44 = ctx.HashRange(num41 * 100 + num42, 5291, 15, (int)Main.worldSurface);
				while (WorldGenHelper.OceanDepths(ctx, num43, num44))
				{
					num43 = ctx.HashRange(num41 * 100 + num42 + 1000, 5292, 25, Main.maxTilesX - 25);
					num44 = ctx.HashRange(num41 * 100 + num42 + 1000, 5293, 15, (int)Main.worldSurface);
				}
				if (!Main.tile[num43, num44].HasTile)
				{
					for (; !Main.tile[num43, num44 + 1].HasTile && num44 < Main.maxTilesY - 5; num44++)
					{
					}
					int num45 = ctx.HashRange(num41 * 100 + num42, 5294, 0, 2);
					int num46 = ctx.HashRange(num41 * 100 + num42, 5295, 0, 11);
					if (num45 == 1)
					{
						num46 = ctx.HashRange(num41 * 100 + num42, 5296, 0, 5);
					}
					if (Main.tile[num43, num44 + 1].TileType == TileID.SnowBlock || Main.tile[num43, num44 + 1].TileType == TileID.IceBlock || Main.tile[num43, num44 + 1].TileType == TileID.BreakableIce)
					{
						if (num45 == 0 && num46 < 12)
						{
							num46 += 36;
						}
						if (num45 == 1 && num46 >= 20)
						{
							num46 += 6;
						}
						if (num45 == 1 && num46 < 6)
						{
							num46 += 25;
						}
					}
					if (Main.tile[num43, num44 + 1].TileType == TileID.Grass && num45 == 1)
					{
						num46 = ctx.HashRange(num41 * 100 + num42, 5297, 38, 41);
					}
					if (Main.tile[num43, num44 + 1].TileType == TileID.SandstoneBrick || Main.tile[num43, num44 + 1].TileType == TileID.SandStoneSlab)
					{
						if (num45 == 0)
						{
							num46 = ctx.HashRange(num41 * 100 + num42, 5298, 12, 28);
						}
						if (num45 == 1)
						{
							num46 = ctx.HashRange(num41 * 100 + num42, 5299, 12, 19);
						}
					}
					if (!Main.wallDungeon[Main.tile[num43, num44].WallType] && Main.tile[num43, num44 + 1].TileType != TileID.WoodBlock && Main.tile[num43, num44 + 1].TileType != TileID.Platforms && Main.tile[num43, num44 + 1].TileType != TileID.BlueDungeonBrick && Main.tile[num43, num44 + 1].TileType != TileID.GreenDungeonBrick && Main.tile[num43, num44 + 1].TileType != TileID.PinkDungeonBrick && Main.tile[num43, num44 + 1].TileType != TileID.CrackedBlueDungeonBrick && Main.tile[num43, num44 + 1].TileType != TileID.CrackedGreenDungeonBrick && Main.tile[num43, num44 + 1].TileType != TileID.CrackedPinkDungeonBrick && Main.tile[num43, num44 + 1].TileType != TileID.GoldBrick && Main.tile[num43, num44 + 1].TileType != TileID.SilverBrick && Main.tile[num43, num44 + 1].TileType != TileID.CopperBrick && Main.tile[num43, num44 + 1].TileType != TileID.TinBrick && Main.tile[num43, num44 + 1].TileType != TileID.TungstenBrick && Main.tile[num43, num44 + 1].TileType != TileID.PlatinumBrick && Main.tile[num43, num44 + 1].TileType != TileID.Sand && Main.tile[num43, num44 + 1].TileType != TileID.Ebonstone && Main.tile[num43, num44 + 1].TileType != TileID.Crimstone)
					{
						flag6 = WorldGenHelper.PlaceSmallPile(ctx, num43, num44, num46, num45, 185);
					}
				}
			}
		}
		for (int num47 = 0; (double)num47 < (double)Main.maxTilesX * 0.15; num47++)
		{
			int num48 = Main.maxTilesX / 2;
			bool flag7 = false;
			while (!flag7 && num48 > 0)
			{
				num48--;
				int num49 = ctx.HashRange(num47 * 100 + num48, 5300, 25, Main.maxTilesX - 25);
				int num50 = ctx.HashRange(num47 * 100 + num48, 5301, 15, (int)Main.worldSurface);
				if (!Main.tile[num49, num50].HasTile && (Main.tile[num49, num50].WallType == WallID.DirtUnsafe || Main.tile[num49, num50].WallType == WallID.SnowWallUnsafe))
				{
					for (; !Main.tile[num49, num50 + 1].HasTile && num50 < Main.maxTilesY - 5; num50++)
					{
					}
					int num51 = ctx.HashRange(num47 * 100 + num48, 5302, 0, 2);
					int num52 = ctx.HashRange(num47 * 100 + num48, 5303, 0, 11);
					if (num51 == 1)
					{
						num52 = ctx.HashRange(num47 * 100 + num48, 5304, 0, 5);
					}
					if (Main.tile[num49, num50 + 1].TileType == TileID.SnowBlock || Main.tile[num49, num50 + 1].TileType == TileID.IceBlock || Main.tile[num49, num50 + 1].TileType == TileID.BreakableIce)
					{
						if (num51 == 0 && num52 < 12)
						{
							num52 += 36;
						}
						if (num51 == 1 && num52 >= 20)
						{
							num52 += 6;
						}
						if (num51 == 1 && num52 < 6)
						{
							num52 += 25;
						}
					}
					if (Main.tile[num49, num50 + 1].TileType == TileID.Grass && num51 == 1)
					{
						num52 = ctx.HashRange(num47 * 100 + num48, 5305, 38, 41);
					}
					if (Main.tile[num49, num50 + 1].TileType == TileID.SandstoneBrick || Main.tile[num49, num50 + 1].TileType == TileID.SandStoneSlab)
					{
						if (num51 == 0)
						{
							num52 = ctx.HashRange(num47 * 100 + num48, 5306, 12, 28);
						}
						if (num51 == 1)
						{
							num52 = ctx.HashRange(num47 * 100 + num48, 5307, 12, 19);
						}
					}
					if ((Main.tile[num49, num50].LiquidAmount != byte.MaxValue || Main.tile[num49, num50 + 1].TileType != TileID.Sand || Main.tile[num49, num50].WallType != WallID.None) && !Main.wallDungeon[Main.tile[num49, num50].WallType] && Main.tile[num49, num50 + 1].TileType != TileID.WoodBlock && Main.tile[num49, num50 + 1].TileType != TileID.Platforms && Main.tile[num49, num50 + 1].TileType != TileID.BlueDungeonBrick && Main.tile[num49, num50 + 1].TileType != TileID.GreenDungeonBrick && Main.tile[num49, num50 + 1].TileType != TileID.PinkDungeonBrick && Main.tile[num49, num50 + 1].TileType != TileID.CrackedBlueDungeonBrick && Main.tile[num49, num50 + 1].TileType != TileID.CrackedGreenDungeonBrick && Main.tile[num49, num50 + 1].TileType != TileID.CrackedPinkDungeonBrick && Main.tile[num49, num50 + 1].TileType != TileID.GoldBrick && Main.tile[num49, num50 + 1].TileType != TileID.SilverBrick && Main.tile[num49, num50 + 1].TileType != TileID.CopperBrick && Main.tile[num49, num50 + 1].TileType != TileID.TinBrick && Main.tile[num49, num50 + 1].TileType != TileID.TungstenBrick && Main.tile[num49, num50 + 1].TileType != TileID.PlatinumBrick && Main.tile[num49, num50 + 1].TileType != TileID.Ebonstone && Main.tile[num49, num50 + 1].TileType != TileID.Crimstone)
					{
						flag7 = WorldGenHelper.PlaceSmallPile(ctx, num49, num50, num52, num51, 185);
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
		int num = 5;
		bool flag = true;
		int num2 = Main.maxTilesX / 2;
		if (Main.tenthAnniversaryWorld && !remixWorldGen)
		{
			int num3 = GenVars.beachBordersWidth + 15;
			num2 = ((ctx.HashRange(0, 5310, 0, 2) != 0) ? (Main.maxTilesX - num3) : num3);
		}
		while (flag)
		{
			int num4 = num2 + ctx.HashRange(0, 5311, -num, num + 1);
			for (int i = 0; i < Main.maxTilesY; i++)
			{
				if (Main.tile[num4, i].HasTile)
				{
					Main.spawnTileX = num4;
					Main.spawnTileY = i;
					break;
				}
			}
			flag = false;
			num++;
			if ((double)Main.spawnTileY > Main.worldSurface)
			{
				flag = true;
			}
			if (Main.tile[Main.spawnTileX, Main.spawnTileY - 1].LiquidAmount > 0)
			{
				flag = true;
			}
		}
		int num5 = 10;
		while ((double)Main.spawnTileY > Main.worldSurface)
		{
			int num6 = ctx.HashRange(num5, 5312, num2 - num5, num2 + num5);
			for (int j = 0; j < Main.maxTilesY; j++)
			{
				if (Main.tile[num6, j].HasTile)
				{
					Main.spawnTileX = num6;
					Main.spawnTileY = j;
					break;
				}
			}
			num5++;
		}
		if (remixWorldGen)
		{
			int num7 = Main.maxTilesY - 10;
			while (WorldGenHelper.SolidTile(ctx, Main.spawnTileX, num7))
			{
				num7--;
			}
			Main.spawnTileY = num7 + 1;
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
					int num = -1;
					int num2 = -1;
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
										num = m;
										num2 = n;
									}
								}
							}
						}
					}
					if (flag && num > -1 && num2 > -1 && countDirtTiles(num, num2) < maxTileCount)
					{
						try
						{
							ushort wallType = 63;
							if (dontStarveWorldGen && ctx.HashRange(globalX * 10000 + j, 3801, 0, 3) != 0)
							{
								wallType = 62;
							}
							Spread.Wall2(num, num2, wallType);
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
			for (int num4 = 10; (double)num4 < Main.worldSurface - 1.0; num4++)
			{
				if (Main.tile[x2, num4].WallType == WallID.GrassUnsafe && ctx.HashRange(globalX2 * 10000 + num4, 3802, 0, 10) == 0)
				{
					Main.tile[x2, num4].WallType = WallID.FlowerUnsafe;
				}
				if (Main.tile[x2, num4].HasTile && Main.tile[x2, num4].TileType == TileID.Dirt)
				{
					bool flag2 = false;
					for (int num5 = x2 - 1; num5 <= x2 + 1; num5++)
					{
						for (int num6 = num4 - 1; num6 <= num4 + 1; num6++)
						{
							if (Main.tile[num5, num6].WallType == WallID.GrassUnsafe || Main.tile[num5, num6].WallType == WallID.FlowerUnsafe)
							{
								flag2 = true;
								break;
							}
						}
					}
					if (flag2)
					{
						WorldGenHelper.SpreadGrass(ctx, x2, num4);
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
			int num;
			if (remixWorldGen)
			{
				num = NPC.NewNPC(new EntitySource_WorldGen(), Main.spawnTileX * 16, Main.spawnTileY * 16, NPCID.TaxCollector);
				NPC.savedTaxCollector = true;
			}
			else
			{
				num = NPC.NewNPC(new EntitySource_WorldGen(), Main.spawnTileX * 16, Main.spawnTileY * 16, NPCID.Guide);
			}
			Main.npc[num].homeTileX = Main.spawnTileX;
			Main.npc[num].homeTileY = Main.spawnTileY;
			Main.npc[num].direction = 1;
			Main.npc[num].homeless = true;
			Main.npc[num].GivenName = Language.GetTextValue("GuideNames.Andrew");
			BirthdayParty.CelebratingNPCs.Add(num);
			Point adjustedFloorPosition = WorldGenHelper.GetAdjustedFloorPosition(ctx, Main.spawnTileX + 2, Main.spawnTileY);
			num = NPC.NewNPC(new EntitySource_WorldGen(), adjustedFloorPosition.X * 16, adjustedFloorPosition.Y * 16, NPCID.Steampunker);
			Main.npc[num].homeTileX = adjustedFloorPosition.X;
			Main.npc[num].homeTileY = adjustedFloorPosition.Y;
			Main.npc[num].direction = -1;
			Main.npc[num].homeless = true;
			Main.npc[num].GivenName = Language.GetTextValue("SteampunkerNames.Whitney");
			BirthdayParty.CelebratingNPCs.Add(num);
			adjustedFloorPosition = WorldGenHelper.GetAdjustedFloorPosition(ctx, Main.spawnTileX - 2, Main.spawnTileY);
			num = NPC.NewNPC(new EntitySource_WorldGen(), adjustedFloorPosition.X * 16, adjustedFloorPosition.Y * 16, NPCID.Princess);
			Main.npc[num].homeTileX = adjustedFloorPosition.X;
			Main.npc[num].homeTileY = adjustedFloorPosition.Y;
			Main.npc[num].direction = 1;
			Main.npc[num].homeless = true;
			Main.npc[num].GivenName = Language.GetTextValue("PrincessNames.Yorai");
			BirthdayParty.CelebratingNPCs.Add(num);
			NPC.unlockedPrincessSpawn = true;
			adjustedFloorPosition = WorldGenHelper.GetAdjustedFloorPosition(ctx, Main.spawnTileX + 4, Main.spawnTileY);
			num = NPC.NewNPC(new EntitySource_WorldGen(), adjustedFloorPosition.X * 16, adjustedFloorPosition.Y * 16, NPCID.PartyGirl);
			Main.npc[num].homeTileX = adjustedFloorPosition.X;
			Main.npc[num].homeTileY = adjustedFloorPosition.Y;
			Main.npc[num].direction = -1;
			Main.npc[num].homeless = true;
			Main.npc[num].GivenName = Language.GetTextValue("PartyGirlNames.Amanda");
			BirthdayParty.CelebratingNPCs.Add(num);
			NPC.unlockedPartyGirlSpawn = true;
			adjustedFloorPosition = WorldGenHelper.GetAdjustedFloorPosition(ctx, Main.spawnTileX - 4, Main.spawnTileY);
			if (Main.remixWorld)
			{
				num = NPC.NewNPC(new EntitySource_WorldGen(), adjustedFloorPosition.X * 16, adjustedFloorPosition.Y * 16, NPCID.TownSlimeRainbow);
				Main.npc[num].GivenName = Language.GetTextValue("SlimeNames_Rainbow.Slimestar");
				NPC.unlockedSlimeRainbowSpawn = true;
			}
			else
			{
				num = NPC.NewNPC(new EntitySource_WorldGen(), adjustedFloorPosition.X * 16, adjustedFloorPosition.Y * 16, NPCID.TownBunny);
				NPC.boughtBunny = true;
				Main.npc[num].townNpcVariationIndex = 1;
			}
			Main.npc[num].homeTileX = adjustedFloorPosition.X;
			Main.npc[num].homeTileY = adjustedFloorPosition.Y;
			Main.npc[num].direction = 1;
			Main.npc[num].homeless = true;
		}
		else if (remixWorldGen)
		{
			int num2 = NPC.NewNPC(new EntitySource_WorldGen(), Main.spawnTileX * 16, Main.spawnTileY * 16, NPCID.TaxCollector);
			Main.npc[num2].homeTileX = Main.spawnTileX;
			Main.npc[num2].homeTileY = Main.spawnTileY;
			Main.npc[num2].direction = 1;
			Main.npc[num2].homeless = true;
			NPC.savedTaxCollector = true;
		}
		else if (notTheBees)
		{
			int num3 = NPC.NewNPC(new EntitySource_WorldGen(), Main.spawnTileX * 16, Main.spawnTileY * 16, NPCID.Merchant);
			Main.npc[num3].homeTileX = Main.spawnTileX;
			Main.npc[num3].homeTileY = Main.spawnTileY;
			Main.npc[num3].direction = 1;
			Main.npc[num3].homeless = true;
			NPC.unlockedMerchantSpawn = true;
		}
		else if (drunkWorldGen)
		{
			int num4 = NPC.NewNPC(new EntitySource_WorldGen(), Main.spawnTileX * 16, Main.spawnTileY * 16, NPCID.PartyGirl);
			Main.npc[num4].homeTileX = Main.spawnTileX;
			Main.npc[num4].homeTileY = Main.spawnTileY;
			Main.npc[num4].direction = 1;
			Main.npc[num4].homeless = true;
			NPC.unlockedPartyGirlSpawn = true;
		}
		else if (getGoodWorldGen)
		{
			int num5 = NPC.NewNPC(new EntitySource_WorldGen(), Main.spawnTileX * 16, Main.spawnTileY * 16, NPCID.Demolitionist);
			Main.npc[num5].homeTileX = Main.spawnTileX;
			Main.npc[num5].homeTileY = Main.spawnTileY;
			Main.npc[num5].direction = 1;
			Main.npc[num5].homeless = true;
			NPC.unlockedDemolitionistSpawn = true;
		}
		else
		{
			int num6 = NPC.NewNPC(new EntitySource_WorldGen(), Main.spawnTileX * 16, Main.spawnTileY * 16, NPCID.Guide);
			Main.npc[num6].homeTileX = Main.spawnTileX;
			Main.npc[num6].homeTileY = Main.spawnTileY;
			Main.npc[num6].direction = 1;
			Main.npc[num6].homeless = true;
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
		Liquid.QuickWater(3);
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
			int num = 0;
			while (num < Main.maxTilesY)
			{
				Tile tile = Main.tile[x, num];
				if (tile.HasTile && !WorldGenHelper.SolidTile(ctx, x, num + 1))
				{
					tile = Main.tile[x, num];
					if (tile.TileType != TileID.Sand)
					{
						tile = Main.tile[x, num];
						if (tile.TileType != TileID.Ebonsand)
						{
							tile = Main.tile[x, num];
							if (tile.TileType != TileID.Crimsand)
							{
								tile = Main.tile[x, num];
								if (tile.TileType != TileID.Slush)
								{
									tile = Main.tile[x, num];
									if (tile.TileType != TileID.Silt)
									{
										goto IL_06be;
									}
								}
							}
						}
					}
					if ((double)num < Main.worldSurface + 10.0)
					{
						tile = Main.tile[x, num + 1];
						if (!tile.HasTile)
						{
							tile = Main.tile[x, num + 1];
							if (tile.WallType != WallID.CorruptionUnsafe4 && !WorldGenHelper.OceanDepths(ctx, x, num))
							{
								int num2 = 10;
								int num3 = num + 1;
								for (int j = num3; j < num3 + 10; j++)
								{
									tile = Main.tile[x, j];
									if (tile.HasTile)
									{
										tile = Main.tile[x, j];
										if (tile.TileType == TileID.MinecartTrack)
										{
											num2 = 0;
											break;
										}
									}
								}
								while (true)
								{
									tile = Main.tile[x, num3];
									if (tile.HasTile || num2 <= 0 || num3 >= Main.maxTilesY - 50)
									{
										break;
									}
									tile = Main.tile[x, num3 - 1];
									tile.Slope = (SlopeType)0;
									tile = Main.tile[x, num3 - 1];
									tile.IsHalfBlock = false;
									tile = Main.tile[x, num3];
									tile.HasTile = true;
									tile = Main.tile[x, num3];
									ref ushort type = ref tile.TileType;
									tile = Main.tile[x, num];
									type = tile.TileType;
									tile = Main.tile[x, num3];
									tile.Slope = (SlopeType)0;
									tile = Main.tile[x, num3];
									tile.IsHalfBlock = false;
									num3++;
									num2--;
								}
								if (num2 == 0)
								{
									tile = Main.tile[x, num3];
									if (!tile.HasTile)
									{
										tile = Main.tile[x, num];
										switch (tile.TileType)
										{
										case TileID.Sand:
											tile = Main.tile[x, num3];
											tile.TileType = TileID.HardenedSand;
											tile = Main.tile[x, num3];
											tile.HasTile = true;
											break;
										case TileID.Ebonsand:
											tile = Main.tile[x, num3];
											tile.TileType = TileID.CorruptHardenedSand;
											tile = Main.tile[x, num3];
											tile.HasTile = true;
											break;
										case TileID.Crimsand:
											tile = Main.tile[x, num3];
											tile.TileType = TileID.CrimsonHardenedSand;
											tile = Main.tile[x, num3];
											tile.HasTile = true;
											break;
										case TileID.Slush:
											tile = Main.tile[x, num3];
											tile.TileType = TileID.SnowBlock;
											tile = Main.tile[x, num3];
											tile.HasTile = true;
											break;
										case TileID.Silt:
											tile = Main.tile[x, num3];
											tile.TileType = TileID.Stone;
											tile = Main.tile[x, num3];
											tile.HasTile = true;
											break;
										}
										goto IL_0690;
									}
								}
								tile = Main.tile[x, num3];
								if (tile.HasTile)
								{
									bool[] tileSolid = Main.tileSolid;
									tile = Main.tile[x, num3];
									if (tileSolid[tile.TileType])
									{
										bool[] tileSolidTop = Main.tileSolidTop;
										tile = Main.tile[x, num3];
										if (!tileSolidTop[tile.TileType])
										{
											tile = Main.tile[x, num3];
											tile.Slope = (SlopeType)0;
											tile = Main.tile[x, num3];
											tile.IsHalfBlock = false;
										}
									}
								}
								goto IL_0690;
							}
						}
					}
					bool[] tileSolid2 = Main.tileSolid;
					tile = Main.tile[x, num + 1];
					if (tileSolid2[tile.TileType])
					{
						bool[] tileSolidTop2 = Main.tileSolidTop;
						tile = Main.tile[x, num + 1];
						if (!tileSolidTop2[tile.TileType])
						{
							tile = Main.tile[x, num + 1];
							if (!tile.TopSlope)
							{
								tile = Main.tile[x, num + 1];
								if (!tile.IsHalfBlock)
								{
									goto IL_05aa;
								}
							}
							tile = Main.tile[x, num + 1];
							tile.Slope = (SlopeType)0;
							tile = Main.tile[x, num + 1];
							tile.IsHalfBlock = false;
							goto IL_0690;
						}
					}
					goto IL_05aa;
				}
				goto IL_06be;
				IL_05aa:
				tile = Main.tile[x, num];
				switch (tile.TileType)
				{
				case TileID.Sand:
					tile = Main.tile[x, num];
					tile.TileType = TileID.HardenedSand;
					break;
				case TileID.Ebonsand:
					tile = Main.tile[x, num];
					tile.TileType = TileID.CorruptHardenedSand;
					break;
				case TileID.Crimsand:
					tile = Main.tile[x, num];
					tile.TileType = TileID.CrimsonHardenedSand;
					break;
				case TileID.Slush:
					tile = Main.tile[x, num];
					tile.TileType = TileID.SnowBlock;
					break;
				case TileID.Silt:
					tile = Main.tile[x, num];
					tile.TileType = TileID.Stone;
					break;
				}
				goto IL_0690;
				IL_0753:
				tile = Main.tile[x, num];
				if (tile.TileType != TileID.AntlionLarva)
				{
					tile = Main.tile[x, num];
					if (tile.TileType != TileID.LargePiles2)
					{
						tile = Main.tile[x, num];
						if (tile.TileType != TileID.Stalactite)
						{
							goto IL_07bb;
						}
					}
				}
				WorldGenHelper.TileFrame(ctx, x, num);
				goto IL_07bb;
				IL_0825:
				tile = Main.tile[x, num];
				if (tile.TileType == TileID.DemonAltar)
				{
					WorldGenHelper.TileFrame(ctx, x, num);
				}
				bool[] isATreeTrunk = TileID.Sets.IsATreeTrunk;
				tile = Main.tile[x, num];
				if (!isATreeTrunk[tile.TileType])
				{
					tile = Main.tile[x, num];
					if (tile.TileType != TileID.PalmTree)
					{
						goto IL_0896;
					}
				}
				WorldGenHelper.TileFrame(ctx, x, num);
				goto IL_0896;
				IL_0690:
				tile = Main.tile[x, num - 1];
				if (tile.TileType == TileID.PalmTree)
				{
					WorldGenHelper.TileFrame(ctx, x, num - 1);
				}
				goto IL_06be;
				IL_07bb:
				tile = Main.tile[x, num];
				if (tile.TileType == TileID.Pots)
				{
					WorldGenHelper.TileFrame(ctx, x, num);
				}
				tile = Main.tile[x, num];
				if (tile.TileType != TileID.ClosedDoor)
				{
					tile = Main.tile[x, num];
					if (tile.TileType != TileID.OpenDoor)
					{
						goto IL_0825;
					}
				}
				WorldGenHelper.TileFrame(ctx, x, num);
				goto IL_0825;
				IL_0896:
				tile = Main.tile[x, num];
				if (tile.TileType == TileID.Traps)
				{
					tile = Main.tile[x, num];
					tile.Slope = (SlopeType)0;
					tile = Main.tile[x, num];
					tile.IsHalfBlock = false;
				}
				tile = Main.tile[x, num];
				if (tile.HasTile)
				{
					bool[] boulders = TileID.Sets.Boulders;
					tile = Main.tile[x, num];
					if (boulders[tile.TileType])
					{
						tile = Main.tile[x, num];
						int num4 = tile.TileFrameX / 18;
						int num5 = x;
						num5 -= num4;
						tile = Main.tile[x, num];
						int num6 = tile.TileFrameY / 18;
						int num7 = num;
						num7 -= num6;
						bool flag = false;
						for (int k = 0; k < 2; k++)
						{
							Tile tile2 = Main.tile[num5 + k, num7 - 1];
							if (tile2 != null && tile2.HasTile && tile2.TileType == TileID.DemonAltar)
							{
								flag = true;
								break;
							}
							for (int l = 0; l < 2; l++)
							{
								int bx = num5 + k;
								int by = num7 + l;
								tile = Main.tile[bx, by];
								tile.HasTile = true;
								tile = Main.tile[bx, by];
								tile.Slope = (SlopeType)0;
								tile = Main.tile[bx, by];
								tile.IsHalfBlock = false;
								tile = Main.tile[bx, by];
								ref ushort type2 = ref tile.TileType;
								tile = Main.tile[x, num];
								type2 = tile.TileType;
								tile = Main.tile[bx, by];
								tile.TileFrameX = (short)(k * 18);
								tile = Main.tile[bx, by];
								tile.TileFrameY = (short)(l * 18);
							}
						}
						if (flag)
						{
							ushort num8 = 0;
							tile = Main.tile[x, num];
							if (tile.TileType == TileID.RollingCactus)
							{
								num8 = 397;
							}
							for (int m = 0; m < 2; m++)
							{
								for (int n = 0; n < 2; n++)
								{
									int bx2 = num5 + m;
									int by2 = num7 + n;
									tile = Main.tile[bx2, by2];
									tile.HasTile = true;
									tile = Main.tile[bx2, by2];
									tile.Slope = (SlopeType)0;
									tile = Main.tile[bx2, by2];
									tile.IsHalfBlock = false;
									tile = Main.tile[bx2, by2];
									tile.TileType = num8;
									tile = Main.tile[bx2, by2];
									tile.TileFrameX = 0;
									tile = Main.tile[bx2, by2];
									tile.TileFrameY = 0;
								}
							}
						}
					}
				}
				tile = Main.tile[x, num];
				if (tile.TileType == TileID.PalmTree)
				{
					tile = Main.tile[x, num];
					if (tile.LiquidAmount > 0)
					{
						WorldGenHelper.KillTile(ctx, x, num);
					}
				}
				bool[] wallDungeon = Main.wallDungeon;
				tile = Main.tile[x, num];
				if (wallDungeon[tile.WallType])
				{
					tile = Main.tile[x, num];
					tile.LiquidType = LiquidID.Water;
					tile = Main.tile[x, num];
					if (tile.HasTile)
					{
						tile = Main.tile[x, num];
						if (tile.TileType == TileID.Obsidian)
						{
							WorldGenHelper.KillTile(ctx, x, num);
							tile = Main.tile[x, num];
							tile.LiquidType = LiquidID.Water;
							tile = Main.tile[x, num];
							tile.LiquidAmount = byte.MaxValue;
						}
					}
				}
				tile = Main.tile[x, num];
				if (tile.HasTile)
				{
					tile = Main.tile[x, num];
					if (tile.TileType == TileID.MinecartTrack)
					{
						int num9 = 15;
						int num10 = 1;
						int num11 = num;
						while (num - num11 < num9)
						{
							tile = Main.tile[x, num11];
							tile.LiquidAmount = 0;
							num11--;
						}
						for (num11 = num; num11 - num < num10; num11++)
						{
							tile = Main.tile[x, num11];
							tile.LiquidAmount = 0;
						}
					}
				}
				tile = Main.tile[x, num];
				if (tile.HasTile)
				{
					tile = Main.tile[x, num];
					if (tile.TileType == TileID.GoldCoinPile)
					{
						tile = Main.tile[x, num + 1];
						if (!tile.HasTile)
						{
							tile = Main.tile[x, num + 1];
							tile.ClearEverything();
							tile = Main.tile[x, num + 1];
							tile.HasTile = true;
							tile = Main.tile[x, num + 1];
							tile.TileType = TileID.GoldCoinPile;
						}
					}
				}
				// 无限世界：beachDistance 检查改用 globalX，无限世界无右边界
				if (globalX > beachDistance && (double)num < Main.worldSurface)
				{
					tile = Main.tile[x, num];
					if (tile.LiquidAmount > 0)
					{
						tile = Main.tile[x, num];
						if (tile.LiquidAmount < byte.MaxValue)
						{
							tile = Main.tile[x - 1, num];
							if (tile.LiquidAmount < byte.MaxValue)
							{
								tile = Main.tile[x + 1, num];
								if (tile.LiquidAmount < byte.MaxValue)
								{
									tile = Main.tile[x, num + 1];
									if (tile.LiquidAmount < byte.MaxValue)
									{
										bool[] clouds = TileID.Sets.Clouds;
										tile = Main.tile[x - 1, num];
										if (!clouds[tile.TileType])
										{
											bool[] clouds2 = TileID.Sets.Clouds;
											tile = Main.tile[x + 1, num];
											if (!clouds2[tile.TileType])
											{
												bool[] clouds3 = TileID.Sets.Clouds;
												tile = Main.tile[x, num + 1];
												if (!clouds3[tile.TileType])
												{
													tile = Main.tile[x, num];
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
				num++;
				continue;
				IL_06be:
				tile = Main.tile[x, num];
				if (tile.WallType != WallID.Sandstone)
				{
					tile = Main.tile[x, num];
					if (tile.WallType != WallID.HardenedSand)
					{
						goto IL_0753;
					}
				}
				tile = Main.tile[x, num];
				if (tile.LiquidAmount > 0 && !remixWorldGen)
				{
					tile = Main.tile[x, num];
					tile.LiquidAmount = byte.MaxValue;
					tile = Main.tile[x, num];
					tile.LiquidType = LiquidID.Lava;
				}
				goto IL_0753;
			}
		}
		// 无限世界：DirtiestBlock 放置改为基于 chunk 的确定性采样
		int num12 = 0;
		int num13 = 3;
		num13 = GetWorldSize() switch
		{
			1 => 6, 
			2 => 9, 
			_ => 3, 
		};
		if (tenthAnniversaryWorldGen)
		{
			num13 *= 5;
		}
		int num14 = 50;
		int minValue2 = num14;
		int maxValue2 = Main.maxTilesY - 200;
		int num15 = 3000;
		while (num12 < num13)
		{
			num15--;
			if (num15 <= 0)
			{
				break;
			}
			int x3 = ctx.HashRange(num12, 4310, 0, Main.maxTilesX);
			int y3 = ctx.HashRange(num12, 4311, minValue2, maxValue2);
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
					num12++;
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
			WorldGenHelper.FinishNotTheBees();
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
			// 正方向：从 X=0 向右扫描
			long bestSegment = -1;
			long bestStart = 0;
			foreach (var kvp in _segmentStartCache)
			{
				if (kvp.Key >= 0 && kvp.Value <= globalX && kvp.Value > bestStart)
				{
					bestStart = kvp.Value;
					bestSegment = kvp.Key;
				}
			}

			long x = bestStart;
			long segmentIdx = bestSegment >= 0 ? bestSegment + 1 : 0;

			while (x <= globalX)
			{
				int length = GetSegmentLength(segmentIdx);
				_segmentStartCache[segmentIdx] = x;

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
			// 负方向：从 X=-1 向左扫描
			// 负方向段索引用 -1, -2, -3... 表示
			foreach (var kvp in _segmentStartCache)
			{
				if (kvp.Key < 0)
				{
					long segEnd = kvp.Value + GetSegmentLength(kvp.Key);
					if (kvp.Value <= globalX && segEnd > globalX)
					{
						return kvp.Key;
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

	/// <summary>确定性哈希，返回 [min, max) 范围的整数。</summary>
	internal int HashRange(long value, int salt, int min, int max)
	{
		return min + Hash(value, salt) % (max - min);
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
	/// </summary>
	internal double GetWorldSurface(long globalX)
	{
		if (_worldSurfaceCache.TryGetValue(globalX, out double cached))
			return cached;

		// 原版 TerrainPass 初始化：
		// num3 = (double)Main.maxTilesY * 0.3;
		// num3 *= (double)GenBase._random.Next(90, 110) * 0.005;
		double worldSurface = _worldSurfaceBase;

		// 从 X=0 逐步累积偏移到 globalX
		// 使用段（segment）来复用特征类型
		long segIdx = GetSegmentIndex(globalX);
		long segStart = GetSegmentStartX(segIdx);

		// 计算段起始处的 worldSurface
		if (segStart > 0 && _worldSurfaceCache.TryGetValue(segStart, out double segStartSurface))
		{
			worldSurface = segStartSurface;
		}
		else
		{
			// 需要从更早的缓存点或 X=0 开始累积
			worldSurface = ComputeWorldSurfaceUpTo(globalX);
			_worldSurfaceCache[globalX] = worldSurface;
			return worldSurface;
		}

		// 从段起始到 globalX 逐步累积偏移
		GetTerrainFeature(segIdx, out TerrainFeatureType featureType, out _);
		for (long x = segStart; x <= globalX; x++)
		{
			worldSurface += GenerateWorldSurfaceOffset(x, featureType);

			// 原版边界限制
			double num9 = (double)_maxTilesY * 0.23;
			double num10 = (double)_maxTilesY * 0.17;
			double num11 = (double)_maxTilesY * 0.26;

			// 海滩区域限制（无限世界中无固定海滩边界，跳过海滩限制）

			if (worldSurface < (double)_maxTilesY * num10)
			{
				worldSurface = (double)_maxTilesY * num10;
			}
			else if (worldSurface > (double)_maxTilesY * num11)
			{
				worldSurface = (double)_maxTilesY * num11;
			}

			_worldSurfaceCache[x] = worldSurface;
		}

		return worldSurface;
	}

	/// <summary>
	/// 从 X=0 逐步计算到指定 X 的 worldSurface。
	/// </summary>
	private double ComputeWorldSurfaceUpTo(long targetX)
	{
		// 找到最近的缓存点
		long startX = 0;
		double surface = _worldSurfaceBase;

		// 查找最近的已缓存位置
		long bestCached = -1;
		foreach (var kvp in _worldSurfaceCache)
		{
			if (kvp.Key <= targetX && kvp.Key > bestCached)
			{
				bestCached = kvp.Key;
			}
		}

		if (bestCached >= 0)
		{
			startX = bestCached + 1;
			surface = _worldSurfaceCache[bestCached];
		}

		for (long x = startX; x <= targetX; x++)
		{
			long segIdx = GetSegmentIndex(x);
			GetTerrainFeature(segIdx, out TerrainFeatureType featureType, out _);
			surface += GenerateWorldSurfaceOffset(x, featureType);

			double num10 = (double)_maxTilesY * 0.17;
			double num11 = (double)_maxTilesY * 0.26;
			if (surface < (double)_maxTilesY * num10)
				surface = (double)_maxTilesY * num10;
			else if (surface > (double)_maxTilesY * num11)
				surface = (double)_maxTilesY * num11;

			_worldSurfaceCache[x] = surface;
		}

		return surface;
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

	/// <summary>
	/// 获取指定全局 X 坐标的群系类型。
	/// 使用确定性哈希分配群系区域。
	/// </summary>
	internal BiomeType GetBiome(long globalX)
	{
		// 群系区域划分：使用段索引来分配群系
		// 每个群系区域跨越多个段
		long regionIdx = GetBiomeRegionIndex(globalX);
		return (BiomeType)HashRange(regionIdx, 500, 0, (int)BiomeType.Marble + 1);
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

			if (globalY < (int)worldSurface)
			{
				tile.HasTile = false;
				tile.TileFrameX = -1;
				tile.TileFrameY = -1;
			}
			else if (globalY < (int)rockLayer)
			{
				tile.HasTile = true;
				tile.TileType = TileID.Dirt;
				tile.TileFrameX = -1;
				tile.TileFrameY = -1;
			}
			else
			{
				tile.HasTile = true;
				tile.TileType = TileID.Stone;
				tile.TileFrameX = -1;
				tile.TileFrameY = -1;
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
		double num = strength;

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
			int radius = (int)(num / 2.0);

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
			num += HashRange((long)startX * 100 + i, 702, -1, 2);
			if (num < 1.0) num = 1.0;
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