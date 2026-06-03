using System;
using System.Collections.Generic;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

/// <summary>
/// 确定性地形生成器。移植原版 TerrainPass 的地表高度生成逻辑，
/// 使用确定性哈希替代序列随机，保证相同坐标始终产生相同结果。
/// <para/>
/// 生成步骤通过 <see cref="ChunkGenPass"/> 列表管理，与原版 GenPass 体系类似。
/// 其他模组可通过 <c>ModifyChunkGenTasks</c> 钩子插入自定义生成步骤。
/// </summary>
public sealed class DeterministicTerrainGenerator : IChunkGenerator
{
	// --- 原版 TerrainFeatureType 枚举 ---
	private enum TerrainFeatureType
	{
		Plateau,
		Hill,
		Dale,
		Mountain,
		Valley
	}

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

	// --- 图格类型常量 ---
	private const ushort TileDirt = 0;
	private const ushort TileStone = 1;
	private const ushort TileGrass = 2;
	private const ushort TileClay = 40;
	private const ushort TileSand = 53;
	private const ushort TileMud = 59;
	private const ushort TileJungleGrass = 60;
	private const ushort TileSilt = 123;
	private const ushort TileSlush = 224;   // 原版 TileID.Slush=224
	private const ushort TileSnowBlock = 147;
	private const ushort TileIceBlock = 161;
	private const ushort TileHardenedSand = 397;
	private const ushort TileCorruptGrass = 23;
	private const ushort TileDemonite = 22;
	private const ushort TileCrimtane = 204;
	private const ushort TileCopper = 7;
	private const ushort TileIron = 6;
	private const ushort TileSilver = 9;
	private const ushort TileGold = 8;
	private const ushort TileTin = 166;
	private const ushort TileLead = 167;
	private const ushort TileTungsten = 168;
	private const ushort TilePlatinum = 169;
	private const ushort TileCobalt = 107;
	private const ushort TileMythril = 108;
	private const ushort TileAdamantite = 111;
	private const ushort TilePalladium = 221;
	private const ushort TileOrichalcum = 222;
	private const ushort TileTitanium = 223;
	private const ushort TileChlorophyte = 211;
	private const ushort TileCorruptHardenedSand = 398;
	private const ushort TileCrimsonHardenedSand = 399;
	private const ushort TileEbonstone = 25;            // 原版 TileID.Ebonstone=25
	private const ushort TileCrimstone = 203;           // 原版 TileID.Crimstone=203
	private const ushort TileEbonsand = 112;            // 原版 TileID.Ebonsand=112
	private const ushort TileCrimsand = 234;            // 原版 TileID.Crimsand=234
	private const ushort TileCorruptIce = 163;          // 原版 TileID.CorruptIce=163
	private const ushort TileCrimsonIce = 200;          // 原版 TileID.CrimsonIce=200
	private const ushort TileSandstone = 396;           // 原版 TileID.Sandstone=396
	private const ushort TileCorruptSandstone = 400;    // 原版 TileID.CorruptSandstone=400
	private const ushort TileCrimsonSandstone = 401;    // 原版 TileID.CrimsonSandstone=401
	private const ushort TileCrimsonGrass = 199;        // 原版 TileID.CrimsonGrass=199
	private const ushort TileCorruptJungleGrass = 661;  // 原版 TileID.CorruptJungleGrass=661
	private const ushort TileCrimsonJungleGrass = 662;  // 原版 TileID.CrimsonJungleGrass=662
	private const ushort TileGraniteBlock = 368;        // 原版 TileID.Granite=368
	private const ushort TileMarbleBlock = 367;         // 原版 TileID.Marble=367
	private const ushort TileHive = 255;                // 原版 TileID.Hive=255
	private const ushort TileRichMahogany = 623;        // 原版 TileID.RichMahogany=623

	// --- 装饰图格类型常量 ---
	private const ushort TileWeed = 3;           // 杂草
	private const ushort TileCorruptWeed = 24;    // 腐化杂草
	private const ushort TileCrimsonWeed = 201;   // 猩红杂草
	private const ushort TileJunglePlants = 61;   // 丛林植物（原版 TileID.JunglePlants=61）
	private const ushort TileMushroom = 3;         // 地表蘑菇（原版 Plants=3，与杂草同类型，不同 frameX）
	private const ushort TileGlowingMushroom = 71; // 发光蘑菇
	private const ushort TileVine = 52;           // 藤蔓
	private const ushort TileJungleVine = 62;     // 丛林藤蔓
	private const ushort TileFlower = 3;          // 花（与杂草同类型，不同 frameX）
	private const ushort TileMushroomGrass = 70;  // 蘑菇草地
	private const ushort TileMushroomVine = 528;  // 蘑菇藤蔓
	private const ushort TileCorruptVine = 636;   // 腐化藤蔓

	// --- 宝石类型常量（原版 TileID: Amethyst=67, Topaz=66, Sapphire=63, Emerald=65, Ruby=64, Diamond=68）---
	private const ushort TileAmethyst = 67;
	private const ushort TileTopaz = 66;
	private const ushort TileSapphire = 63;
	private const ushort TileEmerald = 65;
	private const ushort TileRuby = 64;
	private const ushort TileDiamond = 68;

	// --- 苔藓类型常量（原版 TileID: GreenMoss=179, BrownMoss=180, RedMoss=181, BlueMoss=182, PurpleMoss=183, LavaMoss=381）---
	private const ushort TileMossGreen = 179;
	private const ushort TileMossBrown = 180;
	private const ushort TileMossRed = 181;
	private const ushort TileMossBlue = 182;
	private const ushort TileMossPurple = 183;
	private const ushort TileMossLava = 381;

	// --- 地狱图格类型常量（原版 TileID: Obsidian=56, Ash=57, Hellstone=58）---
	private const ushort TileAsh = 57;
	private const ushort TileHellstone = 58;
	private const ushort TileObsidian = 56;

	// --- 地下装饰图格类型常量 ---
	private const ushort TileWeb = 51;           // 蛛网
	private const ushort TilePot = 28;           // 陶罐
	private const ushort TileStatue = 105;       // 石像（通用类型，style 区分具体石像）

	// --- 树木图格类型常量 ---
	private const ushort TileTree = 5;           // 树干（所有树种共用，frameX/frameY 区分样式）
	private const ushort TileCactus = 80;        // 仙人掌
	private const ushort TilePalmTree = 323;     // 棕榈树

	// --- 墙壁类型常量（原版 WallID: DirtUnsafe=2, CaveUnsafe=54, SnowWallUnsafe=40, MudUnsafe=15, JungleUnsafe=64, IceUnsafe=71, CorruptGrassUnsafe=69, CrimsonGrassUnsafe=81, HellstoneBrickUnsafe=13）---
	private const ushort WallDirtUnsafe = 2;
	private const ushort WallCaveUnsafe = 54;
	private const ushort WallSnowWallUnsafe = 40;
	private const ushort WallMudUnsafe = 15;
	private const ushort WallJungleUnsafe = 64;
	private const ushort WallIceUnsafe = 71;
	private const ushort WallCorruptGrassUnsafe = 69;
	private const ushort WallCrimsonGrassUnsafe = 81;
	private const ushort WallHellUnsafe = 13;
	private const ushort WallSandstone = 187;                    // 原版 WallID.Sandstone=187
	private const ushort WallHardenedSand = 216;                 // 原版 WallID.HardenedSand=216
	private const ushort WallCorruptSandstone = 220;             // 原版 WallID.CorruptSandstone=220
	private const ushort WallCrimsonSandstone = 221;             // 原版 WallID.CrimsonSandstone=221
	private const ushort WallCorruptHardenedSand = 217;          // 原版 WallID.CorruptHardenedSand=217
	private const ushort WallCrimsonHardenedSand = 218;          // 原版 WallID.CrimsonHardenedSand=218
	private const ushort WallGraniteUnsafe = 180;                // 原版 WallID.GraniteUnsafe=180
	private const ushort WallMarbleUnsafe = 178;                 // 原版 WallID.MarbleUnsafe=178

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

	public ChunkData Generate(ChunkCoord coord, ChunkGeometry geometry)
	{
		ChunkData chunk = new(coord, geometry.Width, geometry.Height)
		{
			Generated = true
		};

		ChunkGenContext context = new(this, chunk, coord, geometry);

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
	// Pass 包装方法：对齐原版 1.4.4.9 WorldGen.AddGenPasses 中的每个 pass
	// 原版合并的就合并，原版分离的就分离
	// ============================================================

	private void PassReset(ChunkGenContext ctx) { /* 原版 Reset：初始化全局状态，chunk 生成无需 */ }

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

	private void PassDunes(ChunkGenContext ctx) { /* TODO: 移植原版 Dunes pass */ }
	private void PassOceanSand(ChunkGenContext ctx)
		=> ApplyBeach(ctx.Chunk, ctx.Coord, ctx.Geometry);

	private void PassSurfaceCaves(ChunkGenContext ctx)
		=> GenerateSurfaceCaves(ctx.Chunk, ctx.Coord, ctx.Geometry);

	private void PassWavyCaves(ChunkGenContext ctx) { /* TODO: 移植原版 Wavy Caves pass */ }

	private void PassGenerateIceBiome(ChunkGenContext ctx)
		=> ApplyIceBiome(ctx.Chunk, ctx.Coord, ctx.Geometry);

	private void PassGrass(ChunkGenContext ctx)
		=> ApplyGrass(ctx.Chunk, ctx.Coord, ctx.Geometry);

	private void PassJungle(ChunkGenContext ctx)
		=> ApplyJungle(ctx.Chunk, ctx.Coord, ctx.Geometry);

	private void PassMudCavesToGrass(ChunkGenContext ctx)
		=> ApplyMudCavesToGrass(ctx.Chunk, ctx.Coord, ctx.Geometry);

	private void PassFullDesert(ChunkGenContext ctx)
		=> ApplyFullDesert(ctx.Chunk, ctx.Coord, ctx.Geometry);

	private void PassFloatingIslands(ChunkGenContext ctx) { /* TODO: 移植原版 Floating Islands pass */ }

	private void PassMushroomPatches(ChunkGenContext ctx)
		=> ApplyMushroomPatches(ctx.Chunk, ctx.Coord, ctx.Geometry);

	private void PassMarble(ChunkGenContext ctx)
		=> ApplyMarble(ctx.Chunk, ctx.Coord, ctx.Geometry);

	private void PassGranite(ChunkGenContext ctx)
		=> ApplyGranite(ctx.Chunk, ctx.Coord, ctx.Geometry);

	private void PassDirtToMud(ChunkGenContext ctx)
		=> ApplyDirtToMud(ctx.Chunk, ctx.Coord, ctx.Geometry);

	private void PassSilt(ChunkGenContext ctx)
		=> GenerateSilt(ctx.Chunk, ctx.Coord, ctx.Geometry);

	private void PassShinies(ChunkGenContext ctx)
		=> GenerateOres(ctx.Chunk, ctx.Coord, ctx.Geometry);

	private void PassWebs(ChunkGenContext ctx)
		=> GenerateWebs(ctx.Chunk, ctx.Coord, ctx.Geometry);

	private void PassUnderworld(ChunkGenContext ctx)
		=> GenerateUnderworld(ctx.Chunk, ctx.Coord, ctx.Geometry);

	private void PassCorruption(ChunkGenContext ctx)
		=> ApplyCorruption(ctx.Chunk, ctx.Coord, ctx.Geometry);

	private void PassLakes(ChunkGenContext ctx)
		=> GenerateLiquids(ctx.Chunk, ctx.Coord, ctx.Geometry);

	private void PassDungeon(ChunkGenContext ctx) { /* TODO: 移植原版 Dungeon pass */ }

	private void PassSlush(ChunkGenContext ctx)
		=> GenerateSlush(ctx.Chunk, ctx.Coord, ctx.Geometry);

	private void PassMountainCaves(ChunkGenContext ctx) { /* TODO: 移植原版 Mountain Caves pass */ }
	private void PassBeaches(ChunkGenContext ctx) { /* TODO: 移植原版 Beaches pass */ }

	private void PassGems(ChunkGenContext ctx)
		=> GenerateGems(ctx.Chunk, ctx.Coord, ctx.Geometry);

	private void PassGravitatingSand(ChunkGenContext ctx) { /* TODO: 移植原版 Gravitating Sand pass */ }
	private void PassCreateOceanCaves(ChunkGenContext ctx) { /* TODO: 移植原版 Create Ocean Caves pass */ }
	private void PassShimmer(ChunkGenContext ctx) { /* TODO: 移植原版 Shimmer pass */ }

	private void PassCleanUpDirt(ChunkGenContext ctx) { /* TODO: 移植原版 Clean Up Dirt pass */ }

	private void PassPyramids(ChunkGenContext ctx) { /* TODO: 移植原版 Pyramids pass */ }
	private void PassDirtRockWallRunner(ChunkGenContext ctx) { /* TODO: 移植原版 Dirt Rock Wall Runner pass */ }
	private void PassLivingTrees(ChunkGenContext ctx) { /* TODO: 移植原版 Living Trees pass */ }
	private void PassWoodTreeWalls(ChunkGenContext ctx) { /* TODO: 移植原版 Wood Tree Walls pass */ }
	private void PassAltars(ChunkGenContext ctx) { /* TODO: 移植原版 Altars pass */ }
	private void PassWetJungle(ChunkGenContext ctx) { /* TODO: 移植原版 Wet Jungle pass */ }
	private void PassJungleTemple(ChunkGenContext ctx) { /* TODO: 移植原版 Jungle Temple pass */ }
	private void PassHives(ChunkGenContext ctx) { /* TODO: 移植原版 Hives pass */ }
	private void PassJungleChests(ChunkGenContext ctx) { /* TODO: 移植原版 Jungle Chests pass */ }
	private void PassSettleLiquids(ChunkGenContext ctx) { /* TODO: 移植原版 Settle Liquids pass */ }
	private void PassRemoveWaterFromSand(ChunkGenContext ctx) { /* TODO: 移植原版 Remove Water From Sand pass */ }
	private void PassOasis(ChunkGenContext ctx) { /* TODO: 移植原版 Oasis pass */ }
	private void PassShellPiles(ChunkGenContext ctx) { /* TODO: 移植原版 Shell Piles pass */ }

	private void PassSmoothWorld(ChunkGenContext ctx) { /* TODO: 移植原版 Smooth World pass */ }

	private void PassWaterfalls(ChunkGenContext ctx) { /* TODO: 移植原版 Waterfalls pass */ }
	private void PassIce(ChunkGenContext ctx) { /* TODO: 移植原版 Ice pass */ }
	private void PassWallVariety(ChunkGenContext ctx) { /* TODO: 移植原版 Wall Variety pass */ }
	private void PassLifeCrystals(ChunkGenContext ctx) { /* TODO: 移植原版 Life Crystals pass */ }

	private void PassStatues(ChunkGenContext ctx)
		=> GenerateStatues(ctx.Chunk, ctx.Coord, ctx.Geometry);

	private void PassBuriedChests(ChunkGenContext ctx) { /* TODO: 移植原版 Buried Chests pass */ }
	private void PassSurfaceChests(ChunkGenContext ctx) { /* TODO: 移植原版 Surface Chests pass */ }
	private void PassJungleChestsPlacement(ChunkGenContext ctx) { /* TODO: 移植原版 Jungle Chests Placement pass */ }
	private void PassWaterChests(ChunkGenContext ctx) { /* TODO: 移植原版 Water Chests pass */ }
	private void PassSpiderCaves(ChunkGenContext ctx) { /* TODO: 移植原版 Spider Caves pass */ }
	private void PassGemCaves(ChunkGenContext ctx) { /* TODO: 移植原版 Gem Caves pass */ }

	private void PassMoss(ChunkGenContext ctx)
		=> GenerateMoss(ctx.Chunk, ctx.Coord, ctx.Geometry);

	private void PassTemple(ChunkGenContext ctx) { /* TODO: 移植原版 Temple pass */ }
	private void PassCaveWalls(ChunkGenContext ctx) { /* TODO: 移植原版 Cave Walls pass */ }

	private void PassJungleTrees(ChunkGenContext ctx)
		=> GenerateJungleTrees(ctx.Chunk, ctx.Coord, ctx.Geometry);

	private void PassFloatingIslandHouses(ChunkGenContext ctx) { /* TODO: 移植原版 Floating Island Houses pass */ }
	private void PassQuickCleanup(ChunkGenContext ctx) { /* TODO: 移植原版 Quick Cleanup pass */ }

	private void PassPots(ChunkGenContext ctx)
		=> GeneratePots(ctx.Chunk, ctx.Coord, ctx.Geometry);

	private void PassHellforge(ChunkGenContext ctx) { /* TODO: 移植原版 Hellforge pass */ }

	private void PassSpreadingGrass(ChunkGenContext ctx)
		=> GenerateSpreadingGrass(ctx.Chunk, ctx.Coord, ctx.Geometry);

	private void PassSurfaceOreAndStone(ChunkGenContext ctx) { /* TODO: 移植原版 Surface Ore and Stone pass */ }
	private void PassPlaceFallenLog(ChunkGenContext ctx) { /* TODO: 移植原版 Place Fallen Log pass */ }
	private void PassTraps(ChunkGenContext ctx) { /* TODO: 移植原版 Traps pass */ }
	private void PassPiles(ChunkGenContext ctx) { /* TODO: 移植原版 Piles pass */ }
	private void PassSpawnPoint(ChunkGenContext ctx) { /* TODO: 移植原版 Spawn Point pass */ }
	private void PassGrassWall(ChunkGenContext ctx) { /* TODO: 移植原版 Grass Wall pass */ }
	private void PassGuide(ChunkGenContext ctx) { /* TODO: 移植原版 Guide pass */ }
	private void PassSunflowers(ChunkGenContext ctx) { /* TODO: 移植原版 Sunflowers pass */ }

	private void PassPlantingTrees(ChunkGenContext ctx)
		=> GenerateTrees(ctx.Chunk, ctx.Coord, ctx.Geometry);

	private void PassHerbs(ChunkGenContext ctx) { /* TODO: 移植原版 Herbs pass */ }
	private void PassDyePlants(ChunkGenContext ctx) { /* TODO: 移植原版 Dye Plants pass */ }
	private void PassWebsAndHoney(ChunkGenContext ctx) { /* TODO: 移植原版 Webs And Honey pass */ }

	private void PassWeeds(ChunkGenContext ctx)
		=> GenerateWeeds(ctx.Chunk, ctx.Coord, ctx.Geometry);

	private void PassGlowingMushroomsAndJunglePlants(ChunkGenContext ctx)
		=> GenerateGlowingMushroomsAndJunglePlants(ctx.Chunk, ctx.Coord, ctx.Geometry);

	private void PassJunglePlants(ChunkGenContext ctx) { /* TODO: 移植原版 Jungle Plants pass */ }

	private void PassVines(ChunkGenContext ctx)
		=> GenerateVines(ctx.Chunk, ctx.Coord, ctx.Geometry);

	private void PassFlowers(ChunkGenContext ctx)
		=> GenerateFlowers(ctx.Chunk, ctx.Coord, ctx.Geometry);

	private void PassMushrooms(ChunkGenContext ctx)
		=> GenerateMushrooms(ctx.Chunk, ctx.Coord, ctx.Geometry);

	private void PassGemsInIceBiome(ChunkGenContext ctx) { /* TODO: 移植原版 Gems In Ice Biome pass */ }

	private void PassRandomGems(ChunkGenContext ctx) { /* TODO: 移植原版 Random Gems pass */ }

	private void PassMossGrass(ChunkGenContext ctx) { /* TODO: 移植原版 Moss Grass pass */ }

	private void PassMudsWallsInJungle(ChunkGenContext ctx) { /* TODO: 移植原版 Muds Walls In Jungle pass */ }
	private void PassLarva(ChunkGenContext ctx) { /* TODO: 移植原版 Larva pass */ }
	private void PassSettleLiquidsAgain(ChunkGenContext ctx) { /* TODO: 移植原版 Settle Liquids Again pass */ }

	private void PassCactusPalmTreesAndCoral(ChunkGenContext ctx)
		=> GenerateCactusAndCoral(ctx.Chunk, ctx.Coord, ctx.Geometry);

	private void PassTileCleanup(ChunkGenContext ctx) { /* TODO: 移植原版 Tile Cleanup pass */ }

	private void PassLihzahrdAltars(ChunkGenContext ctx) { /* TODO: 移植原版 Lihzahrd Altars pass */ }
	private void PassMicroBiomes(ChunkGenContext ctx) { /* TODO: 移植原版 Micro Biomes pass */ }
	private void PassWaterPlants(ChunkGenContext ctx) { /* TODO: 移植原版 Water Plants pass */ }
	private void PassStalac(ChunkGenContext ctx) { /* TODO: 移植原版 Stalac pass */ }
	private void PassRemoveBrokenTraps(ChunkGenContext ctx) { /* TODO: 移植原版 Remove Broken Traps pass */ }

	private void PassFinalCleanup(ChunkGenContext ctx) { /* TODO: 移植原版 Final Cleanup pass */ }

	// ============================================================
	// 地表高度计算（移植自原版 TerrainPass.ApplyPass）
	// ============================================================

	/// <summary>
	/// 获取指定全局 X 坐标的地表高度（worldSurface）。
	/// 移植自原版 TerrainPass 的逐列高度计算逻辑，
	/// 用确定性哈希替代 GenBase._random 的序列随机。
	/// </summary>
	internal double GetWorldSurface(long globalX)
	{
		// 原版逻辑：每列根据 TerrainFeatureType 产生偏移量，
		// 偏移量累积形成地表起伏。我们用分段哈希模拟此过程。

		// 1. 确定该 X 坐标所属的地形特征段
		long segmentIndex = GetSegmentIndex(globalX);
		TerrainFeatureType featureType = GetFeatureType(segmentIndex);
		long segmentStart = GetSegmentStartX(segmentIndex);
		int posInSegment = (int)(globalX - segmentStart);

		// 2. 计算该列的地表偏移量（同原版 GenerateWorldSurfaceOffset）
		double offset = GenerateWorldSurfaceOffset(featureType, globalX);

		// 3. 从基础高度开始，加上偏移量
		double surface = _worldSurfaceBase;

		// 4. 应用地形特征的趋势
		surface += ApplyFeatureTrend(featureType, posInSegment, GetSegmentLength(segmentIndex));

		// 5. 添加高频细节
		surface += offset;

		// 6. 限制地表高度范围（同原版 0.17~0.26 * maxTilesY）
		double minY = _maxTilesY * 0.17;
		double maxY = _maxTilesY * 0.26;
		return Math.Clamp(surface, minY, maxY);
	}

	/// <summary>
	/// 获取指定全局 X 坐标的岩石层高度（rockLayer）。
	/// 移植自原版 TerrainPass 中岩石层跟随地表的逻辑。
	/// </summary>
	internal double GetRockLayer(long globalX)
	{
		double surface = GetWorldSurface(globalX);
		// 原版：岩石层 = 地表 + 随机偏移，且在 surface + 0.06*maxY ~ surface + 0.35*maxY 之间
		double offset = HashRange(globalX, 31, -2, 3) * 0.5;
		double rockLayer = surface + _maxTilesY * 0.2 + offset;
		double minRock = surface + _maxTilesY * 0.06;
		double maxRock = surface + _maxTilesY * 0.35;
		return Math.Clamp(rockLayer, minRock, maxRock);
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

	private TerrainFeatureType GetFeatureType(long segmentIndex)
	{
		return (TerrainFeatureType)(Hash(segmentIndex, 100) % 5);
	}

	private int GetSegmentLength(long segmentIndex)
	{
		TerrainFeatureType type = GetFeatureType(segmentIndex);
		int baseLength = HashRange(segmentIndex, 101, 5, 40);
		if (type == TerrainFeatureType.Plateau)
		{
			baseLength = (int)(baseLength * HashRange(segmentIndex, 102, 5, 30) * 0.2);
			baseLength = Math.Max(5, baseLength);
		}
		return baseLength;
	}

	/// <summary>
	/// 移植自原版 GenerateWorldSurfaceOffset。
	/// 根据地形特征类型生成地表偏移量，用确定性哈希替代 while+random 循环。
	/// </summary>
	private double GenerateWorldSurfaceOffset(TerrainFeatureType featureType, long globalX)
	{
		// 原版用 while(random.Next(N) == 0) 循环累加偏移，
		// 等价于几何分布。我们用哈希直接采样几何分布。
		double offset = 0;
		switch (featureType)
		{
			case TerrainFeatureType.Plateau:
				// 原版：while(random.Next(7) == 0) offset += random.Next(-1, 2)
				offset += SampleGeometricSum(globalX, 200, 7, -1, 2);
				break;
			case TerrainFeatureType.Hill:
				// 原版：while(random.Next(4) == 0) offset -= 1; while(random.Next(10) == 0) offset += 1
				offset -= SampleGeometricCount(globalX, 201, 4);
				offset += SampleGeometricCount(globalX, 202, 10);
				break;
			case TerrainFeatureType.Dale:
				// 原版：while(random.Next(4) == 0) offset += 1; while(random.Next(10) == 0) offset -= 1
				offset += SampleGeometricCount(globalX, 203, 4);
				offset -= SampleGeometricCount(globalX, 204, 10);
				break;
			case TerrainFeatureType.Mountain:
				// 原版：while(random.Next(2) == 0) offset -= 1; while(random.Next(6) == 0) offset += 1
				offset -= SampleGeometricCount(globalX, 205, 2);
				offset += SampleGeometricCount(globalX, 206, 6);
				break;
			case TerrainFeatureType.Valley:
				// 原版：while(random.Next(2) == 0) offset += 1; while(random.Next(5) == 0) offset -= 1
				offset += SampleGeometricCount(globalX, 207, 2);
				offset -= SampleGeometricCount(globalX, 208, 5);
				break;
		}
		return offset;
	}

	/// <summary>
	/// 应用地形特征的趋势偏移。
	/// 原版中 Hill/Mountain 使地表逐渐升高，Dale/Valley 使地表逐渐降低。
	/// 这里用正弦曲线模拟趋势，使地形特征在视觉上与原版一致。
	/// </summary>
	private double ApplyFeatureTrend(TerrainFeatureType featureType, int posInSegment, int segmentLength)
	{
		double t = segmentLength > 0 ? (double)posInSegment / segmentLength : 0;
		double amplitude = featureType switch
		{
			TerrainFeatureType.Mountain => -15.0, // 山脉：地表升高（Y 减小）
			TerrainFeatureType.Valley => 15.0,    // 深谷：地表降低（Y 增大）
			TerrainFeatureType.Hill => -8.0,      // 山丘：轻微升高
			TerrainFeatureType.Dale => 8.0,       // 谷地：轻微降低
			_ => 0.0                               // 高原：无趋势
		};
		// 用正弦曲线使趋势在段中达到峰值，段两端平缓过渡
		return amplitude * Math.Sin(t * Math.PI);
	}

	/// <summary>
	/// 移植自原版 TerrainPass.FillColumn。
	/// 地表以上为空气，地表到岩石层为泥土，岩石层以下为石头。
	/// 地表第一格为草地，地下填充墙壁。
	/// </summary>
	private static void FillColumn(ChunkData chunk, int localX, int chunkStartY, int chunkHeight,
		long globalX, double worldSurface, double rockLayer)
	{
		for (int y = 0; y < chunkHeight; y++)
		{
			int globalY = chunkStartY + y;

			if (globalY < (int)worldSurface)
			{
				// 空气
				continue;
			}

			bool isStone = globalY >= (int)rockLayer;
			bool isSurface = globalY == (int)worldSurface;

			TileSnapshot tile = new()
			{
				HasTile = true,
				TileType = isSurface ? TileGrass : isStone ? TileStone : TileDirt,
				FrameX = -1,
				FrameY = -1
			};

			// 地下填充墙壁（同原版 Dirt Wall Backgrounds pass）
			if (globalY > (int)worldSurface)
			{
				tile.WallType = isStone ? WallCaveUnsafe : WallDirtUnsafe;
			}

			chunk.SetTileWithoutDirty(localX, y, tile);
		}
	}

	// ============================================================
	// 群系应用（移植自原版 Generate Ice Biome / Jungle / Full Desert）
	// ============================================================

	/// <summary>
	/// 遍历 chunk 中地表以下的所有图格，对匹配群系的图格调用转换回调。
	/// 此方法供各群系 pass 共用，避免重复遍历逻辑。
	/// </summary>
	private void ForEachBiomeTile(ChunkData chunk, ChunkCoord coord, ChunkGeometry geometry,
		BiomeType targetBiome, Action<TileSnapshot, int, int, int, double> transformAction)
	{
		int chunkStartY = geometry.GetChunkStartY(coord);
		long chunkStartX = geometry.GetChunkStartX(coord);

		for (int x = 0; x < geometry.Width; x++)
		{
			long globalX = chunkStartX + x;
			BiomeType biome = GetBiome(globalX);

			if (biome != targetBiome)
			{
				continue;
			}

			double worldSurface = GetWorldSurface(globalX);
			double rockLayer = GetRockLayer(globalX);
			double transitionFactor = GetBiomeTransitionFactor(globalX);

			for (int y = 0; y < geometry.Height; y++)
			{
				int globalY = chunkStartY + y;
				if (globalY < (int)worldSurface)
				{
					continue;
				}

				TileSnapshot tile = chunk[x, y];
				if (!tile.HasTile)
				{
					continue;
				}

				transformAction(tile, globalY, (int)worldSurface, (int)rockLayer, transitionFactor);
				chunk.SetTileWithoutDirty(x, y, tile);
			}
		}
	}

	// ============================================================
	// Generate Ice Biome（移植自原版同名 pass）
	// ============================================================

	private void ApplyIceBiome(ChunkData chunk, ChunkCoord coord, ChunkGeometry geometry)
	{
		ForEachBiomeTile(chunk, coord, geometry, BiomeType.Snow,
			(tile, globalY, surfaceY, rockLayerY, factor) =>
			{
				if (factor < 1.0 && HashRandomTransition(tile, factor))
				{
					return;
				}
				bool isDirtLayer = globalY >= surfaceY && globalY < rockLayerY;
				bool isRockLayer = globalY >= rockLayerY;
				ApplySnowBiome(tile, false, isDirtLayer, isRockLayer, factor);
			});
	}

	// ============================================================
	// Grass（移植自原版同名 pass）
	// 原版：在地表附近的泥土块周围放置草块（type=2）。
	// ============================================================

	private void ApplyGrass(ChunkData chunk, ChunkCoord coord, ChunkGeometry geometry)
	{
		// 原版 Grass pass：在泥土层随机位置，若四周都是泥土则放草
		// 在 chunk 模式下，地表草已在 FillColumn 中处理，
		// 此 pass 作为扩展点供模组使用
	}

	// ============================================================
	// Jungle（移植自原版 JunglePass）
	// ============================================================

	private void ApplyJungle(ChunkData chunk, ChunkCoord coord, ChunkGeometry geometry)
	{
		ForEachBiomeTile(chunk, coord, geometry, BiomeType.Jungle,
			(tile, globalY, surfaceY, rockLayerY, factor) =>
			{
				if (factor < 1.0 && HashRandomTransition(tile, factor))
				{
					return;
				}
				bool isSurface = globalY == surfaceY;
				bool isDirtLayer = globalY >= surfaceY && globalY < rockLayerY;
				bool isRockLayer = globalY >= rockLayerY;
				ApplyJungleBiome(tile, isSurface, isDirtLayer, isRockLayer, factor);
			});
	}

	// ============================================================
	// Mud Caves To Grass（移植自原版同名 pass）
	// 原版：NotTheBees() + SpreadGrass(59→60) + ScanTileColumnAndRemoveClumps
	// ============================================================

	private void ApplyMudCavesToGrass(ChunkData chunk, ChunkCoord coord, ChunkGeometry geometry)
	{
		// 原版 Mud Caves To Grass pass 在丛林区域将泥块洞穴转为丛林草。
		// 当前丛林草转换已在 ApplyJungle 中处理，
		// 此 pass 作为扩展点供模组使用
	}

	// ============================================================
	// Full Desert（移植自原版同名 pass）
	// ============================================================

	private void ApplyFullDesert(ChunkData chunk, ChunkCoord coord, ChunkGeometry geometry)
	{
		ForEachBiomeTile(chunk, coord, geometry, BiomeType.Desert,
			(tile, globalY, surfaceY, rockLayerY, factor) =>
			{
				if (factor < 1.0 && HashRandomTransition(tile, factor))
				{
					return;
				}
				bool isSurface = globalY == surfaceY;
				bool isDirtLayer = globalY >= surfaceY && globalY < rockLayerY;
				bool isRockLayer = globalY >= rockLayerY;
				ApplyDesertBiome(tile, isSurface, isDirtLayer, isRockLayer, factor);
			});
	}

	// ============================================================
	// Mushroom Patches（移植自原版同名 pass）
	// ============================================================

	private void ApplyMushroomPatches(ChunkData chunk, ChunkCoord coord, ChunkGeometry geometry)
	{
		// 原版 Mushroom Patches pass：在地底放置蘑菇群落。
		// 当前蘑菇群落转换已合并到群系处理中，
		// 此 pass 作为扩展点供模组使用
	}

	// ============================================================
	// Marble（移植自原版同名 pass）
	// ============================================================

	private void ApplyMarble(ChunkData chunk, ChunkCoord coord, ChunkGeometry geometry)
	{
		ForEachBiomeTile(chunk, coord, geometry, BiomeType.Marble,
			(tile, globalY, surfaceY, rockLayerY, factor) =>
			{
				if (factor < 1.0 && HashRandomTransition(tile, factor))
				{
					return;
				}
				bool isRockLayer = globalY >= rockLayerY;
				ApplyMarbleBiome(tile, false, false, isRockLayer, factor);
			});
	}

	// ============================================================
	// Granite（移植自原版同名 pass）
	// ============================================================

	private void ApplyGranite(ChunkData chunk, ChunkCoord coord, ChunkGeometry geometry)
	{
		ForEachBiomeTile(chunk, coord, geometry, BiomeType.Granite,
			(tile, globalY, surfaceY, rockLayerY, factor) =>
			{
				if (factor < 1.0 && HashRandomTransition(tile, factor))
				{
					return;
				}
				bool isRockLayer = globalY >= rockLayerY;
				ApplyGraniteBiome(tile, false, false, isRockLayer, factor);
			});
	}

	// ============================================================
	// Dirt To Mud（移植自原版同名 pass）
	// 原版：在岩石层以下用 TileRunner 放置泥块（type=59），替换沙子。
	// ============================================================

	private void ApplyDirtToMud(ChunkData chunk, ChunkCoord coord, ChunkGeometry geometry)
	{
		// 原版 Dirt To Mud pass：在岩石层以下用 TileRunner 放置泥块。
		// 当前丛林区域的 Dirt→Mud 转换已在 ApplyJungle 中处理，
		// 此 pass 作为扩展点供模组使用
	}

	// ============================================================
	// Corruption（移植自原版同名 pass）
	// ============================================================

	private void ApplyCorruption(ChunkData chunk, ChunkCoord coord, ChunkGeometry geometry)
	{
		ForEachBiomeTile(chunk, coord, geometry, BiomeType.Corruption,
			(tile, globalY, surfaceY, rockLayerY, factor) =>
			{
				if (factor < 1.0 && HashRandomTransition(tile, factor))
				{
					return;
				}
				bool isDirtLayer = globalY >= surfaceY && globalY < rockLayerY;
				bool isRockLayer = globalY >= rockLayerY;
				ApplyCorruptionBiome(tile, false, isDirtLayer, isRockLayer, factor);
			});

		// 猩红群系也在此 pass 中处理
		ForEachBiomeTile(chunk, coord, geometry, BiomeType.Crimson,
			(tile, globalY, surfaceY, rockLayerY, factor) =>
			{
				if (factor < 1.0 && HashRandomTransition(tile, factor))
				{
					return;
				}
				bool isDirtLayer = globalY >= surfaceY && globalY < rockLayerY;
				bool isRockLayer = globalY >= rockLayerY;
				ApplyCrimsonBiome(tile, false, isDirtLayer, isRockLayer, factor);
			});
	}

	// ============================================================
	// Beach / Ocean（移植自原版 Ocean Sand + Ocean Water pass）
	// ============================================================

	private void ApplyBeach(ChunkData chunk, ChunkCoord coord, ChunkGeometry geometry)
	{
		int chunkStartY = geometry.GetChunkStartY(coord);
		long chunkStartX = geometry.GetChunkStartX(coord);

		for (int x = 0; x < geometry.Width; x++)
		{
			long globalX = chunkStartX + x;
			BiomeType biome = GetBiome(globalX);

			if (biome != BiomeType.Beach)
			{
				continue;
			}

			double worldSurface = GetWorldSurface(globalX);
			double rockLayer = GetRockLayer(globalX);
			double transitionFactor = GetBiomeTransitionFactor(globalX);

			for (int y = 0; y < geometry.Height; y++)
			{
				int globalY = chunkStartY + y;
				TileSnapshot tile = chunk[x, y];

				bool shouldRemoveTile = false;
				bool shouldFillWater = false;

				ApplyBeachBiome(tile, globalY == (int)worldSurface,
					globalY >= (int)worldSurface && globalY < (int)rockLayer,
					globalY >= (int)rockLayer,
					globalY, (int)worldSurface, transitionFactor,
					ref shouldRemoveTile, ref shouldFillWater);

				if (shouldRemoveTile)
				{
					tile.HasTile = false;
					tile.TileType = 0;
					tile.FrameX = 0;
					tile.FrameY = 0;
				}

				if (shouldFillWater)
				{
					tile.LiquidAmount = 255;
					tile.LiquidKind = LiquidKind.Water;
				}

				chunk.SetTileWithoutDirty(x, y, tile);
			}
		}
	}

	/// <summary>
	/// 获取指定全局 X 坐标的群系类型。
	/// 使用"群系区域"系统：每个区域由确定性哈希决定类型和宽度，
	/// 替代原版中基于固定世界宽度的群系位置分配。
	/// </summary>
	internal BiomeType GetBiome(long globalX)
	{
		long regionIndex = GetBiomeRegionIndex(globalX);
		return GetBiomeRegionType(regionIndex);
	}

	/// <summary>
	/// 获取群系过渡因子。在群系区域边缘 30 格内，因子从 0 渐变到 1，
	/// 使群系边界有自然过渡而非硬切换。
	/// </summary>
	internal double GetBiomeTransitionFactor(long globalX)
	{
		long regionIndex = GetBiomeRegionIndex(globalX);
		long regionStart = GetBiomeRegionStartX(regionIndex);
		int regionLength = GetBiomeRegionLength(regionIndex);

		int posInRegion = (int)(globalX - regionStart);
		int transitionWidth = Math.Min(30, regionLength / 4);

		if (posInRegion < transitionWidth)
		{
			return (double)posInRegion / transitionWidth;
		}
		if (posInRegion > regionLength - transitionWidth)
		{
			return (double)(regionLength - posInRegion) / transitionWidth;
		}
		return 1.0;
	}

	/// <summary>
	/// 确定全局 X 坐标所属的群系区域索引。
	/// 群系区域宽度 200~600 格，由哈希决定。
	/// 使用缓存加速，避免每次从 X=0 重新扫描。
	/// </summary>
	private long GetBiomeRegionIndex(long globalX)
	{
		if (globalX >= 0)
		{
			// 正方向：从 X=0 向右扫描
			long bestRegion = -1;
			long bestStart = 0;
			foreach (var kvp in _biomeRegionStartCache)
			{
				if (kvp.Key >= 0 && kvp.Value <= globalX && kvp.Value > bestStart)
				{
					bestStart = kvp.Value;
					bestRegion = kvp.Key;
				}
			}

			long x = bestStart;
			long regionIdx = bestRegion >= 0 ? bestRegion + 1 : 0;

			while (x <= globalX)
			{
				int length = GetBiomeRegionLength(regionIdx);
				_biomeRegionStartCache[regionIdx] = x;

				if (globalX < x + length)
				{
					return regionIdx;
				}
				x += length;
				regionIdx++;
			}
			return regionIdx;
		}
		else
		{
			// 负方向：从 X=-1 向左扫描
			// 负方向区域索引用 -1, -2, -3... 表示
			long bestRegion = 0;
			long bestEnd = -1; // bestEnd 是该区域右端（不含）
			foreach (var kvp in _biomeRegionStartCache)
			{
				if (kvp.Key < 0)
				{
					// 负方向缓存存储的是区域起始位置（负数）
					long regionEnd = kvp.Value + GetBiomeRegionLength(kvp.Key);
					if (kvp.Value <= globalX && regionEnd > globalX)
					{
						// globalX 在此区域内
						return kvp.Key;
					}
				}
			}

			// 没有找到缓存覆盖，从 X=0 向左扫描
			long currentEnd = 0; // 当前扫描位置（右端，不含）
			long negIdx = -1;

			while (currentEnd > globalX)
			{
				int length = GetBiomeRegionLength(negIdx);
				long regionStart = currentEnd - length;
				_biomeRegionStartCache[negIdx] = regionStart;

				if (globalX >= regionStart)
				{
					return negIdx;
				}
				currentEnd = regionStart;
				negIdx--;
			}
			return negIdx;
		}
	}

	private long GetBiomeRegionStartX(long regionIndex)
	{
		if (_biomeRegionStartCache.TryGetValue(regionIndex, out long cached))
		{
			return cached;
		}

		if (regionIndex >= 0)
		{
			long x = 0;
			for (long i = 0; i < regionIndex; i++)
			{
				if (!_biomeRegionStartCache.TryGetValue(i, out long regionStart))
				{
					_biomeRegionStartCache[i] = x;
				}
				x += GetBiomeRegionLength(i);
			}
			_biomeRegionStartCache[regionIndex] = x;
			return x;
		}
		else
		{
			// 负方向：从 X=0 向左扫描
			long currentEnd = 0;
			for (long i = -1; i >= regionIndex; i--)
			{
				int length = GetBiomeRegionLength(i);
				long regionStart = currentEnd - length;
				_biomeRegionStartCache[i] = regionStart;
				currentEnd = regionStart;
			}
			return _biomeRegionStartCache[regionIndex];
		}
	}

	private BiomeType GetBiomeRegionType(long regionIndex)
	{
		// 群系分布权重：Forest 30%, Snow 12%, Jungle 12%, Desert 12%, Beach 10%, Corruption 10%, Crimson 9%, Granite 3%, Marble 2%
		int roll = Hash(regionIndex, 600) % 100;
		if (roll < 30) return BiomeType.Forest;
		if (roll < 42) return BiomeType.Snow;
		if (roll < 54) return BiomeType.Jungle;
		if (roll < 66) return BiomeType.Desert;
		if (roll < 76) return BiomeType.Beach;
		if (roll < 86) return BiomeType.Corruption;
		if (roll < 95) return BiomeType.Crimson;
		if (roll < 98) return BiomeType.Granite;
		return BiomeType.Marble;
	}

	private int GetBiomeRegionLength(long regionIndex)
	{
		return HashRange(regionIndex, 601, 200, 600);
	}

	/// <summary>
	/// 对单个图格应用群系转换。
	/// 移植自原版 Generate Ice Biome / Jungle / Full Desert / Corruption / Crimson 的图格替换逻辑。
	/// </summary>
	private static void ApplyBiomeToTile(TileSnapshot tile, BiomeType biome,
		int globalY, int surfaceY, int rockLayerY, double transitionFactor,
		ref bool shouldRemoveTile, ref bool shouldFillWater)
	{
		bool isSurface = globalY == surfaceY;
		bool isDirtLayer = globalY >= surfaceY && globalY < rockLayerY;
		bool isRockLayer = globalY >= rockLayerY;

		switch (biome)
		{
			case BiomeType.Snow:
				ApplySnowBiome(tile, isSurface, isDirtLayer, isRockLayer, transitionFactor);
				break;
			case BiomeType.Jungle:
				ApplyJungleBiome(tile, isSurface, isDirtLayer, isRockLayer, transitionFactor);
				break;
			case BiomeType.Desert:
				ApplyDesertBiome(tile, isSurface, isDirtLayer, isRockLayer, transitionFactor);
				break;
			case BiomeType.Beach:
				ApplyBeachBiome(tile, isSurface, isDirtLayer, isRockLayer,
					globalY, surfaceY, transitionFactor, ref shouldRemoveTile, ref shouldFillWater);
				break;
			case BiomeType.Corruption:
				ApplyCorruptionBiome(tile, isSurface, isDirtLayer, isRockLayer, transitionFactor);
				break;
			case BiomeType.Crimson:
				ApplyCrimsonBiome(tile, isSurface, isDirtLayer, isRockLayer, transitionFactor);
				break;
			case BiomeType.Granite:
				ApplyGraniteBiome(tile, isSurface, isDirtLayer, isRockLayer, transitionFactor);
				break;
			case BiomeType.Marble:
				ApplyMarbleBiome(tile, isSurface, isDirtLayer, isRockLayer, transitionFactor);
				break;
		}
	}

	/// <summary>
	/// 移植自原版 Generate Ice Biome pass。
	/// 原版逻辑（WorldGen.cs "Generate Ice Biome"）：
	///   泥土层：wall==2 → wall=40 (DirtUnsafe→SnowWallUnsafe)
	///   泥土层：type 0/2/23/40/53 → 147 (Dirt/Grass/CorruptGrass/Clay/Sand → Snow)
	///   岩石层：type 1 → 161 (Stone → Ice)
	///   岩石层：wall==2 → wall=40 (DirtUnsafe→SnowWallUnsafe)
	///   岩石层：wall==54 → wall=71 (CaveUnsafe→IceUnsafe)
	/// </summary>
	private static void ApplySnowBiome(TileSnapshot tile, bool isSurface, bool isDirtLayer, bool isRockLayer, double factor)
	{
		if (factor < 1.0 && HashRandomTransition(tile, factor))
		{
			return; // 过渡区域中部分图格保持原样
		}

		if (isDirtLayer)
		{
			// 同原版：case 0/2/23/40/53 → 147
			if (tile.TileType == TileDirt || tile.TileType == TileGrass ||
				tile.TileType == TileCorruptGrass || tile.TileType == TileClay || tile.TileType == TileSand)
			{
				tile.TileType = TileSnowBlock;
			}
			// 原版：wall==2 → wall=40 (DirtUnsafe → SnowWallUnsafe)
			if (tile.WallType == WallDirtUnsafe)
			{
				tile.WallType = WallSnowWallUnsafe;
			}
			// 原版：CaveUnsafe 在雪群系泥土层也转换为 SnowWallUnsafe
			if (tile.WallType == WallCaveUnsafe)
			{
				tile.WallType = WallSnowWallUnsafe;
			}
		}
		if (isRockLayer)
		{
			// 同原版：Stone(1) → Ice(161)
			if (tile.TileType == TileStone)
			{
				tile.TileType = TileIceBlock;
			}
			// 原版：wall==2 → wall=40 (DirtUnsafe → SnowWallUnsafe)
			if (tile.WallType == WallDirtUnsafe)
			{
				tile.WallType = WallSnowWallUnsafe;
			}
			// 原版：CaveUnsafe → IceUnsafe(71)
			if (tile.WallType == WallCaveUnsafe)
			{
				tile.WallType = WallIceUnsafe;
			}
		}
	}

	/// <summary>
	/// 移植自原版 JunglePass + Dirt To Mud pass。
	/// 原版逻辑（JunglePass.Place + WorldGen.cs "Jungle" pass）：
	///   泥土层：Dirt→Mud(59)，Grass→JungleGrass(60)
	///   泥土层墙壁：DirtUnsafe(2)→JungleUnsafe(64)，CaveUnsafe(54)→JungleUnsafe(64)
	///   岩石层：Stone 保持不变（原版 JunglePass 不替换岩石层）
	///   原版 JunglePass 还用 TileRunner 放置大量泥块和丛林藤蔓，
	///   这里简化为直接转换泥土层图格和墙壁。
	/// </summary>
	private static void ApplyJungleBiome(TileSnapshot tile, bool isSurface, bool isDirtLayer, bool isRockLayer, double factor)
	{
		if (factor < 1.0 && HashRandomTransition(tile, factor))
		{
			return;
		}

		if (isDirtLayer)
		{
			// Dirt → Mud
			if (tile.TileType == TileDirt)
			{
				tile.TileType = TileMud;
			}
			// Grass → JungleGrass
			if (tile.TileType == TileGrass)
			{
				tile.TileType = TileJungleGrass;
			}
			// 墙壁：DirtUnsafe(2) → JungleUnsafe(64)
			if (tile.WallType == WallDirtUnsafe)
			{
				tile.WallType = WallJungleUnsafe;
			}
			// 墙壁：CaveUnsafe(54) → JungleUnsafe(64)
			if (tile.WallType == WallCaveUnsafe)
			{
				tile.WallType = WallJungleUnsafe;
			}
		}
		if (isRockLayer)
		{
			// 原版 JunglePass 不替换岩石层的 Stone，
			// 但洞穴墙壁替换为 JungleUnsafe
			if (tile.WallType == WallCaveUnsafe)
			{
				tile.WallType = WallJungleUnsafe;
			}
		}
		if (isSurface)
		{
			// 地表 Grass → JungleGrass
			if (tile.TileType == TileGrass)
			{
				tile.TileType = TileJungleGrass;
			}
		}
	}

	/// <summary>
	/// 移植自原版 Full Desert pass（DesertBiome.Place）。
	/// 原版逻辑（DesertBiome.cs + WorldGen.cs "Full Desert" pass）：
	///   地表：Dirt/Grass → Sand(53)
	///   泥土层：Dirt/Grass → Sand(53)
	///   泥土层下部→岩石层上部：Stone → Sandstone(396)（中间层）
	///   岩石层深处：Stone → HardenedSand(397)
	///   墙壁：DirtUnsafe → Sandstone(187)
	///   墙壁：CaveUnsafe → HardenedSand(216)（地下沙漠）
	///   原版 DesertBiome 还创建 SandMound（沙丘）和蚁狮洞，
	///   这里简化为直接转换图格和墙壁。
	/// </summary>
	private static void ApplyDesertBiome(TileSnapshot tile, bool isSurface, bool isDirtLayer, bool isRockLayer, double factor)
	{
		if (factor < 1.0 && HashRandomTransition(tile, factor))
		{
			return;
		}

		if (isDirtLayer)
		{
			// Dirt/Grass → Sand
			if (tile.TileType == TileDirt || tile.TileType == TileGrass)
			{
				tile.TileType = TileSand;
			}
			// Stone → Sandstone（泥土层中的石头 → 沙岩中间层）
			if (tile.TileType == TileStone)
			{
				tile.TileType = TileSandstone;
			}
			// 墙壁：DirtUnsafe → Sandstone(187)
			if (tile.WallType == WallDirtUnsafe)
			{
				tile.WallType = WallSandstone;
			}
			// 墙壁：CaveUnsafe → HardenedSand(216)（地下沙漠区域）
			if (tile.WallType == WallCaveUnsafe)
			{
				tile.WallType = WallHardenedSand;
			}
		}
		if (isRockLayer)
		{
			// 上部岩石层：Stone → Sandstone(396)（沙岩中间层）
			// 深部岩石层：Stone → HardenedSand(397)
			// 用确定性伪随机决定深度分层
			int pseudoDepth = ((tile.TileType * 31 + tile.WallType) * 17 + 7) & 0x7;
			if (tile.TileType == TileStone)
			{
				tile.TileType = pseudoDepth < 3 ? TileSandstone : TileHardenedSand;
			}
			// 墙壁：CaveUnsafe → HardenedSand(216)
			if (tile.WallType == WallCaveUnsafe)
			{
				tile.WallType = WallHardenedSand;
			}
			// 墙壁：DirtUnsafe → Sandstone(187)
			if (tile.WallType == WallDirtUnsafe)
			{
				tile.WallType = WallSandstone;
			}
		}
		if (isSurface)
		{
			if (tile.TileType == TileGrass)
			{
				tile.TileType = TileSand;
			}
		}
	}

	/// <summary>
	/// 移植自原版 Ocean Sand + Ocean Water pass。
	/// 原版逻辑（WorldGen.cs "Ocean Sand" + "Ocean Water" pass）：
	///   地表以上：清除图格，填充水（liquid=255），模拟海洋
	///   地表附近：水面线处 liquid=127（半水），标记贝壳生成位置
	///   海底：铺沙（type=53），越靠海沙层越深
	///   海洋区域墙壁清零（wall=0）
	///   泥土层：Dirt/Grass/Clay → Sand(53)
	///   岩石层：Stone → HardenedSand(397)
	///   墙壁：DirtUnsafe → Sandstone(187)，CaveUnsafe → HardenedSand(216)
	///
	/// 与原版的差异：
	///   原版海滩只在地图左右边缘，这里是完整群系区域
	///   原版用 TuneOceanDepth 控制海洋深度渐变，这里用 transitionFactor 近似
	/// </summary>
	private static void ApplyBeachBiome(TileSnapshot tile, bool isSurface, bool isDirtLayer, bool isRockLayer,
		int globalY, int surfaceY, double transitionFactor, ref bool shouldRemoveTile, ref bool shouldFillWater)
	{
		if (transitionFactor < 1.0 && HashRandomTransition(tile, transitionFactor))
		{
			return;
		}

		// --- 海洋水面区域 ---
		// 原版逻辑：从地表向上一定深度内清除图格并填充水
		// 水面深度由 transitionFactor 控制：核心区域深水，边缘浅水
		// transitionFactor 范围 [0, 1]，0=群系边缘，1=群系核心
		int oceanDepth = (int)(transitionFactor * 40.0); // 最大约 40 格水深
		int waterSurfaceY = surfaceY - oceanDepth;

		if (globalY >= waterSurfaceY && globalY < surfaceY)
		{
			// 在水面区域：清除图格，填充水
			shouldRemoveTile = true;
			shouldFillWater = true;
			tile.WallType = 0; // 原版：海洋区域墙壁清零
			return;
		}

		// --- 水面线处：半水（liquid=127），模拟水面 ---
		if (globalY == waterSurfaceY - 1 && transitionFactor > 0.3)
		{
			shouldFillWater = true;
			tile.LiquidAmount = 127; // 原版：水面线处半水
			tile.LiquidKind = LiquidKind.Water;
		}

		// --- 海底沙层 ---
		if (isDirtLayer)
		{
			// 同原版 Ocean Sand：Dirt/Grass/Clay → Sand
			if (tile.TileType == TileDirt || tile.TileType == TileGrass || tile.TileType == TileClay)
			{
				tile.TileType = TileSand;
			}
			// 墙壁：DirtUnsafe → Sandstone(187)
			if (tile.WallType == WallDirtUnsafe)
			{
				tile.WallType = WallSandstone;
			}
			// 墙壁：CaveUnsafe → HardenedSand(216)
			if (tile.WallType == WallCaveUnsafe)
			{
				tile.WallType = WallHardenedSand;
			}
		}
		if (isRockLayer)
		{
			// 岩石层：Stone → HardenedSand（同原版地下沙滩）
			if (tile.TileType == TileStone)
			{
				tile.TileType = TileHardenedSand;
			}
			// 墙壁：CaveUnsafe → HardenedSand(216)
			if (tile.WallType == WallCaveUnsafe)
			{
				tile.WallType = WallHardenedSand;
			}
		}
		if (isSurface)
		{
			if (tile.TileType == TileGrass)
			{
				tile.TileType = TileSand;
			}
		}
	}

	/// <summary>
	/// 移植自原版 Corruption 相关 pass（WorldGen.cs "Corruption" pass）。
	/// 原版逻辑：
	///   泥土层：Grass(2) → CorruptGrass(23)
	///   泥土层：JungleGrass(60) → CorruptJungleGrass(661)
	///   泥土层墙壁：DirtUnsafe(2) → CorruptGrassUnsafe(69)
	///   岩石层：Stone(1) → Ebonstone(25)
	///   岩石层：Sand(53) → Ebonsand(112)
	///   岩石层：Ice(161) → CorruptIce(163)
	///   岩石层：HardenedSand(397) → CorruptHardenedSand(398)
	///   岩石层：Sandstone(396) → CorruptSandstone(400)
	///   岩石层墙壁：Sandstone(187) → CorruptSandstone(220)
	///   岩石层墙壁：HardenedSand(216) → CorruptHardenedSand(217)
	///   岩石层墙壁：CaveUnsafe(54) → CorruptGrassUnsafe(69)
	/// </summary>
	private static void ApplyCorruptionBiome(TileSnapshot tile, bool isSurface, bool isDirtLayer, bool isRockLayer, double factor)
	{
		if (factor < 1.0 && HashRandomTransition(tile, factor))
		{
			return;
		}

		if (isDirtLayer)
		{
			// Grass → CorruptGrass
			if (tile.TileType == TileGrass)
			{
				tile.TileType = TileCorruptGrass;
			}
			// JungleGrass → CorruptJungleGrass
			if (tile.TileType == TileJungleGrass)
			{
				tile.TileType = TileCorruptJungleGrass;
			}
			// 墙壁：DirtUnsafe → CorruptGrassUnsafe
			if (tile.WallType == WallDirtUnsafe)
			{
				tile.WallType = WallCorruptGrassUnsafe;
			}
			// 墙壁：CaveUnsafe → CorruptGrassUnsafe
			if (tile.WallType == WallCaveUnsafe)
			{
				tile.WallType = WallCorruptGrassUnsafe;
			}
		}
		if (isRockLayer)
		{
			// Stone → Ebonstone(25)
			if (tile.TileType == TileStone)
			{
				tile.TileType = TileEbonstone;
			}
			// Sand → Ebonsand(112)
			if (tile.TileType == TileSand)
			{
				tile.TileType = TileEbonsand;
			}
			// Ice → CorruptIce(163)
			if (tile.TileType == TileIceBlock)
			{
				tile.TileType = TileCorruptIce;
			}
			// HardenedSand → CorruptHardenedSand(398)
			if (tile.TileType == TileHardenedSand)
			{
				tile.TileType = TileCorruptHardenedSand;
			}
			// Sandstone → CorruptSandstone(400)
			if (tile.TileType == TileSandstone)
			{
				tile.TileType = TileCorruptSandstone;
			}
			// 墙壁：Sandstone(187) → CorruptSandstone(220)
			if (tile.WallType == WallSandstone)
			{
				tile.WallType = WallCorruptSandstone;
			}
			// 墙壁：HardenedSand(216) → CorruptHardenedSand(217)
			if (tile.WallType == WallHardenedSand)
			{
				tile.WallType = WallCorruptHardenedSand;
			}
			// 墙壁：CaveUnsafe → CorruptGrassUnsafe(69)
			if (tile.WallType == WallCaveUnsafe)
			{
				tile.WallType = WallCorruptGrassUnsafe;
			}
		}
	}

	/// <summary>
	/// 移植自原版 Crimson 相关 pass（WorldGen.cs "Corruption" pass 中的猩红分支）。
	/// 原版逻辑：
	///   泥土层：Grass(2) → CrimsonGrass(199)
	///   泥土层：JungleGrass(60) → CrimsonJungleGrass(662)
	///   泥土层墙壁：DirtUnsafe(2) → CrimsonGrassUnsafe(81)
	///   泥土层墙壁：CaveUnsafe(54) → CrimsonGrassUnsafe(81)
	///   岩石层：Stone(1) → Crimstone(203)
	///   岩石层：Sand(53) → Crimsand(234)
	///   岩石层：Ice(161) → CrimsonIce(200)
	///   岩石层：HardenedSand(397) → CrimsonHardenedSand(399)
	///   岩石层：Sandstone(396) → CrimsonSandstone(401)
	///   岩石层墙壁：Sandstone(187) → CrimsonSandstone(221)
	///   岩石层墙壁：HardenedSand(216) → CrimsonHardenedSand(218)
	///   岩石层墙壁：CaveUnsafe(54) → CrimsonGrassUnsafe(81)
	/// </summary>
	private static void ApplyCrimsonBiome(TileSnapshot tile, bool isSurface, bool isDirtLayer, bool isRockLayer, double factor)
	{
		if (factor < 1.0 && HashRandomTransition(tile, factor))
		{
			return;
		}

		if (isDirtLayer)
		{
			// Grass → CrimsonGrass(199)
			if (tile.TileType == TileGrass)
			{
				tile.TileType = TileCrimsonGrass;
			}
			// JungleGrass → CrimsonJungleGrass(662)
			if (tile.TileType == TileJungleGrass)
			{
				tile.TileType = TileCrimsonJungleGrass;
			}
			// 墙壁：DirtUnsafe → CrimsonGrassUnsafe(81)
			if (tile.WallType == WallDirtUnsafe)
			{
				tile.WallType = WallCrimsonGrassUnsafe;
			}
			// 墙壁：CaveUnsafe → CrimsonGrassUnsafe(81)
			if (tile.WallType == WallCaveUnsafe)
			{
				tile.WallType = WallCrimsonGrassUnsafe;
			}
		}
		if (isRockLayer)
		{
			// Stone → Crimstone(203)
			if (tile.TileType == TileStone)
			{
				tile.TileType = TileCrimstone;
			}
			// Sand → Crimsand(234)
			if (tile.TileType == TileSand)
			{
				tile.TileType = TileCrimsand;
			}
			// Ice → CrimsonIce(200)
			if (tile.TileType == TileIceBlock)
			{
				tile.TileType = TileCrimsonIce;
			}
			// HardenedSand → CrimsonHardenedSand(399)
			if (tile.TileType == TileHardenedSand)
			{
				tile.TileType = TileCrimsonHardenedSand;
			}
			// Sandstone → CrimsonSandstone(401)
			if (tile.TileType == TileSandstone)
			{
				tile.TileType = TileCrimsonSandstone;
			}
			// 墙壁：Sandstone(187) → CrimsonSandstone(221)
			if (tile.WallType == WallSandstone)
			{
				tile.WallType = WallCrimsonSandstone;
			}
			// 墙壁：HardenedSand(216) → CrimsonHardenedSand(218)
			if (tile.WallType == WallHardenedSand)
			{
				tile.WallType = WallCrimsonHardenedSand;
			}
			// 墙壁：CaveUnsafe → CrimsonGrassUnsafe(81)
			if (tile.WallType == WallCaveUnsafe)
			{
				tile.WallType = WallCrimsonGrassUnsafe;
			}
		}
	}

	/// <summary>
	/// 移植自原版 GraniteBiome.Place。
	/// 原版逻辑（GraniteBiome.cs）：
	///   花岗岩是岩石层子群系，只在岩石层以下出现。
	///   Stone → GraniteBlock(368)
	///   墙壁 → GraniteUnsafe(180)
	///   原版 GraniteBiome 用 TileRunner 创建椭圆形花岗岩区域，
	///   这里简化为直接转换岩石层图格和墙壁。
	///   泥土层保持不变（花岗岩不替换泥土层）。
	/// </summary>
	private static void ApplyGraniteBiome(TileSnapshot tile, bool isSurface, bool isDirtLayer, bool isRockLayer, double factor)
	{
		if (factor < 1.0 && HashRandomTransition(tile, factor))
		{
			return;
		}

		// 花岗岩只在岩石层出现
		if (isRockLayer)
		{
			// Stone → GraniteBlock(368)
			if (tile.TileType == TileStone)
			{
				tile.TileType = TileGraniteBlock;
			}
			// 墙壁 → GraniteUnsafe(180)
			if (tile.WallType == WallCaveUnsafe)
			{
				tile.WallType = WallGraniteUnsafe;
			}
		}
	}

	/// <summary>
	/// 移植自原版 MarbleBiome.Place。
	/// 原版逻辑（MarbleBiome.cs）：
	///   大理石是岩石层子群系，只在岩石层以下出现。
	///   Stone → MarbleBlock(367)
	///   墙壁 → MarbleUnsafe(178)
	///   原版 MarbleBiome 用 TileRunner 创建椭圆形大理石区域，
	///   这里简化为直接转换岩石层图格和墙壁。
	///   泥土层保持不变（大理石不替换泥土层）。
	/// </summary>
	private static void ApplyMarbleBiome(TileSnapshot tile, bool isSurface, bool isDirtLayer, bool isRockLayer, double factor)
	{
		if (factor < 1.0 && HashRandomTransition(tile, factor))
		{
			return;
		}

		// 大理石只在岩石层出现
		if (isRockLayer)
		{
			// Stone → MarbleBlock(367)
			if (tile.TileType == TileStone)
			{
				tile.TileType = TileMarbleBlock;
			}
			// 墙壁 → MarbleUnsafe(178)
			if (tile.WallType == WallCaveUnsafe)
			{
				tile.WallType = WallMarbleUnsafe;
			}
		}
	}

	/// <summary>
	/// 在群系过渡区域中，根据过渡因子决定是否跳过当前图格的转换。
	/// factor=1 时始终转换，factor=0 时始终跳过，中间值按概率决定。
	/// 使用图格坐标作为哈希输入，确保结果确定性。
	/// </summary>
	private static bool HashRandomTransition(TileSnapshot tile, double factor)
	{
		// 简单确定性随机：用图格类型和墙壁作为伪随机源
		int pseudoRandom = ((tile.TileType * 31 + tile.WallType) * 17 + 7) & 0xFF;
		return (pseudoRandom / 256.0) > factor;
	}

	// ============================================================
	// 洞穴生成（移植自原版 Surface Caves pass）
	// 原版 Surface Caves pass 包含小洞、中洞、大洞、Caverer，
	// 是合并的 pass，所以这里也合并。
	// ============================================================

	private void GenerateSurfaceCaves(ChunkData chunk, ChunkCoord coord, ChunkGeometry geometry)
	{
		int chunkStartY = geometry.GetChunkStartY(coord);
		long chunkStartX = geometry.GetChunkStartX(coord);

		// Small Holes：小洞穴，密度 0.0015 * width * height
		// 原版分两轮：第一轮小洞 (strength 2-5, steps 2-20)，第二轮中洞 (strength 8-15, steps 7-30)
		int smallHoleCount = (int)(geometry.Width * geometry.Height * 0.0015);
		for (int i = 0; i < smallHoleCount; i++)
		{
			int cx = HashRange(coord.X * 1000 + i, 300, 0, geometry.Width);
			int cy = HashRange(coord.X * 1000 + i, 301, 0, geometry.Height);
			int globalY = chunkStartY + cy;
			double surface = GetWorldSurface(chunkStartX + cx);

			// 只在地表以下生成（原版：worldSurfaceHigh ~ maxY）
			if (globalY < (int)surface)
			{
				continue;
			}

			int type = Hash(coord.X * 1000 + i, 302) % 5 == 0 ? -2 : -1;

			// 第一轮：小洞
			int strength1 = HashRange(coord.X * 1000 + i, 303, 2, 5);
			int steps1 = HashRange(coord.X * 1000 + i, 304, 2, 20);
			ApplyTileRunner(chunk, cx, cy, strength1, steps1, type, geometry);

			// 第二轮：中洞（原版在同一位置再跑一次更大的 TileRunner）
			int strength2 = HashRange(coord.X * 1000 + i, 305, 8, 15);
			int steps2 = HashRange(coord.X * 1000 + i, 306, 7, 30);
			ApplyTileRunner(chunk, cx, cy, strength2, steps2, type, geometry);
		}

		// Dirt Layer Caves：泥土层洞穴，密度 0.00003 * width * height
		int dirtCaveCount = (int)(geometry.Width * geometry.Height * 0.00003);
		for (int i = 0; i < dirtCaveCount; i++)
		{
			int cx = HashRange(coord.X * 1000 + 5000 + i, 310, 0, geometry.Width);
			int cy = HashRange(coord.X * 1000 + 5000 + i, 311, 0, geometry.Height);
			int globalY = chunkStartY + cy;
			long globalX = chunkStartX + cx;
			double surface = GetWorldSurface(globalX);
			double rockLayer = GetRockLayer(globalX);

			// 只在泥土层范围内
			if (globalY < (int)surface || globalY > (int)rockLayer)
			{
				continue;
			}

			int type = Hash(coord.X * 1000 + 5000 + i, 312) % 6 == 0 ? -2 : -1;
			int strength = HashRange(coord.X * 1000 + 5000 + i, 313, 5, 15);
			int steps = HashRange(coord.X * 1000 + 5000 + i, 314, 30, 200);

			ApplyTileRunner(chunk, cx, cy, strength, steps, type, geometry);
		}

		// Rock Layer Caves：岩石层洞穴，密度 0.00013 * width * height
		int rockCaveCount = (int)(geometry.Width * geometry.Height * 0.00013);
		for (int i = 0; i < rockCaveCount; i++)
		{
			int cx = HashRange(coord.X * 1000 + 10000 + i, 320, 0, geometry.Width);
			int cy = HashRange(coord.X * 1000 + 10000 + i, 321, 0, geometry.Height);
			int globalY = chunkStartY + cy;
			long globalX = chunkStartX + cx;
			double rockLayer = GetRockLayer(globalX);

			// 只在岩石层范围内
			if (globalY < (int)rockLayer)
			{
				continue;
			}

			int type = Hash(coord.X * 1000 + 10000 + i, 322) % 10 == 0 ? -2 : -1;
			int strength = HashRange(coord.X * 1000 + 10000 + i, 323, 6, 20);
			int steps = HashRange(coord.X * 1000 + 10000 + i, 324, 50, 300);

			ApplyTileRunner(chunk, cx, cy, strength, steps, type, geometry);
		}
	}

	/// <summary>
	/// 移植自原版 WorldGen.TileRunner。
	/// 从起点开始随机游走，在路径上放置/移除图格。
	/// 用确定性哈希替代原版 genRand 的序列随机。
	///
	/// 参数对应原版：
	///   strength → strength（影响每步半径）
	///   steps    → steps（游走步数）
	///   tileType → type（-1=挖空, -2=水洞穴, >=0=放置图格）
	///   addTile  → addTile（true=可在空气中放置，false=只替换已有图格的类型）
	///   overRide → overRide（true=覆盖已有图格类型，false=只在无图格时放置）
	///
	/// 原版关键逻辑：
	///   - 半径 = strength * (剩余步数 / 总步数)，随步数递减
	///   - 距离判定用曼哈顿距离 + 随机抖动
	///   - type >= 0 时：先检查 overRide || !active()，满足则替换类型；再检查 addTile 激活图格
	///   - 方向每步随机偏移，限制在 [-1, 1]
	/// </summary>
	internal void ApplyTileRunner(ChunkData chunk, int startX, int startY,
		int strength, int steps, int tileType, ChunkGeometry geometry,
		bool addTile = false, bool overRide = true)
	{
		double x = startX;
		double y = startY;
		// 原版：初始方向随机 (-1, 1) * 0.1
		double dirX = (Hash(startX * 31 + startY * 17, 410) % 21 - 10) * 0.1;
		double dirY = (Hash(startX * 31 + startY * 17, 411) % 21 - 10) * 0.1;

		double remainingSteps = steps;

		while (strength > 0.0 && remainingSteps > 0.0)
		{
			// 原版：当前半径 = strength * (剩余步数 / 总步数)
			double currentRadius = strength * (remainingSteps / steps);
			remainingSteps -= 1.0;

			int minX = (int)(x - currentRadius * 0.5);
			int maxX = (int)(x + currentRadius * 0.5);
			int minY = (int)(y - currentRadius * 0.5);
			int maxY = (int)(y + currentRadius * 0.5);

			// 限制在 chunk 范围内（原版限制在 1 ~ maxTiles-1）
			if (minX < 0) minX = 0;
			if (maxX >= geometry.Width) maxX = geometry.Width - 1;
			if (minY < 0) minY = 0;
			if (maxY >= geometry.Height) maxY = geometry.Height - 1;

			for (int k = minX; k <= maxX; k++)
			{
				for (int l = minY; l <= maxY; l++)
				{
					// 原版：曼哈顿距离 + 随机抖动判定
					long cellHash = ((long)startX << 20) | ((long)startY << 8) | (k * 1000 + l);
					double jitter = 1.0 + (Hash(cellHash, 412) % 21 - 10) * 0.015;
					if (Math.Abs(k - x) + Math.Abs(l - y) >= currentRadius * 0.5 * jitter)
					{
						continue;
					}

					TileSnapshot tile = chunk[k, l];

					if (tileType < 0)
					{
						// 原版：type < 0 时挖空
						// 1. 沙子(type=53)不挖空
						if (tile.TileType == TileSand)
						{
							continue;
						}
						// 2. type == -2 且目标已有图格时填充液体
						//    原版：l < waterLine || l > lavaLine → 水；l > lavaLine → 岩浆
						if (tileType == -2 && tile.HasTile)
						{
							int globalY = geometry.GetChunkStartY(chunk.Coord) + l;
							tile.LiquidAmount = 255;
							if (globalY > _lavaLine)
							{
								tile.LiquidKind = LiquidKind.Lava;
							}
							else
							{
								tile.LiquidKind = LiquidKind.Water;
							}
						}
						// 3. 移除图格
						tile.HasTile = false;
						tile.TileType = 0;
						tile.FrameX = -1;
						tile.FrameY = -1;
					}
					else
					{
						// 原版：type >= 0 时
						// 1. overRide || !active() → 替换类型（带 flag3 保护）
						if (overRide || !tile.HasTile)
						{
							// flag3：某些目标图格类型不应被替换
							bool skip = false;
							if (tile.HasTile)
							{
								// 原版：沙子(53)在地表以上不被非沙子类型替换
								if (tile.TileType == TileSand && tileType != TileSand)
								{
									int globalY = geometry.GetChunkStartY(chunk.Coord) + l;
									if (globalY < (int)_worldSurfaceBase)
									{
										skip = true;
									}
								}
								// 原版：沙岩砖(189/190)、泥沙(196)、骨沙(460)等不被替换
								// 简化：跳过这些特殊类型
								if (tile.TileType == 189 || tile.TileType == 190 ||
									tile.TileType == 196 || tile.TileType == 460)
								{
									skip = true;
								}
							}
							if (!skip)
							{
								tile.TileType = (ushort)tileType;
							}
						}
						// 2. addTile → 激活图格（清除液体）
						if (addTile)
						{
							tile.HasTile = true;
							tile.LiquidAmount = 0;
							tile.LiquidKind = LiquidKind.Water;
						}
						tile.FrameX = -1;
						tile.FrameY = -1;
					}

					chunk.SetTileWithoutDirty(k, l, tile);
				}
			}

			// 前进
			x += dirX;
			y += dirY;

			// 原版：大半径时额外前进步数（加速大洞穴）
			if (currentRadius > 50.0) { x += dirX; y += dirY; remainingSteps -= 1.0; dirX += (Hash((long)startX + (int)remainingSteps, 413) % 21 - 10) * 0.05; dirY += (Hash((long)startX + (int)remainingSteps, 414) % 21 - 10) * 0.05; }
			if (currentRadius > 100.0) { x += dirX; y += dirY; remainingSteps -= 1.0; dirX += (Hash((long)startX + (int)remainingSteps, 415) % 21 - 10) * 0.05; dirY += (Hash((long)startX + (int)remainingSteps, 416) % 21 - 10) * 0.05; }
			if (currentRadius > 150.0) { x += dirX; y += dirY; remainingSteps -= 1.0; dirX += (Hash((long)startX + (int)remainingSteps, 417) % 21 - 10) * 0.05; dirY += (Hash((long)startX + (int)remainingSteps, 418) % 21 - 10) * 0.05; }
			if (currentRadius > 200.0) { x += dirX; y += dirY; remainingSteps -= 1.0; dirX += (Hash((long)startX + (int)remainingSteps, 419) % 21 - 10) * 0.05; dirY += (Hash((long)startX + (int)remainingSteps, 420) % 21 - 10) * 0.05; }

			// 原版：每步方向随机偏移，限制在 [-1, 1]
			dirX += (Hash((long)startX + (int)remainingSteps, 421) % 21 - 10) * 0.05;
			if (dirX > 1.0) dirX = 1.0;
			if (dirX < -1.0) dirX = -1.0;

			dirY += (Hash((long)startX + (int)remainingSteps, 422) % 21 - 10) * 0.05;
			if (dirY > 1.0) dirY = 1.0;
			if (dirY < -1.0) dirY = -1.0;
		}
	}

	// ============================================================
	// 矿石生成（移植自原版 Shinies pass）
	// 原版 Shinies pass 包含所有矿石，是合并的 pass。
	// Rocks In Dirt / Dirt In Rocks / Clay 在原版 1.4.4.9 中已合并到 Terrain pass，
	// 无限世界中这些逻辑在 FillColumn 中处理。
	// ============================================================

	private void GenerateOres(ChunkData chunk, ChunkCoord coord, ChunkGeometry geometry)
	{
		int chunkStartY = geometry.GetChunkStartY(coord);
		int maxY = chunkStartY + geometry.Height;

		// --- 困难前矿石（同原版 Shinies pass 密度，变体概率平分）---

		// 铜级：铜+锡，密度各为原版一半
		GenerateOreLayer(chunk, coord, geometry, TileCopper, 8000, 3E-05, 3, 6, 2, 6,
			(int)_worldSurfaceBase, (int)(_worldSurfaceBase + _maxTilesY * 0.05));
		GenerateOreLayer(chunk, coord, geometry, TileTin, 8005, 3E-05, 3, 6, 2, 6,
			(int)_worldSurfaceBase, (int)(_worldSurfaceBase + _maxTilesY * 0.05));

		GenerateOreLayer(chunk, coord, geometry, TileCopper, 8010, 4E-05, 3, 7, 3, 7,
			(int)(_worldSurfaceBase + _maxTilesY * 0.05), (int)_rockLayerBase);
		GenerateOreLayer(chunk, coord, geometry, TileTin, 8015, 4E-05, 3, 7, 3, 7,
			(int)(_worldSurfaceBase + _maxTilesY * 0.05), (int)_rockLayerBase);

		GenerateOreLayer(chunk, coord, geometry, TileCopper, 8020, 0.0001, 4, 9, 4, 8,
			(int)_rockLayerBase, maxY);
		GenerateOreLayer(chunk, coord, geometry, TileTin, 8025, 0.0001, 4, 9, 4, 8,
			(int)_rockLayerBase, maxY);

		// 铁级：铁+铅
		GenerateOreLayer(chunk, coord, geometry, TileIron, 8100, 1.5E-05, 3, 7, 2, 5,
			(int)_worldSurfaceBase, (int)(_worldSurfaceBase + _maxTilesY * 0.05));
		GenerateOreLayer(chunk, coord, geometry, TileLead, 8105, 1.5E-05, 3, 7, 2, 5,
			(int)_worldSurfaceBase, (int)(_worldSurfaceBase + _maxTilesY * 0.05));

		GenerateOreLayer(chunk, coord, geometry, TileIron, 8110, 4E-05, 3, 6, 3, 6,
			(int)(_worldSurfaceBase + _maxTilesY * 0.05), (int)_rockLayerBase);
		GenerateOreLayer(chunk, coord, geometry, TileLead, 8115, 4E-05, 3, 6, 3, 6,
			(int)(_worldSurfaceBase + _maxTilesY * 0.05), (int)_rockLayerBase);

		GenerateOreLayer(chunk, coord, geometry, TileIron, 8120, 0.0001, 4, 9, 4, 8,
			(int)_rockLayerBase, maxY);
		GenerateOreLayer(chunk, coord, geometry, TileLead, 8125, 0.0001, 4, 9, 4, 8,
			(int)_rockLayerBase, maxY);

		// 银级：银+钨
		GenerateOreLayer(chunk, coord, geometry, TileSilver, 8200, 1.3E-05, 3, 6, 3, 6,
			(int)(_worldSurfaceBase + _maxTilesY * 0.05), (int)_rockLayerBase);
		GenerateOreLayer(chunk, coord, geometry, TileTungsten, 8205, 1.3E-05, 3, 6, 3, 6,
			(int)(_worldSurfaceBase + _maxTilesY * 0.05), (int)_rockLayerBase);

		GenerateOreLayer(chunk, coord, geometry, TileSilver, 8210, 7.5E-05, 4, 9, 4, 8,
			(int)_rockLayerBase, maxY);
		GenerateOreLayer(chunk, coord, geometry, TileTungsten, 8215, 7.5E-05, 4, 9, 4, 8,
			(int)_rockLayerBase, maxY);

		GenerateOreLayer(chunk, coord, geometry, TileSilver, 8220, 8.5E-05, 4, 9, 4, 8,
			0, (int)_worldSurfaceBase);
		GenerateOreLayer(chunk, coord, geometry, TileTungsten, 8225, 8.5E-05, 4, 9, 4, 8,
			0, (int)_worldSurfaceBase);

		// 金级：金+铂金
		GenerateOreLayer(chunk, coord, geometry, TileGold, 8300, 6E-05, 4, 8, 4, 8,
			(int)_rockLayerBase, maxY);
		GenerateOreLayer(chunk, coord, geometry, TilePlatinum, 8305, 6E-05, 4, 8, 4, 8,
			(int)_rockLayerBase, maxY);

		GenerateOreLayer(chunk, coord, geometry, TileGold, 8310, 6E-05, 4, 8, 4, 8,
			0, (int)_worldSurfaceBase - 20);
		GenerateOreLayer(chunk, coord, geometry, TilePlatinum, 8315, 6E-05, 4, 8, 4, 8,
			0, (int)_worldSurfaceBase - 20);

		// 恶魔/猩红矿：深层
		GenerateOreLayer(chunk, coord, geometry, TileDemonite, 8400, 1.1E-05, 3, 6, 4, 8,
			(int)_rockLayerBase, maxY);
		GenerateOreLayer(chunk, coord, geometry, TileCrimtane, 8405, 1.1E-05, 3, 6, 4, 8,
			(int)_rockLayerBase, maxY);

		// --- 硬模式矿石（模拟原版砸祭坛 OreRunner，密度按世界大小缩放）---
		// 原版每次砸祭坛生成约 310*worldScale 个矿脉，无限世界中按 chunk 面积比例缩放。
		// 钴/钯金：从 worldSurface 开始
		double hmDensity = 2.5E-05;
		GenerateOreLayer(chunk, coord, geometry, TileCobalt, 8500, hmDensity, 5, 9, 5, 9,
			(int)_worldSurfaceBase, maxY);
		GenerateOreLayer(chunk, coord, geometry, TilePalladium, 8505, hmDensity, 5, 9, 5, 9,
			(int)_worldSurfaceBase, maxY);

		// 秘银/山铜：从 rockLayer 开始
		GenerateOreLayer(chunk, coord, geometry, TileMythril, 8600, hmDensity, 5, 9, 5, 9,
			(int)_rockLayerBase, maxY);
		GenerateOreLayer(chunk, coord, geometry, TileOrichalcum, 8605, hmDensity, 5, 9, 5, 9,
			(int)_rockLayerBase, maxY);

		// 精金/钛金：从 (rockLayer*2+maxY)/3 开始（更深处）
		int adamantiteY = (int)((_rockLayerBase * 2 + _maxTilesY) / 3.0);
		GenerateOreLayer(chunk, coord, geometry, TileAdamantite, 8700, hmDensity, 5, 9, 5, 9,
			adamantiteY, maxY);
		GenerateOreLayer(chunk, coord, geometry, TileTitanium, 8705, hmDensity, 5, 9, 5, 9,
			adamantiteY, maxY);

		// 叶绿矿：深层，密度较低（原版在 Cavern 层自然生长，这里给初始量）
		GenerateOreLayer(chunk, coord, geometry, TileChlorophyte, 8800, 5E-06, 3, 6, 3, 6,
			adamantiteY, maxY);
	}

	/// <summary>
	/// 在指定 Y 范围内生成某种矿石的矿脉。
	/// </summary>
	private void GenerateOreLayer(ChunkData chunk, ChunkCoord coord, ChunkGeometry geometry,
		ushort oreType, int saltBase, double density, int minStrength, int maxStrength,
		int minSteps, int maxSteps, int minY, int maxY)
	{
		int chunkStartY = geometry.GetChunkStartY(coord);
		int area = geometry.Width * geometry.Height;
		int count = (int)(area * density);
		if (count < 1) count = 1;

		for (int i = 0; i < count; i++)
		{
			int cx = HashRange(coord.X * 10000 + saltBase + i, saltBase, 0, geometry.Width);
			int cy = HashRange(coord.X * 10000 + saltBase + i, saltBase + 1, 0, geometry.Height);
			int globalY = chunkStartY + cy;

			// 只在指定 Y 范围内生成
			if (globalY < minY || globalY >= maxY)
			{
				continue;
			}

			int strength = HashRange(coord.X * 10000 + saltBase + i, saltBase + 2, minStrength, maxStrength);
			int steps = HashRange(coord.X * 10000 + saltBase + i, saltBase + 3, minSteps, maxSteps);
			ApplyTileRunner(chunk, cx, cy, strength, steps, oreType, geometry);
		}
	}

	// ============================================================
	// Silt 生成（移植自原版 Silt pass）
	// ============================================================

	private void GenerateSilt(ChunkData chunk, ChunkCoord coord, ChunkGeometry geometry)
	{
		int chunkStartY = geometry.GetChunkStartY(coord);
		int area = geometry.Width * geometry.Height;

		// 大块 Silt：密度 0.0001
		int siltLargeCount = (int)(area * 0.0001);
		for (int i = 0; i < siltLargeCount; i++)
		{
			int cx = HashRange(coord.X * 11000 + i, 900, 0, geometry.Width);
			int cy = HashRange(coord.X * 11000 + i, 901, 0, geometry.Height);
			int globalY = chunkStartY + cy;

			if (globalY < (int)_rockLayerBase)
			{
				continue;
			}

			int strength = HashRange(coord.X * 11000 + i, 902, 5, 12);
			int steps = HashRange(coord.X * 11000 + i, 903, 15, 50);
			ApplyTileRunner(chunk, cx, cy, strength, steps, TileSilt, geometry);
		}

		// 小块 Silt：密度 0.0005
		int siltSmallCount = (int)(area * 0.0005);
		for (int i = 0; i < siltSmallCount; i++)
		{
			int cx = HashRange(coord.X * 12000 + i, 910, 0, geometry.Width);
			int cy = HashRange(coord.X * 12000 + i, 911, 0, geometry.Height);
			int globalY = chunkStartY + cy;

			if (globalY < (int)_rockLayerBase)
			{
				continue;
			}

			int strength = HashRange(coord.X * 12000 + i, 912, 2, 5);
			int steps = HashRange(coord.X * 12000 + i, 913, 2, 5);
			ApplyTileRunner(chunk, cx, cy, strength, steps, TileSilt, geometry);
		}
	}

	// ============================================================
	// Slush 生成（移植自原版 Slush pass）
	// ============================================================

	private void GenerateSlush(ChunkData chunk, ChunkCoord coord, ChunkGeometry geometry)
	{
		int chunkStartY = geometry.GetChunkStartY(coord);
		int area = geometry.Width * geometry.Height;

		// Slush 在冰雪群系的岩石层生成
		int slushCount = (int)(area * 0.00008);
		for (int i = 0; i < slushCount; i++)
		{
			int cx = HashRange(coord.X * 13500 + i, 940, 0, geometry.Width);
			int cy = HashRange(coord.X * 13500 + i, 941, 0, geometry.Height);
			int globalY = chunkStartY + cy;

			if (globalY < (int)_rockLayerBase)
			{
				continue;
			}

			int strength = HashRange(coord.X * 13500 + i, 942, 3, 8);
			int steps = HashRange(coord.X * 13500 + i, 943, 5, 20);
			ApplyTileRunner(chunk, cx, cy, strength, steps, TileSlush, geometry);
		}
	}

	// ============================================================
	// Spreading Grass（移植自原版 Spreading Grass pass）
	// ============================================================

	private void GenerateSpreadingGrass(ChunkData chunk, ChunkCoord coord, ChunkGeometry geometry)
	{
		int chunkStartY = geometry.GetChunkStartY(coord);
		long chunkStartX = geometry.GetChunkStartX(coord);

		// 原版逻辑：地表的石头/粘土/矿石，如果上方暴露于空气且周围有草地/沙/雪，
		// 则替换为对应的表面类型。简化实现：对地表第一行暴露的石头进行转换。
		for (int x = 0; x < geometry.Width; x++)
		{
			long globalX = chunkStartX + x;
			BiomeType biome = GetBiome(globalX);
			double surface = GetWorldSurface(globalX);

			for (int y = 0; y < geometry.Height; y++)
			{
				int globalY = chunkStartY + y;
				if (globalY < (int)surface)
				{
					continue;
				}

				TileSnapshot tile = chunk[x, y];
				if (!tile.HasTile)
				{
					continue;
				}

				// 检查是否为地表暴露的石头/粘土/矿石
				if (tile.TileType == TileStone || tile.TileType == TileClay)
				{
					// 上方是否暴露（无图格）
					bool exposed = y == 0 || !chunk[x, y - 1].HasTile;
					if (!exposed)
					{
						continue;
					}

					// 根据群系替换表面类型
					ushort surfaceType = biome switch
					{
						BiomeType.Snow => TileSnowBlock,
						BiomeType.Jungle => TileJungleGrass,
						BiomeType.Desert => TileSand,
						BiomeType.Beach => TileSand,
						BiomeType.Corruption => TileCorruptGrass,
						BiomeType.Crimson => TileCrimsonGrass,
						BiomeType.Granite => TileGrass,  // 花岗岩群系泥土层表面仍为草地
						BiomeType.Marble => TileGrass,   // 大理石群系泥土层表面仍为草地
						_ => TileGrass
					};

					tile.TileType = surfaceType;
					chunk.SetTileWithoutDirty(x, y, tile);
				}
			}
		}
	}

	// ============================================================
	// Weeds（移植自原版 Weeds pass）
	// ============================================================

	private void GenerateWeeds(ChunkData chunk, ChunkCoord coord, ChunkGeometry geometry)
	{
		int chunkStartY = geometry.GetChunkStartY(coord);
		long chunkStartX = geometry.GetChunkStartX(coord);

		for (int x = 0; x < geometry.Width; x++)
		{
			for (int y = 1; y < geometry.Height; y++)
			{
				TileSnapshot below = chunk[x, y];
				TileSnapshot above = chunk[x, y - 1];

				if (!below.HasTile || above.HasTile)
				{
					continue;
				}

				long hashInput = (chunkStartX + x) * 100003 + (chunkStartY + y);
				if (Hash(hashInput, 2000) % 5 >= 3)
				{
					continue;
				}

				if (below.TileType == TileGrass)
				{
					TileSnapshot weed = new()
					{
						HasTile = true,
						TileType = TileWeed,
						FrameX = (short)(Hash(hashInput, 2001) % 6 * 18),
						FrameY = -1
					};
					chunk.SetTileWithoutDirty(x, y - 1, weed);
				}
				else if (below.TileType == TileCorruptGrass)
				{
					TileSnapshot weed = new()
					{
						HasTile = true,
						TileType = TileCorruptWeed,
						FrameX = -1,
						FrameY = -1
					};
					chunk.SetTileWithoutDirty(x, y - 1, weed);
				}
				else if (below.TileType == TileCrimsonGrass)
				{
					TileSnapshot weed = new()
					{
						HasTile = true,
						TileType = TileCrimsonWeed,
						FrameX = -1,
						FrameY = -1
					};
					chunk.SetTileWithoutDirty(x, y - 1, weed);
				}
				else if (below.TileType == TileJungleGrass)
				{
					TileSnapshot weed = new()
					{
						HasTile = true,
						TileType = TileJunglePlants,
						FrameX = -1,
						FrameY = -1
					};
					chunk.SetTileWithoutDirty(x, y - 1, weed);
				}
			}
		}
	}

	// ============================================================
	// Flowers（移植自原版 Flowers pass）
	// ============================================================

	private void GenerateFlowers(ChunkData chunk, ChunkCoord coord, ChunkGeometry geometry)
	{
		int chunkStartY = geometry.GetChunkStartY(coord);
		long chunkStartX = geometry.GetChunkStartX(coord);

		int flowerClusterCount = (int)(geometry.Width * 0.004);
		for (int i = 0; i < flowerClusterCount; i++)
		{
			int cx = HashRange(coord.X * 15000 + i, 2100, 2, geometry.Width - 2);
			int radius = HashRange(coord.X * 15000 + i, 2101, 8, 20);

			int flowerStyle = HashRange(coord.X * 15000 + i, 2102, 0, 7);

			for (int dx = -radius; dx <= radius; dx++)
			{
				int px = cx + dx;
				if (px < 0 || px >= geometry.Width)
				{
					continue;
				}

				for (int y = 1; y < geometry.Height; y++)
				{
					TileSnapshot tile = chunk[px, y];
					if (tile.HasTile && tile.TileType == TileWeed)
					{
						long fHash = (px + chunkStartX) * 31 + (y + chunkStartY) + i;
						if (Hash(fHash, 2103) % 3 != 0)
						{
							tile.TileType = 73;
							tile.FrameX = (short)((21 + flowerStyle * 3 + Hash(fHash, 2104) % 3) * 18);
							chunk.SetTileWithoutDirty(px, y, tile);
						}
					}
				}
			}
		}
	}

	// ============================================================
	// Vines（移植自原版 Vines pass）
	// ============================================================

	private void GenerateVines(ChunkData chunk, ChunkCoord coord, ChunkGeometry geometry)
	{
		int chunkStartY = geometry.GetChunkStartY(coord);
		long chunkStartX = geometry.GetChunkStartX(coord);

		for (int x = 0; x < geometry.Width; x++)
		{
			long globalX = chunkStartX + x;

			for (int y = 0; y < geometry.Height - 1; y++)
			{
				TileSnapshot tile = chunk[x, y];
				if (!tile.HasTile)
				{
					continue;
				}

				ushort vineType = 0;
				if (tile.TileType == TileGrass || tile.TileType == TileSnowBlock)
				{
					vineType = TileVine;
				}
				else if (tile.TileType == TileJungleGrass)
				{
					vineType = TileJungleVine;
				}
				else if (tile.TileType == TileMushroomGrass)
				{
					vineType = TileMushroomVine;
				}
				else if (tile.TileType == TileCorruptGrass)
				{
					vineType = TileCorruptVine;
				}

				if (vineType == 0)
				{
					continue;
				}

				long hashInput = (globalX) * 100003 + (chunkStartY + y);
				if (Hash(hashInput, 2200) % 5 >= 3)
				{
					continue;
				}

				int vineLength = HashRange(hashInput, 2201, 1, 10);

				for (int vy = 1; vy <= vineLength && y + vy < geometry.Height; vy++)
				{
					TileSnapshot below = chunk[x, y + vy];
					if (below.HasTile)
					{
						break;
					}

					TileSnapshot vine = new()
					{
						HasTile = true,
						TileType = vineType,
						FrameX = -1,
						FrameY = -1
					};
					chunk.SetTileWithoutDirty(x, y + vy, vine);
				}
			}
		}
	}

	// ============================================================
	// Glowing Mushrooms and Jungle Plants（移植自原版同名 pass）
	// ============================================================

	private void GenerateGlowingMushroomsAndJunglePlants(ChunkData chunk, ChunkCoord coord, ChunkGeometry geometry)
	{
		int chunkStartY = geometry.GetChunkStartY(coord);
		long chunkStartX = geometry.GetChunkStartX(coord);

		// 发光蘑菇：在蘑菇草地上放置
		for (int x = 0; x < geometry.Width; x++)
		{
			for (int y = 1; y < geometry.Height; y++)
			{
				TileSnapshot below = chunk[x, y];
				TileSnapshot above = chunk[x, y - 1];

				if (!below.HasTile || above.HasTile)
				{
					continue;
				}

				if (below.TileType == TileMushroomGrass)
				{
					long gHash = (x + chunkStartX) * 31 + (y + chunkStartY);
					if (Hash(gHash, 2400) % 3 == 0)
					{
						TileSnapshot shroom = new()
						{
							HasTile = true,
							TileType = TileGlowingMushroom,
							FrameX = -1,
							FrameY = -1
						};
						chunk.SetTileWithoutDirty(x, y - 1, shroom);
					}
				}
			}
		}
	}

	// ============================================================
	// Mushrooms（移植自原版 Mushrooms pass）
	// ============================================================

	private void GenerateMushrooms(ChunkData chunk, ChunkCoord coord, ChunkGeometry geometry)
	{
		int chunkStartY = geometry.GetChunkStartY(coord);
		long chunkStartX = geometry.GetChunkStartX(coord);

		int mushroomClusterCount = (int)(geometry.Width * 0.002);
		for (int i = 0; i < mushroomClusterCount; i++)
		{
			int cx = HashRange(coord.X * 16000 + i, 2300, 2, geometry.Width - 2);
			int radius = HashRange(coord.X * 16000 + i, 2301, 4, 10);

			for (int dx = -radius; dx <= radius; dx++)
			{
				int px = cx + dx;
				if (px < 0 || px >= geometry.Width)
				{
					continue;
				}

				for (int y = 1; y < geometry.Height; y++)
				{
					TileSnapshot below = chunk[px, y];
					TileSnapshot above = chunk[px, y - 1];

					if (!below.HasTile || above.HasTile)
					{
						continue;
					}

					if (below.TileType == TileGrass)
					{
						long mHash = (px + chunkStartX) * 31 + (y + chunkStartY) + i;
						if (Hash(mHash, 2302) % 3 == 0)
						{
							TileSnapshot shroom = new()
							{
								HasTile = true,
								TileType = TileMushroom,
								FrameX = -1,
								FrameY = -1
							};
							chunk.SetTileWithoutDirty(px, y - 1, shroom);
						}
					}
				}
			}
		}
	}

	// ============================================================
	// Gems（移植自原版 Gems pass）
	// ============================================================

	private void GenerateGems(ChunkData chunk, ChunkCoord coord, ChunkGeometry geometry)
	{
		int chunkStartY = geometry.GetChunkStartY(coord);

		ushort[] gemTypes = { TileAmethyst, TileTopaz, TileSapphire, TileEmerald, TileRuby, TileDiamond };
		double[] gemDensities = { 0.00005, 0.000017, 0.000042, 0.000075, 0.000083, 0.000008 };

		for (int g = 0; g < gemTypes.Length; g++)
		{
			int count = (int)(geometry.Width * geometry.Height * gemDensities[g]);
			if (count < 1) count = 1;

			for (int i = 0; i < count; i++)
			{
				int cx = HashRange(coord.X * 17000 + g * 1000 + i, 2500 + g, 0, geometry.Width);
				int cy = HashRange(coord.X * 17000 + g * 1000 + i, 2501 + g, 0, geometry.Height);
				int globalY = chunkStartY + cy;

				if (globalY < (int)_worldSurfaceBase)
				{
					continue;
				}

				if (cy >= 0 && cy < geometry.Height && chunk[cx, cy].TileType == TileStone)
				{
					int strength = HashRange(coord.X * 17000 + g * 1000 + i, 2502 + g, 2, 6);
					int steps = HashRange(coord.X * 17000 + g * 1000 + i, 2503 + g, 3, 7);
					ApplyTileRunner(chunk, cx, cy, strength, steps, gemTypes[g], geometry);
				}
			}
		}
	}

	// ============================================================
	// Moss（移植自原版 Moss pass）
	// ============================================================

	private void GenerateMoss(ChunkData chunk, ChunkCoord coord, ChunkGeometry geometry)
	{
		int chunkStartY = geometry.GetChunkStartY(coord);

		ushort[] mossTypes = { TileMossGreen, TileMossBrown, TileMossRed, TileMossBlue, TileMossPurple };
		int mossCount = (int)(geometry.Width * geometry.Height * 0.0003);

		for (int i = 0; i < mossCount; i++)
		{
			int cx = HashRange(coord.X * 18000 + i, 2600, 0, geometry.Width);
			int cy = HashRange(coord.X * 18000 + i, 2601, 0, geometry.Height);
			int globalY = chunkStartY + cy;

			if (globalY < (int)_rockLayerBase)
			{
				continue;
			}

			if (cx < 1 || cx >= geometry.Width - 1 || cy < 1 || cy >= geometry.Height - 1)
			{
				continue;
			}

			TileSnapshot tile = chunk[cx, cy];
			if (tile.TileType != TileStone || !tile.HasTile)
			{
				continue;
			}

			bool exposed = !chunk[cx - 1, cy].HasTile || !chunk[cx + 1, cy].HasTile ||
						   !chunk[cx, cy - 1].HasTile || !chunk[cx, cy + 1].HasTile;
			if (!exposed)
			{
				continue;
			}

			int mossIdx = Hash(coord.X * 18000 + i, 2602) % mossTypes.Length;

			int mossRadius = HashRange(coord.X * 18000 + i, 2603, 1, 4);
			for (int dx = -mossRadius; dx <= mossRadius; dx++)
			{
				for (int dy = -mossRadius; dy <= mossRadius; dy++)
				{
					if (dx * dx + dy * dy > mossRadius * mossRadius)
					{
						continue;
					}

					int px = cx + dx;
					int py = cy + dy;
					if (px < 0 || px >= geometry.Width || py < 0 || py >= geometry.Height)
					{
						continue;
					}

					TileSnapshot mossTile = chunk[px, py];
					if (mossTile.HasTile && mossTile.TileType == TileStone)
					{
						bool mossExposed = (px > 0 && !chunk[px - 1, py].HasTile) ||
										   (px < geometry.Width - 1 && !chunk[px + 1, py].HasTile) ||
										   (py > 0 && !chunk[px, py - 1].HasTile) ||
										   (py < geometry.Height - 1 && !chunk[px, py + 1].HasTile);
						if (mossExposed)
						{
							mossTile.TileType = mossTypes[mossIdx];
							chunk.SetTileWithoutDirty(px, py, mossTile);
						}
					}
				}
			}
		}
	}

	// ============================================================
	// Lakes（移植自原版 Lakes pass）
	// ============================================================

	private void GenerateLiquids(ChunkData chunk, ChunkCoord coord, ChunkGeometry geometry)
	{
		int chunkStartY = geometry.GetChunkStartY(coord);
		long chunkStartX = geometry.GetChunkStartX(coord);
		int maxY = chunkStartY + geometry.Height;

		// 计算水线和岩浆线
		int waterLine = (int)((int)_rockLayerBase + maxY) / 2;
		int lavaLine = waterLine + HashRange(_seed, 2700, 50, 80);

		// --- 地下水池 ---
		// 原版 Lakes pass：在地表以下生成水池。
		int lakeCount = (int)(geometry.Width * geometry.Height * 0.00005);
		for (int i = 0; i < lakeCount; i++)
		{
			int cx = HashRange(coord.X * 19000 + i, 2710, 0, geometry.Width);
			int cy = HashRange(coord.X * 19000 + i, 2711, 0, geometry.Height);
			int globalY = chunkStartY + cy;

			// 水池在 worldSurface 到 rockLayer 之间
			if (globalY < (int)_worldSurfaceBase || globalY > (int)_rockLayerBase)
			{
				continue;
			}

			// 用 TileRunner 挖空一个区域，然后填充水
			int strength = HashRange(coord.X * 19000 + i, 2712, 8, 20);
			int steps = HashRange(coord.X * 19000 + i, 2713, 10, 40);

			// 先挖空
			ApplyTileRunner(chunk, cx, cy, strength, steps, -1, geometry);

			// 然后填充水（在挖空区域内放置水）
			int waterRadius = strength / 2;
			for (int dx = -waterRadius; dx <= waterRadius; dx++)
			{
				for (int dy = -waterRadius; dy <= waterRadius; dy++)
				{
					if (dx * dx + dy * dy > waterRadius * waterRadius)
					{
						continue;
					}

					int px = cx + dx;
					int py = cy + dy;
					if (px < 0 || px >= geometry.Width || py < 0 || py >= geometry.Height)
					{
						continue;
					}

					TileSnapshot tile = chunk[px, py];
					if (!tile.HasTile && tile.LiquidAmount == 0)
					{
						tile.LiquidAmount = 255;
						tile.LiquidKind = LiquidKind.Water;
						chunk.SetTileWithoutDirty(px, py, tile);
					}
				}
			}
		}

		// --- 岩浆池 ---
		// 原版逻辑：在岩浆线以下填充岩浆。
		// 简化实现：在深层洞穴中放置岩浆池。
		int lavaPoolCount = (int)(geometry.Width * geometry.Height * 0.00002);
		for (int i = 0; i < lavaPoolCount; i++)
		{
			int cx = HashRange(coord.X * 20000 + i, 2720, 0, geometry.Width);
			int cy = HashRange(coord.X * 20000 + i, 2721, 0, geometry.Height);
			int globalY = chunkStartY + cy;

			// 岩浆池在 lavaLine 以下
			if (globalY < lavaLine)
			{
				continue;
			}

			// 挖空并填充岩浆
			int strength = HashRange(coord.X * 20000 + i, 2722, 6, 15);
			int steps = HashRange(coord.X * 20000 + i, 2723, 5, 25);

			ApplyTileRunner(chunk, cx, cy, strength, steps, -1, geometry);

			int lavaRadius = strength / 2;
			for (int dx = -lavaRadius; dx <= lavaRadius; dx++)
			{
				for (int dy = -lavaRadius; dy <= lavaRadius; dy++)
				{
					if (dx * dx + dy * dy > lavaRadius * lavaRadius)
					{
						continue;
					}

					int px = cx + dx;
					int py = cy + dy;
					if (px < 0 || px >= geometry.Width || py < 0 || py >= geometry.Height)
					{
						continue;
					}

					TileSnapshot tile = chunk[px, py];
					if (!tile.HasTile && tile.LiquidAmount == 0)
					{
						tile.LiquidAmount = 255;
						tile.LiquidKind = LiquidKind.Lava;
						chunk.SetTileWithoutDirty(px, py, tile);
					}
				}
			}
		}

		// --- 洞穴内零散水体 ---
		// 原版中 type == -2 的 TileRunner 已经在洞穴生成时处理了水洞穴，
		// 这里补充：在岩浆线以下的空穴中填充岩浆。
		if (chunkStartY + geometry.Height > lavaLine)
		{
			for (int x = 0; x < geometry.Width; x++)
			{
				for (int y = 0; y < geometry.Height; y++)
				{
					int globalY = chunkStartY + y;
					if (globalY < lavaLine)
					{
						continue;
					}

					TileSnapshot tile = chunk[x, y];
					// 在岩浆线以下的空穴中，如果下方有实心图格，填充岩浆
					if (!tile.HasTile && tile.LiquidAmount == 0)
					{
						// 检查下方是否有实心图格
						bool hasFloor = y + 1 < geometry.Height && chunk[x, y + 1].HasTile;
						if (hasFloor)
						{
							tile.LiquidAmount = 255;
							tile.LiquidKind = LiquidKind.Lava;
							chunk.SetTileWithoutDirty(x, y, tile);
						}
					}
				}
			}
		}
	}

	// ============================================================
	// Underworld（移植自原版 Underworld pass）
	// ============================================================

	/// <summary>
	/// 生成地狱层。
	/// 移植自原版 Underworld pass：底部 200 格为地狱，
	/// 由灰烬、黑曜石、狱石组成，底部有岩浆海。
	/// </summary>
	private void GenerateUnderworld(ChunkData chunk, ChunkCoord coord, ChunkGeometry geometry)
	{
		int chunkStartY = geometry.GetChunkStartY(coord);
		int maxY = chunkStartY + geometry.Height;

		// 地狱层开始 Y 坐标（世界底部 200 格）
		int underworldTop = _maxTilesY - 200;

		// 岩浆海顶部（地狱底部 50 格）
		int lavaSeaTop = _maxTilesY - 50;

		if (maxY <= underworldTop)
		{
			return; // chunk 不在地狱层范围内
		}

		long chunkStartX = geometry.GetChunkStartX(coord);

		for (int x = 0; x < geometry.Width; x++)
		{
			long globalX = chunkStartX + x;

			for (int y = 0; y < geometry.Height; y++)
			{
				int globalY = chunkStartY + y;
				if (globalY < underworldTop)
				{
					continue;
				}

				TileSnapshot tile = chunk[x, y];

				if (globalY >= lavaSeaTop)
				{
					// 岩浆海：底部填充岩浆
					if (!tile.HasTile)
					{
						tile.LiquidAmount = 255;
						tile.LiquidKind = LiquidKind.Lava;
						tile.WallType = WallHellUnsafe;
						chunk.SetTileWithoutDirty(x, y, tile);
					}
					else
					{
						// 实心图格也设地狱墙
						tile.WallType = WallHellUnsafe;
						chunk.SetTileWithoutDirty(x, y, tile);
					}
				}
				else
				{
					// 地狱层：灰烬为主，随机狱石和黑曜石
					// 地狱层地表轮廓：用噪声生成起伏
					double hellSurface = GetHellSurface(globalX);

					if (globalY < (int)hellSurface)
					{
						// 地狱层上方的空腔
						if (tile.HasTile)
						{
							// 保留已有的洞穴结构，但替换为地狱材质
						}
						tile.WallType = WallHellUnsafe;
						chunk.SetTileWithoutDirty(x, y, tile);
					}
					else
					{
						// 地狱层实心区域
						// 确定性随机决定图格类型
						long hHash = globalX * 100003 + globalY;
						int roll = Hash(hHash, 2800) % 100;

						ushort tileType;
						if (roll < 75)
						{
							tileType = TileAsh; // 75% 灰烬
						}
						else if (roll < 90)
						{
							tileType = TileHellstone; // 15% 狱石
						}
						else
						{
							tileType = TileObsidian; // 10% 黑曜石
						}

						tile.HasTile = true;
						tile.TileType = tileType;
						tile.FrameX = -1;
						tile.FrameY = -1;
						tile.WallType = WallHellUnsafe;
						chunk.SetTileWithoutDirty(x, y, tile);
					}
				}
			}
		}

		// 地狱层洞穴：用 TileRunner 挖空一些通道
		int hellCaveCount = (int)(geometry.Width * 0.02);
		for (int i = 0; i < hellCaveCount; i++)
		{
			int cx = HashRange(coord.X * 21000 + i, 2810, 0, geometry.Width);
			int cy = HashRange(coord.X * 21000 + i, 2811, 0, geometry.Height);
			int globalY = chunkStartY + cy;

			if (globalY < underworldTop || globalY >= lavaSeaTop)
			{
				continue;
			}

			int strength = HashRange(coord.X * 21000 + i, 2812, 4, 12);
			int steps = HashRange(coord.X * 21000 + i, 2813, 10, 50);
			ApplyTileRunner(chunk, cx, cy, strength, steps, -1, geometry);
		}

		// 狱石矿脉：在灰烬中放置更大的狱石簇
		int hellstoneCount = (int)(geometry.Width * geometry.Height * 0.0003);
		for (int i = 0; i < hellstoneCount; i++)
		{
			int cx = HashRange(coord.X * 22000 + i, 2820, 0, geometry.Width);
			int cy = HashRange(coord.X * 22000 + i, 2821, 0, geometry.Height);
			int globalY = chunkStartY + cy;

			if (globalY < underworldTop || globalY >= lavaSeaTop)
			{
				continue;
			}

			int strength = HashRange(coord.X * 22000 + i, 2822, 3, 8);
			int steps = HashRange(coord.X * 22000 + i, 2823, 5, 20);
			ApplyTileRunner(chunk, cx, cy, strength, steps, TileHellstone, geometry);
		}
	}

	/// <summary>
	/// 获取地狱层地表高度。
	/// 用确定性噪声生成起伏，模拟原版地狱层的锯齿状轮廓。
	/// </summary>
	internal double GetHellSurface(long globalX)
	{
		int underworldTop = _maxTilesY - 200;
		// 基础高度：地狱层顶部 + 40
		double surface = underworldTop + 40;

		// 添加低频起伏
		surface += Math.Sin(globalX * 0.02 + Hash(globalX, 2900) * 0.001) * 15;
		// 添加高频细节
		surface += Math.Sin(globalX * 0.1 + Hash(globalX, 2901) * 0.01) * 5;

		return surface;
	}

	// ============================================================
	// 地下装饰（移植自原版 Webs / Pots / Statues pass）
	// ============================================================

	// ============================================================
	// Webs（移植自原版 Webs pass）
	// ============================================================

	private void GenerateWebs(ChunkData chunk, ChunkCoord coord, ChunkGeometry geometry)
	{
		int chunkStartY = geometry.GetChunkStartY(coord);

		int webCount = (int)(geometry.Width * geometry.Height * 0.0006);
		for (int i = 0; i < webCount; i++)
		{
			int cx = HashRange(coord.X * 23000 + i, 3000, 0, geometry.Width);
			int cy = HashRange(coord.X * 23000 + i, 3001, 0, geometry.Height);
			int globalY = chunkStartY + cy;

			if (globalY < (int)_worldSurfaceBase)
			{
				continue;
			}

			TileSnapshot tile = chunk[cx, cy];
			if (tile.HasTile || tile.WallType == 0)
			{
				continue;
			}

			int strength = HashRange(coord.X * 23000 + i, 3003, 4, 11);
			int steps = HashRange(coord.X * 23000 + i, 3004, 2, 4);
			ApplyTileRunner(chunk, cx, cy, strength, steps, TileWeb, geometry, addTile: true, overRide: false);
		}
	}

	// ============================================================
	// Pots（移植自原版 Pots pass）
	// ============================================================

	private void GeneratePots(ChunkData chunk, ChunkCoord coord, ChunkGeometry geometry)
	{
		int chunkStartY = geometry.GetChunkStartY(coord);

		int potCount = (int)(geometry.Width * geometry.Height * 0.0008);
		for (int i = 0; i < potCount; i++)
		{
			int px = HashRange(coord.X * 24000 + i, 3100, 1, geometry.Width - 1);
			int startY = HashRange(coord.X * 24000 + i, 3101, 0, geometry.Height);

			int globalY = chunkStartY + startY;
			if (globalY < (int)_worldSurfaceBase)
			{
				continue;
			}

			int floorY = -1;
			for (int y = startY; y < geometry.Height - 1; y++)
			{
				if (chunk[px, y].HasTile && chunk[px, y + 1].HasTile)
				{
					if (y > 0 && !chunk[px, y - 1].HasTile)
					{
						floorY = y;
					}
					break;
				}
			}

			if (floorY <= 0)
			{
				continue;
			}

			TileSnapshot aboveFloor = chunk[px, floorY - 1];
			int aboveGlobalY = chunkStartY + floorY - 1;
			if (aboveGlobalY <= (int)_worldSurfaceBase && aboveFloor.WallType == 0)
			{
				continue;
			}

			int style = Hash(coord.X * 24000 + i, 3102) % 4;

			ushort floorType = chunk[px, floorY].TileType;
			if (floorType == TileSnowBlock || floorType == TileIceBlock)
			{
				style = Hash(coord.X * 24000 + i, 3103) % 3 + 4;
			}
			else if (floorType == TileJungleGrass)
			{
				style = Hash(coord.X * 24000 + i, 3104) % 3 + 7;
			}
			else if (floorType == TileObsidian)
			{
				style = Hash(coord.X * 24000 + i, 3105) % 3 + 28;
			}
			else if (aboveGlobalY > _maxTilesY - 200)
			{
				style = Hash(coord.X * 24000 + i, 3106) % 3 + 13;
			}

			TileSnapshot pot = new()
			{
				HasTile = true,
				TileType = TilePot,
				FrameX = (short)(style * 18),
				FrameY = 0
			};
			chunk.SetTileWithoutDirty(px, floorY - 1, pot);
		}
	}

	// ============================================================
	// Statues（移植自原版 Statues pass）
	// ============================================================

	private void GenerateStatues(ChunkData chunk, ChunkCoord coord, ChunkGeometry geometry)
	{
		int chunkStartY = geometry.GetChunkStartY(coord);

		int statueCount = (int)(geometry.Width / 7.0);
		for (int i = 0; i < statueCount; i++)
		{
			int sx = HashRange(coord.X * 25000 + i, 3200, 2, geometry.Width - 2);
			int startY = HashRange(coord.X * 25000 + i, 3201, 0, geometry.Height);
			int globalY = chunkStartY + startY;

			int minY = (int)((_worldSurfaceBase * 2 + _rockLayerBase) / 3);
			if (globalY < minY || globalY > _maxTilesY - 300)
			{
				continue;
			}

			int floorY = -1;
			for (int y = startY; y < geometry.Height - 1; y++)
			{
				if (chunk[sx, y].HasTile)
				{
					if (y > 0 && !chunk[sx, y - 1].HasTile)
					{
						floorY = y;
					}
					break;
				}
			}

			if (floorY <= 1)
			{
				continue;
			}

			if (chunk[sx, floorY - 1].HasTile || chunk[sx, floorY - 2].HasTile)
			{
				continue;
			}

			TileSnapshot posTile = chunk[sx, floorY - 1];
			int posGlobalY = chunkStartY + floorY - 1;
			if (posGlobalY <= (int)_worldSurfaceBase && posTile.WallType == 0)
			{
				continue;
			}

			int statueStyle = Hash(coord.X * 25000 + i, 3202) % 10;

			TileSnapshot statueBottom = new()
			{
				HasTile = true,
				TileType = TileStatue,
				FrameX = (short)(statueStyle * 18),
				FrameY = 0
			};
			TileSnapshot statueTop = new()
			{
				HasTile = true,
				TileType = TileStatue,
				FrameX = (short)(statueStyle * 18),
				FrameY = 18
			};
			chunk.SetTileWithoutDirty(sx, floorY - 1, statueBottom);
			chunk.SetTileWithoutDirty(sx, floorY - 2, statueTop);
		}
	}

	// ============================================================
	// Planting Trees（移植自原版 Planting Trees pass）
	// 生成树木和仙人掌。
	// 移植自原版 AddTrees + GrowTree，以及 Cactus, Palm Trees, & Coral pass。
	//
	/// 原版 AddTrees 逻辑：
	///   for i = 1 to maxTilesX-1:
	///     for j = 20 to worldSurface:
	///       if tile[i,j].type == 2: GrowTree(i, j)
	///     if genRand.Next(3)==0: i++  (跳过列)
	///     if genRand.Next(4)==0: i++  (跳过列)
	/// 
	/// GrowTree 入口条件：
	///   tile.nactive() && !halfBrick() && slope()==0
	///   && IsTileTypeFitForTree(type)
	///   && (wall==0 || DefaultTreeWallTest(wall))
	///   && (leftFit || rightFit)
	///   && liquid==0 (上方3格)
	/// </summary>
	private void GenerateTrees(ChunkData chunk, ChunkCoord coord, ChunkGeometry geometry)
	{
		int chunkStartY = geometry.GetChunkStartY(coord);
		long chunkStartX = geometry.GetChunkStartX(coord);

		// 普通树木（移植自原版 AddTrees + GrowTree）
		for (int x = 1; x < geometry.Width - 1; x++)
		{
			long globalX = chunkStartX + x;
			double surface = GetWorldSurface(globalX);
			int surfaceY = (int)surface;
			int localSurfaceY = surfaceY - chunkStartY;

			int startY = Math.Max(1, 20 - chunkStartY);
			int endY = Math.Min(geometry.Height - 1, localSurfaceY + 1);

			for (int y = startY; y < endY; y++)
			{
				TileSnapshot tile = chunk[x, y];
				if (!tile.HasTile)
				{
					continue;
				}

				if (!IsTileTypeFitForTree(tile.TileType))
				{
					continue;
				}

				ushort aboveWall = y > 0 ? chunk[x, y - 1].WallType : (ushort)0;
				if (aboveWall != 0 && !DefaultTreeWallTest(aboveWall))
				{
					continue;
				}

				bool leftFit = x > 0 && chunk[x - 1, y].HasTile &&
							   IsTileTypeFitForTree(chunk[x - 1, y].TileType);
				bool rightFit = x < geometry.Width - 1 && chunk[x + 1, y].HasTile &&
								IsTileTypeFitForTree(chunk[x + 1, y].TileType);
				if (!leftFit && !rightFit)
				{
					continue;
				}

				if (y > 0 && chunk[x, y - 1].LiquidAmount > 0)
				{
					continue;
				}
				if (x > 0 && y > 0 && chunk[x - 1, y - 1].LiquidAmount > 0)
				{
					continue;
				}
				if (x < geometry.Width - 1 && y > 0 && chunk[x + 1, y - 1].LiquidAmount > 0)
				{
					continue;
				}

				long treeHash = globalX * 100003 + (chunkStartY + y);

				ushort groundType = tile.TileType;
				bool isJungle = groundType == TileJungleGrass;

				int treeHeight = HashRange(treeHash, 3301, 5, 17);
				int totalHeight = treeHeight + 4;
				if (isJungle)
				{
					totalHeight += 5;
				}

				if (y - totalHeight < 0)
				{
					continue;
				}

				bool hasSpace = true;
				{
					int esx = x - 2, eex = x + 2;
					int esy = y - totalHeight, eey = y - 1;
					if (esx < 0 || eex >= geometry.Width || esy < 0)
					{
						hasSpace = false;
					}
					else
					{
						for (int ei = esx; ei <= eex && hasSpace; ei++)
						{
							for (int ej = esy; ej <= eey && hasSpace; ej++)
							{
								if (chunk[ei, ej].HasTile && chunk[ei, ej].TileType != TileTree)
								{
									hasSpace = false;
								}
							}
						}
					}
				}
				if (hasSpace && groundType == 70)
				{
					for (int ei = x - 1; ei <= x + 1 && hasSpace; ei++)
					{
						for (int ej = y - 2; ej <= y - 1 && hasSpace; ej++)
						{
							if (ei >= 0 && ei < geometry.Width && ej >= 0 && ej < geometry.Height)
							{
								if (chunk[ei, ej].HasTile && chunk[ei, ej].TileType != TileTree)
								{
									hasSpace = false;
								}
							}
						}
					}
				}
				if (!hasSpace)
				{
					continue;
				}

				PlaceTree(chunk, x, y, treeHeight, treeHash, isJungle, geometry);

				if (Hash(treeHash, 3302) % 3 == 0)
				{
					x++;
				}
				if (Hash(treeHash, 3303) % 4 == 0)
				{
					x++;
				}
			}
		}
	}

	// ============================================================
	// Jungle Trees（移植自原版 Jungle Trees pass）
	// ============================================================

	private void GenerateJungleTrees(ChunkData chunk, ChunkCoord coord, ChunkGeometry geometry)
	{
		// 原版 Jungle Trees pass 在丛林区域额外种植大型丛林树。
		// 当前 GenerateTrees 中已处理丛林草上的树（isJungle=true 时高度+5），
		// 此 pass 作为扩展点保留，后续可添加丛林专属大树逻辑。
	}

	// ============================================================
	// Cactus, Palm Trees, & Coral（移植自原版同名 pass）
	// ============================================================

	private void GenerateCactusAndCoral(ChunkData chunk, ChunkCoord coord, ChunkGeometry geometry)
	{
		int chunkStartY = geometry.GetChunkStartY(coord);
		long chunkStartX = geometry.GetChunkStartX(coord);

		// 仙人掌（Desert）
		for (int x = 1; x < geometry.Width - 1; x++)
		{
			long globalX = chunkStartX + x;
			BiomeType biome = GetBiome(globalX);

			if (biome != BiomeType.Desert)
			{
				continue;
			}

			double surface = GetWorldSurface(globalX);
			int localSurfaceY = (int)surface - chunkStartY;

			if (localSurfaceY < 2 || localSurfaceY >= geometry.Height - 1)
			{
				continue;
			}

			int sandY = -1;
			for (int dy = -5; dy <= 5; dy++)
			{
				int checkY = localSurfaceY + dy;
				if (checkY < 1 || checkY >= geometry.Height - 1)
				{
					continue;
				}
				if (chunk[x, checkY].TileType == TileSand && !chunk[x, checkY - 1].HasTile &&
					chunk[x, checkY - 1].WallType == 0)
				{
					sandY = checkY;
					break;
				}
			}

			if (sandY < 0)
			{
				continue;
			}

			long cactusHash = globalX * 100003 + (chunkStartY + sandY);
			if (Hash(cactusHash, 3400) % 8 != 0)
			{
				continue;
			}

			int cactusHeight = HashRange(cactusHash, 3401, 2, 6);
			if (sandY - cactusHeight < 1)
			{
				continue;
			}

			for (int dy = 1; dy <= cactusHeight; dy++)
			{
				int cy = sandY - dy;
				TileSnapshot cactus = new()
				{
					HasTile = true,
					TileType = TileCactus,
					FrameX = -1,
					FrameY = -1
				};
				chunk.SetTileWithoutDirty(x, cy, cactus);
			}
		}

		// 棕榈树（移植自原版 GrowPalmTree）
		for (int x = 1; x < geometry.Width - 1; x++)
		{
			long globalX = chunkStartX + x;
			BiomeType biome = GetBiome(globalX);

			if (biome != BiomeType.Desert && biome != BiomeType.Forest)
			{
				continue;
			}

			double surface = GetWorldSurface(globalX);
			int localSurfaceY = (int)surface - chunkStartY;

			if (localSurfaceY < 2 || localSurfaceY >= geometry.Height - 1)
			{
				continue;
			}

			int sandY = -1;
			for (int dy = -5; dy <= 5; dy++)
			{
				int checkY = localSurfaceY + dy;
				if (checkY < 1 || checkY >= geometry.Height - 1)
				{
					continue;
				}
				if ((chunk[x, checkY].TileType == TileSand || chunk[x, checkY].TileType == 234 ||
					 chunk[x, checkY].TileType == 116 || chunk[x, checkY].TileType == 112) &&
					!chunk[x, checkY - 1].HasTile && chunk[x, checkY - 1].WallType == 0 &&
					chunk[x, checkY - 1].LiquidAmount == 0)
				{
					sandY = checkY;
					break;
				}
			}

			if (sandY < 0)
			{
				continue;
			}

			long palmHash = globalX * 100003 + (chunkStartY + sandY);
			if (Hash(palmHash, 3500) % 15 != 0)
			{
				continue;
			}

			int palmHeight = HashRange(palmHash, 3501, 10, 21);
			if (sandY - palmHeight < 1)
			{
				continue;
			}

			int bendTarget = (Hash(palmHash, 3502) % 17 - 8) * 2;
			short bendOffset = 0;

			for (int dy = 1; dy <= palmHeight; dy++)
			{
				int py = sandY - dy;
				if (py < 0) break;

				short frameX;
				short frameY;

				if (dy == 1)
				{
					frameX = 66;
					frameY = 0;
				}
				else if (dy == palmHeight)
				{
					frameX = (short)(22 * HashRange(palmHash + dy, 3503, 4, 7));
					frameY = bendOffset;
				}
				else
				{
					double progress = (double)dy / palmHeight;
					if (bendOffset != bendTarget)
					{
						if (progress >= 0.25)
						{
							short step = (short)(Math.Sign(bendTarget) * 2);
							bendOffset += step;
						}
					}
					frameX = (short)(22 * HashRange(palmHash + dy, 3504, 0, 3));
					frameY = bendOffset;
				}

				TileSnapshot palm = new()
				{
					HasTile = true,
					TileType = TilePalmTree,
					FrameX = frameX,
					FrameY = frameY
				};
				chunk.SetTileWithoutDirty(x, py, palm);
			}
		}
	}

	/// <summary>
	/// 判断图格类型是否适合种树（原版 IsTileTypeFitForTree）。
	/// 原版接受：2(草), 23(雪), 60(丛林草), 70(蘑菇草), 109, 147, 199, 477, 492, 633, 661, 662。
	/// </summary>
	private static bool IsTileTypeFitForTree(ushort tileType)
	{
		return tileType == TileGrass || tileType == TileJungleGrass ||
			   tileType == TileSnowBlock || tileType == 70 || tileType == 109 ||
			   tileType == 147 || tileType == 199 || tileType == 477 ||
			   tileType == 492 || tileType == 633 || tileType == 661 || tileType == 662;
	}

	/// <summary>
	/// 原版 DefaultTreeWallTest：wall==0 或 WallID.Sets.AllowsPlantsToGrow[wall]。
	/// AllowsPlantsToGrow 包含: 0,63,64,65,66,67,68,69,70,74,80,81,106,107,138,139,140,141,145,150,152,245,264,265,268,315,317
	/// </summary>
	private static bool DefaultTreeWallTest(ushort wallType)
	{
		if (wallType == 0)
		{
			return true;
		}
		return wallType == 63 || wallType == 64 || wallType == 65 || wallType == 66 ||
			   wallType == 67 || wallType == 68 || wallType == 69 || wallType == 70 ||
			   wallType == 74 || wallType == 80 || wallType == 81 || wallType == 106 ||
			   wallType == 107 || wallType == 138 || wallType == 139 || wallType == 140 ||
			   wallType == 141 || wallType == 145 || wallType == 150 || wallType == 152 ||
			   wallType == 245 || wallType == 264 || wallType == 265 || wallType == 268 ||
			   wallType == 315 || wallType == 317;
	}

	/// <summary>
	/// 在指定位置放置一棵树，移植自原版 WorldGen.GrowTree。
	/// 
	/// 原版 GrowTree 的 frame 编码规则（type=5）：
	/// - 主干每段有 variant(0-2) 和 branchType(0-9)
	/// - branchType 决定 frameX/frameY：
	///   0: 默认主干 frameX=0, frameY=variant*22
	///   1: 主干变体A frameX=0, frameY=66+variant*22
	///   2: 主干变体B frameX=22, frameY=variant*22
	///   3: 主干变体C frameX=44, frameY=66+variant*22
	///   4: 主干变体D frameX=22, frameY=66+variant*22
	///   5: 左分支   frameX=88, frameY=variant*22（左侧 i-1 放树叶）
	///   6: 右分支   frameX=66, frameY=66+variant*22（右侧 i+1 放树叶）
	///   7: 双分支   frameX=110, frameY=66+variant*22（两侧放树叶）
	/// - 树叶（分支侧）：
	///   左侧有叶 frameX=44, frameY=198+variant*22；无叶 frameX=66, frameY=variant*22
	///   右侧有叶 frameX=66, frameY=198+variant*22；无叶 frameX=88, frameY=66+variant*22
	/// - 树根（底部 j-1）：
	///   左根 frameX=44, frameY=132+variant*22
	///   右根 frameX=22, frameY=132+variant*22
	///   中心 frameX=0/66/88, frameY=132+variant*22
	/// - 树顶（顶部 j-num2）：
	///   有叶 frameX=22, frameY=198+variant*22
	///   无叶 frameX=0, frameY=198+variant*22
	/// </summary>
	private void PlaceTree(ChunkData chunk, int x, int groundY, int height, long hashBase,
		bool isJungle, ChunkGeometry geometry)
	{
		// 原版：j 是地面 Y，树干从 j-1 向上到 j-height
		bool hasLeftBranch = false;
		bool hasRightBranch = false;

		for (int dy = 1; dy <= height; dy++)
		{
			int ty = groundY - dy;
			long segHash = hashBase + dy * 7;

			// 原版：num4 = genRand.Next(3) — 树干变体 0-2
			int variant = Hash(segHash, 3310) % 3;

			// 原版：num5 = genRand.Next(10) — 分支类型 0-9
			// 但第一段(dy==1)和最后一段(dy==height)强制 num5=0
			int branchType;
			if (dy == 1 || dy == height)
			{
				branchType = 0;
			}
			else
			{
				branchType = Hash(segHash, 3311) % 10;
				// 原版：避免连续同侧分支
				if ((branchType == 5 || branchType == 7) && hasLeftBranch)
				{
					branchType = 0;
				}
				if ((branchType == 6 || branchType == 7) && hasRightBranch)
				{
					branchType = 0;
				}
			}

			hasLeftBranch = branchType == 5 || branchType == 7;
			hasRightBranch = branchType == 6 || branchType == 7;

			// 主干 frameX/frameY（原版 switch(num5)）
			short frameX;
			short frameY;

			switch (branchType)
			{
				case 1:
					frameX = 0;
					frameY = (short)(66 + variant * 22);
					break;
				case 2:
					frameX = 22;
					frameY = (short)(variant * 22);
					break;
				case 3:
					frameX = 44;
					frameY = (short)(66 + variant * 22);
					break;
				case 4:
					frameX = 22;
					frameY = (short)(66 + variant * 22);
					break;
				case 5:
					frameX = 88;
					frameY = (short)(variant * 22);
					break;
				case 6:
					frameX = 66;
					frameY = (short)(66 + variant * 22);
					break;
				case 7:
					frameX = 110;
					frameY = (short)(66 + variant * 22);
					break;
				default: // 0, 8, 9
					frameX = 0;
					frameY = (short)(variant * 22);
					break;
			}

			// 放置主干
			TileSnapshot trunk = new()
			{
				HasTile = true,
				TileType = TileTree,
				FrameX = frameX,
				FrameY = frameY
			};
			chunk.SetTileWithoutDirty(x, ty, trunk);

			// 放置左侧分支树叶（原版：num5==5 或 7）
			if (hasLeftBranch && x > 0)
			{
				int leafVariant = Hash(segHash, 3312) % 3;
				// 原版：genRand.Next(3) < 2 → 有叶；否则无叶
				bool hasLeaves = Hash(segHash, 3313) % 3 < 2;
				short leafFrameX, leafFrameY;
				if (hasLeaves)
				{
					leafFrameX = 44;
					leafFrameY = (short)(198 + leafVariant * 22);
				}
				else
				{
					leafFrameX = 66;
					leafFrameY = (short)(leafVariant * 22);
				}
				TileSnapshot leaf = new()
				{
					HasTile = true,
					TileType = TileTree,
					FrameX = leafFrameX,
					FrameY = leafFrameY
				};
				chunk.SetTileWithoutDirty(x - 1, ty, leaf);
			}

			// 放置右侧分支树叶（原版：num5==6 或 7）
			if (hasRightBranch && x < geometry.Width - 1)
			{
				int leafVariant = Hash(segHash, 3314) % 3;
				bool hasLeaves = Hash(segHash, 3315) % 3 < 2;
				short leafFrameX, leafFrameY;
				if (hasLeaves)
				{
					leafFrameX = 66;
					leafFrameY = (short)(198 + leafVariant * 22);
				}
				else
				{
					leafFrameX = 88;
					leafFrameY = (short)(66 + leafVariant * 22);
				}
				TileSnapshot leaf = new()
				{
					HasTile = true,
					TileType = TileTree,
					FrameX = leafFrameX,
					FrameY = leafFrameY
				};
				chunk.SetTileWithoutDirty(x + 1, ty, leaf);
			}
		}

		// --- 树根（原版：j-1 位置的底部根和中心）---
		// 原版检查左右邻居是否也是适合种树的地面
		bool leftGround = x > 0 && chunk[x - 1, groundY].HasTile &&
						  IsTileTypeFitForTree(chunk[x - 1, groundY].TileType);
		bool rightGround = x < geometry.Width - 1 && chunk[x + 1, groundY].HasTile &&
						   IsTileTypeFitForTree(chunk[x + 1, groundY].TileType);

		// 原版：num6 = genRand.Next(3)，然后根据左右地面调整
		int rootConfig = Hash(hashBase, 3316) % 3; // 0=双, 1=右, 2=左
		if (!leftGround)
		{
			if (rootConfig == 0) rootConfig = 2;
			if (rootConfig == 1) rootConfig = 3;
		}
		if (!rightGround)
		{
			if (rootConfig == 0) rootConfig = 1;
			if (rootConfig == 2) rootConfig = 3;
		}
		if (leftGround && !rightGround) rootConfig = 2;
		if (rightGround && !leftGround) rootConfig = 1;

		// 放置右根（num6==0 或 1）
		if ((rootConfig == 0 || rootConfig == 1) && x < geometry.Width - 1)
		{
			int rootVariant = Hash(hashBase, 3317) % 3;
			TileSnapshot rightRoot = new()
			{
				HasTile = true,
				TileType = TileTree,
				FrameX = 22,
				FrameY = (short)(132 + rootVariant * 22)
			};
			chunk.SetTileWithoutDirty(x + 1, groundY - 1, rightRoot);
		}

		// 放置左根（num6==0 或 2）
		if ((rootConfig == 0 || rootConfig == 2) && x > 0)
		{
			int rootVariant = Hash(hashBase, 3318) % 3;
			TileSnapshot leftRoot = new()
			{
				HasTile = true,
				TileType = TileTree,
				FrameX = 44,
				FrameY = (short)(132 + rootVariant * 22)
			};
			chunk.SetTileWithoutDirty(x - 1, groundY - 1, leftRoot);
		}

		// 中心底部（覆盖主干最底段的 frame）
		{
			int centerVariant = Hash(hashBase, 3319) % 3;
			short centerFrameX;
			switch (rootConfig)
			{
				case 0: centerFrameX = 88; break;
				case 1: centerFrameX = 0; break;
				case 2: centerFrameX = 66; break;
				default: centerFrameX = 88; break;
			}
			TileSnapshot center = new()
			{
				HasTile = true,
				TileType = TileTree,
				FrameX = centerFrameX,
				FrameY = (short)(132 + centerVariant * 22)
			};
			chunk.SetTileWithoutDirty(x, groundY - 1, center);
		}

		// --- 树顶（原版：j-num2 位置的树冠）---
		// 原版：genRand.Next(13)!=0 → 有叶；否则无叶
		{
			int topVariant = Hash(hashBase, 3320) % 3;
			bool topHasLeaves = Hash(hashBase, 3321) % 13 != 0;
			short topFrameX, topFrameY;
			if (topHasLeaves)
			{
				topFrameX = 22;
				topFrameY = (short)(198 + topVariant * 22);
			}
			else
			{
				topFrameX = 0;
				topFrameY = (short)(198 + topVariant * 22);
			}
			int topY = groundY - height;
			if (topY >= 0)
			{
				TileSnapshot top = new()
				{
					HasTile = true,
					TileType = TileTree,
					FrameX = topFrameX,
					FrameY = topFrameY
				};
				chunk.SetTileWithoutDirty(x, topY, top);
			}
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
}
