using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Newtonsoft.Json.Linq;
using Terraria;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.GameContent.Generation;
using Terraria.GameContent.NetModules;
using Terraria.ID;
using Terraria.IO;
using Terraria.Localization;
using Terraria.Map;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using Terraria.UI;
using Terraria.Utilities;
using Terraria.WorldBuilding;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.Persistence;
using TerrariaInfiniteWorld.Core.World;
using SavedOreTiers = Terraria.WorldGen.SavedOreTiers;
using StoneRectangle = System.Drawing.Rectangle;

namespace TerrariaInfiniteWorld.Core.Systems;

/// <summary>
/// 无限世界核心系统。管理滑动窗口、chunk 生成/加载/卸载/持久化、
/// 世界特征扫描、自动保存、边界控制和多人同步等全部逻辑。
/// </summary>
public sealed partial class InfiniteWorldSystem : ModSystem
{
	private const int DataVersion = 3;
	private const string SaveMagic = "TIW";
	private const int RespawnWindowPaddingTiles = 10;
	private const string TerrainVersionKey = "terrainGeneratorVersion";
	private static readonly RegionalStructureAdapter StructureAdapter = new();
	private TerrainRegionSettings? _regionSettings;
	private const string RegionSettingsKey = "terrainRegionSettings";
	private int _terrainVersion = ChunkGenerator.DefaultWorldVersion;
	/// <summary>窗口状态同步间隔（tick）。</summary>
	private const int WindowSyncIntervalTicks = 300;
	private const int PreloadRefreshTicks = 30;
	private const int LiquidCrossViewEdgePadding = 8;
	private const long UnassignedNpcSpawnLimitView = long.MinValue;
	private const string WorldSpawnGlobalXKey = "worldSpawnGlobalX";
	private const string WorldSpawnTileYKey = "worldSpawnTileY";
	/// <summary>触发重定位的最小 chunk 数，按 chunk 几何派生而非绝对图格。</summary>
	private const int RecenterThresholdChunks = 4;
	/// <summary>单次重定位位移上限的 chunk 数。</summary>
	private const int RecenterShiftChunks = 10;
	/// <summary>预加载阈值在原位预留的 chunk 数。</summary>
	private const int DynamicBoundaryPaddingChunks = 4;
	private static long[] _npcSpawnLimitViewOrigins = Array.Empty<long>();
	private static bool UsesRemoteWindowState => Main.netMode == NetmodeID.MultiplayerClient;
	private readonly ChunkGeometry _geometry = new();
	private readonly DynamicWorldBoundaryController _boundaries;
	private readonly DirtyChunkTracker _dirtyChunks = new();
	private ActiveWindow? _window;
	private IChunkStore? _store;
	private IChunkGenerator? _generator;
	/// <summary>异步生成泵。与 _generator 同生命周期，负责把阻塞生成移出主线程。</summary>
	private AsyncChunkGenerationPump? _chunkPump;
	private int _pumpStatsLogTimer;
	private readonly HashSet<ChunkCoord> _generatedChunks = new();
	private readonly PlayerChunkDemand _playerDemand;
	private readonly List<ChunkCoord> _demandSources = new();
	private bool _pendingLayoutSections;
	private int _preloadCountdown;
	private ActiveWindow? _boundaryCoverageLayout;
	private bool _initialized;
	private bool _initialDecorationPublished;
	private bool _leftEdgeGenerated;
	private bool _rightEdgeGenerated;
	private bool _lastSyncedLeftEdgeGenerated;
	private bool _lastSyncedRightEdgeGenerated;
	private int _windowSyncTimer;
	private long _layoutRevision;
	private long _receivedLayoutRevision = -1;
	private ActiveWindow? _lastSyncedLayout;
	private bool _pendingLoadedWorldChunking;
	private bool _clientIsInfiniteWorld;
	private bool _hasWorldSpawn;
	private long _worldSpawnGlobalX;
	private int _worldSpawnTileY;

	[ThreadStatic]
	private static int _modTileCheckDepth;

	[ThreadStatic]
	private static int _spawnContextDepth;

	[ThreadStatic]
	private static PlayerSpawnContext _currentSpawnContext;

	[ThreadStatic]
	private static int _currentSpawningPlayer = -1;

	private delegate void GrowCactusOrig(int i, int j);
	private delegate void GrowCactusHook(GrowCactusOrig orig, int i, int j);
	private delegate void CheckModTileOrig(int i, int j, int type);
	private delegate void CheckModTileHook(CheckModTileOrig orig, int i, int j, int type);
	private delegate void TeleportationPotionOrig(Player self);
	private delegate void TeleportationPotionHook(TeleportationPotionOrig orig, Player self);
	private delegate bool SpawnGetPositionAtWorldSpawnOrig(Player self, ref int floorX, ref int floorY);
	private delegate bool SpawnGetPositionAtWorldSpawnHook(SpawnGetPositionAtWorldSpawnOrig orig, Player self, ref int floorX, ref int floorY);
	private delegate void SpawnOrig(Player self, PlayerSpawnContext context);
	private delegate void SpawnHook(SpawnOrig orig, Player self, PlayerSpawnContext context);
	private delegate void FindSpawnOrig(Player self);
	private delegate void FindSpawnHook(FindSpawnOrig orig, Player self);
	private delegate void ChangeSpawnOrig(Player self, int x, int y);
	private delegate void ChangeSpawnHook(ChangeSpawnOrig orig, Player self, int x, int y);
	private delegate void RemoveSpawnOrig(Player self);
	private delegate void RemoveSpawnHook(RemoveSpawnOrig orig, Player self);
	private delegate void SpawnMapLayerDrawOrig(SpawnMapLayer self, ref MapOverlayDrawContext context, ref string text);
	private delegate void SpawnMapLayerDrawHook(SpawnMapLayerDrawOrig orig, SpawnMapLayer self, ref MapOverlayDrawContext context, ref string text);
	private delegate void SpawnNPCOrig();
	private delegate void SpawnNPCHook(SpawnNPCOrig orig);
	private delegate bool StructureCanPlaceOrig(StructureMap self, Rectangle area, bool[] validTiles, int padding);
	private delegate bool StructureCanPlaceHook(StructureCanPlaceOrig orig, StructureMap self, Rectangle area, bool[] validTiles, int padding);
	private delegate void HardUpdateWorldOrig(int i, int j);
	private delegate void HardUpdateWorldHook(HardUpdateWorldOrig orig, int i, int j);
	private delegate void WOFTongueOrig(Player self);
	private delegate void WOFTongueHook(WOFTongueOrig orig, Player self);
	private delegate void BroadcastLiquidsOrig(HashSet<int> changes);
	private delegate void BroadcastLiquidsHook(BroadcastLiquidsOrig orig, HashSet<int> changes);
	private delegate void LiquidUpdateOrig(Liquid self);
	private delegate void LiquidUpdateHook(LiquidUpdateOrig orig, Liquid self);

	private int RecenterThresholdTiles => RecenterThresholdChunks * _geometry.Width;

	public InfiniteWorldSystem()
	{
		_boundaries = new DynamicWorldBoundaryController(RecenterThresholdTiles);
		_playerDemand = new PlayerChunkDemand(_geometry, RecenterThresholdChunks);
	}

	internal bool IsInfiniteWorld => UsesRemoteWindowState
		? _clientIsInfiniteWorld
		: InfiniteWorldCreationSystem.IsInfiniteWorld(Main.ActiveWorldFileData);

	private delegate void WriteTagOrig(TagCompound root, Stream stream, bool compress);
	private delegate void WriteTagHook(WriteTagOrig orig, TagCompound root, Stream stream, bool compress);

	private void WriteWorldTag(WriteTagOrig orig, TagCompound root, Stream stream, bool compress)
	{
		if (compress && root.TryGet("0header", out TagCompound header) &&
			header.TryGet("modHeaders", out TagCompound headers) && headers.TryGet(FullName, out TagCompound marker) &&
			HasInfiniteWorldHeaderTag(marker))
		{
			// TagIO 逐个写入帧平面的 int。先合并小写入，再压缩同一份大端 NBT，保留 tML 的写回与回读校验。
			const int bufferSize = 64 * 1024;
			Stopwatch timer = Stopwatch.StartNew();
			using (GZipStream gzip = new(stream, CompressionLevel.Fastest, leaveOpen: true))
			using (BufferedStream buffered = new(gzip, bufferSize))
				orig(root, buffered, false);
			Mod.Logger.Debug($"[InfiniteWorld] World tag compression: {timer.ElapsedMilliseconds} ms.");
		}
		else
			orig(root, stream, compress);
	}

	public override void Load()
	{
		Mod.Logger.Debug($"LiquidData snapshot ID range: 0..{TileSnapshotAdapter.MaxLiquidType}.");
		LoadMapLighting();
		RegisterDungeonNpcHooks();
		MethodInfo? writeTag = typeof(TagIO).GetMethod(nameof(TagIO.ToStream), new[] { typeof(TagCompound), typeof(Stream), typeof(bool) });
		if (writeTag != null)
			MonoModHooks.Add(writeTag, new WriteTagHook(WriteWorldTag));
		else
			Mod.Logger.Warn("TagIO.ToStream hook unavailable. Using default world compression.");
		On_Sign.TextSign += OnSignTextChanged;
		On_WorldGen.SmashAltar += OnSmashAltar;
		On_WorldGen.OreRunner += OnOreRunner;

		MethodInfo growCactus = typeof(WorldGen).GetMethod(nameof(WorldGen.GrowCactus), BindingFlags.Public | BindingFlags.Static);
		if (growCactus == null)
		{
			Mod.Logger.Warn("Could not hook WorldGen.GrowCactus; cactus edge update protection is disabled.");
		}
		else
		{
			MonoModHooks.Add(growCactus, new GrowCactusHook(GrowCactusDetour));
		}

		MethodInfo checkModTile = typeof(TileLoader).GetMethod(nameof(TileLoader.CheckModTile), BindingFlags.Public | BindingFlags.Static);
		if (checkModTile == null)
		{
			Mod.Logger.Warn("Could not hook TileLoader.CheckModTile; mod tile frame recursion protection is disabled.");
		}
		else
		{
			MonoModHooks.Add(checkModTile, new CheckModTileHook(CheckModTileDetour));
		}

		MethodInfo teleportationPotion = typeof(Player).GetMethod(nameof(Player.TeleportationPotion), BindingFlags.Public | BindingFlags.Instance);
		if (teleportationPotion == null)
		{
			Mod.Logger.Warn("Could not hook Player.TeleportationPotion; loaded-view teleport limiting is disabled.");
		}
		else
		{
			MonoModHooks.Add(teleportationPotion, new TeleportationPotionHook(TeleportationPotionDetour));
		}

		MethodInfo spawnGetPositionAtWorldSpawn = typeof(Player).GetMethod(nameof(Player.Spawn_GetPositionAtWorldSpawn), BindingFlags.Public | BindingFlags.Instance);
		if (spawnGetPositionAtWorldSpawn == null)
		{
			Mod.Logger.Warn("Could not hook Player.Spawn_GetPositionAtWorldSpawn; infinite-world world spawn projection is disabled.");
		}
		else
		{
			MonoModHooks.Add(spawnGetPositionAtWorldSpawn, new SpawnGetPositionAtWorldSpawnHook(SpawnGetPositionAtWorldSpawnDetour));
		}

		MethodInfo findSpawn = typeof(Player).GetMethod(nameof(Player.FindSpawn), BindingFlags.Public | BindingFlags.Instance);
		if (findSpawn == null)
		{
			Mod.Logger.Warn("Could not hook Player.FindSpawn; infinite-world bed spawn projection is disabled.");
		}
		else
		{
			MonoModHooks.Add(findSpawn, new FindSpawnHook(FindSpawnDetour));
		}

		MethodInfo spawn = typeof(Player).GetMethod(nameof(Player.Spawn), BindingFlags.Public | BindingFlags.Instance);
		if (spawn == null)
		{
			Mod.Logger.Warn("Could not hook Player.Spawn; infinite-world persisted spawn projection is disabled.");
		}
		else
		{
			MonoModHooks.Add(spawn, new SpawnHook(SpawnDetour));
		}

		MethodInfo changeSpawn = typeof(Player).GetMethod(nameof(Player.ChangeSpawn), BindingFlags.Public | BindingFlags.Instance);
		if (changeSpawn == null)
		{
			Mod.Logger.Warn("Could not hook Player.ChangeSpawn; infinite-world bed spawn tracking is disabled.");
		}
		else
		{
			MonoModHooks.Add(changeSpawn, new ChangeSpawnHook(ChangeSpawnDetour));
		}

		MethodInfo removeSpawn = typeof(Player).GetMethod(nameof(Player.RemoveSpawn), BindingFlags.Public | BindingFlags.Instance);
		if (removeSpawn == null)
		{
			Mod.Logger.Warn("Could not hook Player.RemoveSpawn; infinite-world bed spawn clearing is disabled.");
		}
		else
		{
			MonoModHooks.Add(removeSpawn, new RemoveSpawnHook(RemoveSpawnDetour));
		}

		MethodInfo spawnMapLayerDraw = typeof(SpawnMapLayer).GetMethod(nameof(SpawnMapLayer.Draw), BindingFlags.Public | BindingFlags.Instance);
		if (spawnMapLayerDraw == null)
		{
			Mod.Logger.Warn("Could not hook SpawnMapLayer.Draw; infinite-world spawn icons on the map may be incorrect.");
		}
		else
		{
			MonoModHooks.Add(spawnMapLayerDraw, new SpawnMapLayerDrawHook(SpawnMapLayerDrawDetour));
		}

		MethodInfo spawnNPC = typeof(NPC).GetMethod(nameof(NPC.SpawnNPC), BindingFlags.Public | BindingFlags.Static);
		if (spawnNPC == null)
		{
			Mod.Logger.Warn("Could not hook NPC.SpawnNPC; per-view NPC spawn limits are disabled.");
		}
		else
		{
			MonoModHooks.Add(spawnNPC, new SpawnNPCHook(SpawnNPCDetour));
		}

		MethodInfo structureCanPlace = typeof(StructureMap).GetMethod(nameof(StructureMap.CanPlace), new[] { typeof(Rectangle), typeof(bool[]), typeof(int) });
		if (structureCanPlace == null)
		{
			Mod.Logger.Warn("Could not hook StructureMap.CanPlace; worldgen structure bounds protection is disabled.");
		}
		else
		{
			MonoModHooks.Add(structureCanPlace, new StructureCanPlaceHook(StructureCanPlaceDetour));
		}

		MethodInfo hardUpdateWorld = typeof(WorldGen).GetMethod(nameof(WorldGen.hardUpdateWorld), BindingFlags.Public | BindingFlags.Static);
		if (hardUpdateWorld == null)
		{
			Mod.Logger.Warn("Could not hook WorldGen.hardUpdateWorld; biome spread limiting is disabled.");
		}
		else
		{
			MonoModHooks.Add(hardUpdateWorld, new HardUpdateWorldHook(HardUpdateWorldDetour));
		}

		MethodInfo wofTongue = typeof(Player).GetMethod("WOFTongue", BindingFlags.Public | BindingFlags.Instance);
		if (wofTongue == null)
		{
			Mod.Logger.Warn("Could not hook Player.WOFTongue; Wall of Flesh edge death override is disabled.");
		}
		else
		{
			MonoModHooks.Add(wofTongue, new WOFTongueHook(WOFTongueDetour));
		}

		MethodInfo broadcastLiquids = typeof(NetLiquidModule).GetMethod(nameof(NetLiquidModule.CreateAndBroadcastByChunk), new[] { typeof(HashSet<int>) })!;
		MonoModHooks.Add(broadcastLiquids, new BroadcastLiquidsHook(BroadcastLiquidsDetour));

		MethodInfo liquidUpdate = typeof(Liquid).GetMethod(nameof(Liquid.Update), BindingFlags.Public | BindingFlags.Instance);
		if (liquidUpdate == null)
		{
			Mod.Logger.Warn("Could not hook Liquid.Update; cross-view liquid flow is disabled.");
		}
		else
		{
			MonoModHooks.Add(liquidUpdate, new LiquidUpdateHook(LiquidUpdateDetour));
		}
	}

	public override void ClearWorld()
	{
		using MapLightTransition mapLightTransition = Main.dedServ ? default : new(this, waitForLocalPlayer: false);

		_dungeonRecoveryCancellation?.Cancel();
		_dungeonRecoveryCancellation?.Dispose();
		_dungeonRecoveryCancellation = null;
		_dungeonRecovery = null;
		_requestedDungeonRegions.Clear();
		_dungeonEntrances = null;
		_visitedDungeonEntrances.Clear();
		_visibleDungeonEntrances.Clear();
		_dungeonNpcEntranceWindow = null;
		_regionSettings = null;
		_terrainVersion = ChunkGenerator.DefaultWorldVersion;
		_window = null;
		_store = null;
		_generator = null;
		_chunkPump?.Dispose();
		_chunkPump = null;
		ResetNpcSpawnLimitViews();
		VanillaPersistenceAdapter.SuspendedMechanisms.Clear();
		_dirtyChunks.Clear();
		_generatedChunks.Clear();
		_activeLiquidOffsets.Clear();
		_demandSources.Clear();
		_playerDemand.Refresh(_demandSources, 0);
		_joinRequests.Clear();
		_joinChunks.Clear();
		_pendingLayoutSections = false;
		_preloadCountdown = 0;
		_layoutRevision = 0;
		_receivedLayoutRevision = -1;
		_outgoingLayout = null;
		_lastLayoutAttempt = null;
		InvalidateBoundaryCoverage();
		_initialized = false;
		_leftEdgeGenerated = false;
		_rightEdgeGenerated = false;
		_lastSyncedLeftEdgeGenerated = false;
		_lastSyncedRightEdgeGenerated = false;
		_windowSyncTimer = 0;
		_lastSyncedLayout = null;
		_pendingLoadedWorldChunking = false;
		_clientIsInfiniteWorld = false;
		_hasWorldSpawn = false;
		_worldSpawnGlobalX = 0L;
		_worldSpawnTileY = 0;
		_boundaries.RestoreFinite();
	}

	public override void OnWorldLoad()
	{
		if (!IsInfiniteWorld)
		{
			return;
		}

		EnsureRuntime();
	}

	public override void PostWorldLoad()
	{
		if (!IsInfiniteWorld)
		{
			return;
		}

		if (Main.netMode != NetmodeID.MultiplayerClient)
		{
			_pendingLoadedWorldChunking = true;
		}
	}

	public override void PostWorldGen()
	{
		if (!IsInfiniteWorld)
		{
			return;
		}

		EnsureRuntime();
		if (_initialized)
		{
			return;
		}

		TryCaptureWorldSpawnTruthFromMain();
		_initialized = true;
		RefreshDynamicBoundaryCoverage();
		_lastSyncedLayout = _window;
	}

	public override void ModifyWorldGenTasks(List<GenPass> tasks, ref double totalWeight)
	{
		if (IsInfiniteWorld)
		{
			GenPass reset = tasks.Single(pass => pass.Name == "Reset");
			GenPass spawn = tasks.Single(pass => pass.Name == "Spawn Point");
			GenPass guide = tasks.Single(pass => pass.Name == "Guide");
			const double terrainWeight = 0.8;
			const double decorationWeight = 0.2;
			VanillaPersistenceAdapter.InitialWaveQueueOrder? waveQueue = null;
			tasks.Clear();
			tasks.Add(reset);
			tasks.Add(new PassLegacy("InfiniteWorld Initial Generation", (progress, _) =>
				waveQueue = FillInitialWindowTerrain(progress, 1.0), terrainWeight));
			double spawnWeight = spawn.Weight;
			tasks.Add(new PassLegacy(spawn.Name, (progress, _) =>
			{
				PlaceInitialSpawn();
				PublishInitialGrassWalls(waveQueue!);
				waveQueue = null;
				progress.Set(spawn.Weight / spawnWeight);
			}, spawnWeight));

			double guideWeight = guide.Weight + decorationWeight;
			tasks.Add(new PassLegacy(guide.Name, (progress, _) =>
			{
				PlaceInitialTownNpcs(progress, guide.Weight / guideWeight);
				AdvanceInitialWindow(ChunkGenerationStage.Complete, progress, 1.0);
			}, guideWeight));
			totalWeight = tasks.Sum(pass => pass.Weight);
		}
	}

	public static TerrainRegionSettings CaptureTerrainRegionSettings()
	{
		GameConfiguration dunes = GenVars.configuration.GetPassConfiguration("Dunes");
		WorldGenRange count = dunes.Get<WorldGenRange>("Count");
		WorldGenRange marble = GenVars.configuration.GetPassConfiguration("Marble").Get<WorldGenRange>("Count");
		WorldGenRange granite = GenVars.configuration.GetPassConfiguration("Granite").Get<WorldGenRange>("Count");
		JToken biome = GenVars.configuration.Get<JObject>("Biomes")["DunesBiome"]!;
		WorldGenRange width = biome["SingleDunesWidth"]!.ToObject<WorldGenRange>()!;
		return new TerrainRegionSettings(WorldGen._lastSeed, Main.maxTilesX, Main.maxTilesY, GenVars.leftBeachEnd, GenVars.rightBeachStart,
			GenVars.configuration.GetPassConfiguration("Terrain").Get<int>("FlatBeachPadding"), GenVars.jungleOriginX, GenVars.snowOriginLeft,
			GenVars.snowOriginRight, count.ScaledMinimum, count.ScaledMaximum, dunes.Get<double>("ChanceOfPyramid"), width.ScaledMinimum,
			width.ScaledMaximum, biome.Value<double>("HeightScale"), WorldGen.drunkWorldGen, WorldGen.remixWorldGen, WorldGen.getGoodWorldGen,
			WorldGen.tenthAnniversaryWorldGen, GenVars.maxTunnels - 1 - GenVars.numTunnels, WorldGen.dontStarveWorldGen, GenVars.dungeonSide, WorldGen.notTheBees,
			GenVars.configuration.Get<JObject>("Biomes")["DesertBiome"]?.Value<double?>("ChanceOfEntrance") ?? 0.3333, WorldGen.crimson, GenVars.crimsonLeft,
			marble.ScaledMinimum, marble.ScaledMaximum, granite.ScaledMinimum, granite.ScaledMaximum,
			(ushort)GenVars.copper, (ushort)GenVars.iron, (ushort)GenVars.silver, (ushort)GenVars.gold)
		{
			AllOreVariants = true,
			StructureAdapter = StructureAdapter,
			MicroBiomes = CaptureMicroBiomeSettings(),
			BastCount = GenVars.extraBastStatueCount,
			BastLimit = GenVars.extraBastStatueCountMax,
			DungeonLocation = GenVars.dungeonLocation,
			JungleHut = GenVars.jungleHut,
			NoTraps = WorldGen.noTrapsWorldGen,
			UnderworldChests = GenVars.hellChestItem is [int first, int second, int third, int fourth, int fifth]
				? new UnderworldChestOrder(first, second, third, fourth, fifth) : null,
			UnderworldChestIndex = GenVars.hellChest,
			BeachBordersWidth = GenVars.beachBordersWidth,
			OrePatchCapacity = GenVars.maxOrePatch,
			JungleMinX = GenVars.jungleMinX,
			JungleMaxX = GenVars.jungleMaxX,
			InitialTileCount = WorldGen.numTileCount,
			Halloween = Main.halloween,
			WorldGenActive = WorldGen.gen,
			GeneratingWorld = WorldGen.generatingWorld,
			LiquidServerMode = Main.netMode == NetmodeID.Server,
			ReducedMaxLiquids = Main.Setting_UseReducedMaxLiquids,
			StatueTiles = GenVars.statueList?.Select(point => (ushort)point.X | (point.Y << 16)).ToArray() ?? Array.Empty<int>(),
			TrappedStatues = GenVars.StatuesWithTraps?.ToArray() ?? Array.Empty<int>(),
			JungleItemCount = GenVars.JungleItemCount,
			StarGameMultiplier = Main.starGame ? Main.starGameMath(0.2) : 1.0,
			GeneratedShadowKey = GenVars.generatedShadowKey
		};
	}

	public static WorldGenSettings CaptureInitialWorldSettings() => CaptureInitialWorldSettingsForVersion(ChunkGenerator.DefaultWorldVersion);

	public static WorldGenSettings CaptureInitialWorldSettingsForVersion(int generatorVersion) => CaptureWorldSettings(generatorVersion, TerrainColumnMode.Continuous);

	public static WorldGenSettings CaptureParityWorldSettings(int generatorVersion) => CaptureWorldSettings(generatorVersion, TerrainColumnMode.VanillaReference);

	private static WorldGenSettings CaptureWorldSettings(int generatorVersion, TerrainColumnMode mode, DungeonEntranceIndex? dungeonEntrances = null)
	{
		int height = Main.maxTilesY;
		int surface = (int)(height * 0.3);
		int rock = (int)(surface + height * 0.2);
		int seed = Main.ActiveWorldFileData?.Seed ?? Main.worldID;
		bool bothEvils = mode == TerrainColumnMode.Continuous && InfiniteWorldCreationSystem.CreatingBothEvils;
		return new WorldGenSettings(seed, surface, rock, height, WorldGen.crimson, generatorVersion)
		{
			DungeonEntrances = dungeonEntrances,
			Regions = generatorVersion >= ChunkGenerator.RegionalJungleTreesVersion ? CaptureTerrainRegionSettings() with { BothEvils = bothEvils, ColumnMode = mode, ResetSolidity = (bool[])Main.tileSolid.Clone() }
				: generatorVersion >= ChunkGenerator.RegionalTerrainVersion ? CaptureTerrainRegionSettings() with { BothEvils = bothEvils, ColumnMode = mode } : null
		};
	}

	private VanillaPersistenceAdapter.InitialWaveQueueOrder FillInitialWindowTerrain(GenerationProgress progress, double endProgress)
	{
		long stageStart = Stopwatch.GetTimestamp();
		_dungeonEntrances ??= new(Main.maxTilesX, Main.maxTilesY);
		WorldGenSettings settings = CaptureWorldSettings(_terrainVersion, TerrainColumnMode.Continuous, _dungeonEntrances);
		_regionSettings = settings.Regions;
		_terrainVersion = settings.GeneratorVersion;
		_chunkPump?.Dispose();
		_chunkPump = null;
		ChunkGenerator generator = new(settings);
		if (_regionSettings != null && generator.PublishedLevels is WorldDepthLevels levels)
			_regionSettings = _regionSettings with { PublishedLevels = levels };
		_generator = generator;
		if (settings.Regions != null)
		{
			RegionalTerrain region = generator.InitialRegion;
			(Main.worldSurface, Main.rockLayer) = region.WorldLayers;
			(GenVars.worldSurface, GenVars.worldSurfaceLow, GenVars.worldSurfaceHigh,
				GenVars.rockLayer, GenVars.rockLayerLow, GenVars.rockLayerHigh, GenVars.waterLine, GenVars.lavaLine) = region.TerrainPassLayers;
		}
		else (Main.worldSurface, Main.rockLayer) = (settings.WorldSurface, settings.RockLayer);
		_initialDecorationPublished = false;
		EnsureRuntime();
		VanillaPersistenceAdapter.InitialWaveQueueOrder waveQueue = new(_window!, Main.maxTilesX);
		List<ChunkCoord> coords = new(EnumerateActiveChunks());
		generator.InitialPassStarting = name => progress.Message = name;
		List<StructureOrigin> initialIslands = new();
		Stopwatch clock = Stopwatch.StartNew();
		long setupMs = (long)Stopwatch.GetElapsedTime(stageStart).TotalMilliseconds;
		long firstChunkMs = 0, secondChunkMs = 0, previousChunkEnd = 0, maxRemainingMs = 0;
		ChunkCoord slowestOwner = default;
		ChunkGenerationStage target = ChunkGenerationStage.StructureAndMacro;
		for (int i = 0; i < coords.Count; i++)
		{
			ChunkData chunk;
			if (i == 0)
			{
				try { chunk = generator.GenerateUpToStage(coords[i], _geometry, target); }
				finally { generator.InitialPassStarting = null; }
			}
			else chunk = generator.GenerateUpToStage(coords[i], _geometry, target);
			progress.Message = $"{i + 1}/{coords.Count}";
			ApplyChunk(chunk);
			waveQueue.Include(chunk);
			initialIslands.AddRange(chunk.StructureOrigins.Where(origin => origin.Type == StructureType.FloatingIsland));
			SaveChunk(chunk, transferOwnership: true);
			long chunkEnd = clock.ElapsedMilliseconds;
			if (i == 0) firstChunkMs = chunkEnd;
			else if (i == 1 || chunkEnd - previousChunkEnd > maxRemainingMs)
			{
				maxRemainingMs = chunkEnd - previousChunkEnd;
				slowestOwner = coords[i];
				if (i == 1) secondChunkMs = maxRemainingMs;
			}
			previousChunkEnd = chunkEnd;
			progress.Set(endProgress * (i + 1) / coords.Count);
		}
		long chunksMs = clock.ElapsedMilliseconds;
		waveQueue.Apply();
		ProjectInitialIslands(_window!, initialIslands, housesComplete: true);
		{
			GenVars.numMushroomBiomes = 0;
			foreach (var center in generator.InitialMushrooms)
			{
				if (!_window!.ContainsGlobal(center.X, center.Y)) continue;
				GenVars.mushroomBiomesPosition[GenVars.numMushroomBiomes++] = new Point(_window.ToLocalX(center.X), center.Y);
			}
		}
		if (settings.Regions != null)
		{
			foreach (StoneRectangle area in generator.InitialRegion.DuneStructures)
			{
				if (_window!.ContainsGlobal(area.Left, 0) && _window.ContainsGlobal((long)area.Right - 1, 0))
					GenVars.structures.AddStructure(new Rectangle(_window.ToLocalX(area.Left), area.Y, area.Width, area.Height), 20);
			}
		}
		GenVars.JungleX = generator.InitialJungleExit;
		{
			var (underground, hive, bounds, structure, skip) = generator.InitialDesert;
			GenVars.UndergroundDesertLocation = new Rectangle(underground.X, underground.Y, underground.Width, underground.Height);
			GenVars.UndergroundDesertHiveLocation = new Rectangle(hive.X, hive.Y, hive.Width, hive.Height);
			GenVars.desertHiveLeft = bounds.Left;
			GenVars.desertHiveHigh = bounds.Top;
			GenVars.desertHiveRight = bounds.Right - 1;
			GenVars.desertHiveLow = bounds.Bottom - 1;
			GenVars.skipDesertTileCheck = skip;
			GenVars.structures.AddStructure(new Rectangle(structure.X, structure.Y, structure.Width, structure.Height), 10);
		}
		{
			foreach (StoneRectangle area in generator.InitialStoneStructures)
				GenVars.structures.AddStructure(new Rectangle(area.X, area.Y, area.Width, area.Height), 8);
		}
		if (generator.InitialRegion.DungeonState is { } dungeon && _window!.ContainsGlobal(dungeon.Entrance.X, dungeon.Entrance.Y))
		{
			Main.dungeonX = _window.ToLocalX(dungeon.Entrance.X);
			Main.dungeonY = dungeon.Entrance.Y;
			GenVars.crackedType = dungeon.CrackedType;
			if (!NPC.AnyNPCs(NPCID.OldMan))
			{
				int slot = NPC.NewNPC(new EntitySource_WorldGen(), Main.dungeonX * 16 + 8, Main.dungeonY * 16, NPCID.OldMan);
				if (slot < Main.maxNPCs)
				{
					NPC oldMan = Main.npc[slot];
					oldMan.homeless = false;
					oldMan.homeTileX = Main.dungeonX;
					oldMan.homeTileY = Main.dungeonY;
					_visitedDungeonEntrances.Add(dungeon.Entrance);
				}
				else Mod.Logger.Warn("The dungeon entrance was generated while all NPC slots were occupied.");
			}
			if (_window.ContainsGlobal(dungeon.Routing.X, dungeon.Routing.Y))
			{
				GenVars.dungeonX = _window.ToLocalX(dungeon.Routing.X);
				GenVars.dungeonY = dungeon.Routing.Y;
			}
		}
		if (generator.InitialRegion.ShimmerPosition is { } shimmer && _window!.ContainsGlobal(shimmer.X, shimmer.Y))
		{
			int x = _window.ToLocalX(shimmer.X);
			GenVars.shimmerPosition = new(x, shimmer.Y);
			const int shimmerSpan = 200;
			GenVars.structures.AddProtectedStructure(new Rectangle(x - shimmerSpan / 2, shimmer.Y - shimmerSpan / 2, shimmerSpan, shimmerSpan));
		}
		if (generator.InitialRegion.TempleState is { } temple
			&& _window!.ContainsGlobal(temple.TopLeft.X, temple.TopLeft.Y) && _window.ContainsGlobal(temple.BottomRight.X - 1, temple.BottomRight.Y - 1))
		{
			GenVars.tLeft = _window.ToLocalX(temple.TopLeft.X);
			GenVars.tRight = _window.ToLocalX(temple.BottomRight.X - 1) + 1;
			GenVars.tTop = temple.TopLeft.Y;
			GenVars.tBottom = temple.BottomRight.Y;
			GenVars.tRooms = temple.Rooms;
			GenVars.lAltarX = _window.ToLocalX(temple.Altar.X);
			GenVars.lAltarY = temple.Altar.Y;
		}
		{
			GenVars.numLarva = 0;
			foreach (GlobalTilePosition larva in generator.InitialRegion.HiveLarvae)
			{
				if (!_window!.ContainsGlobal(larva.X, larva.Y)) continue;
				GenVars.larvaX[GenVars.numLarva] = _window.ToLocalX(larva.X);
				GenVars.larvaY[GenVars.numLarva++] = larva.Y;
			}
			foreach ((GlobalTilePosition start, int width, int height) in generator.InitialRegion.HiveProtectedAreas)
			{
				if (_window!.ContainsGlobal(start.X, start.Y) && _window.ContainsGlobal(start.X + width - 1, start.Y + height - 1))
					GenVars.structures.AddProtectedStructure(new Rectangle(_window.ToLocalX(start.X), start.Y, width, height));
			}
		}
		{
			GenVars.numJChests = 0;
			foreach ((GlobalTilePosition center, GlobalTilePosition start, int width, int height) in generator.InitialRegion.JungleHuts)
			{
				if (_window!.ContainsGlobal(center.X, center.Y))
				{
					int index = GenVars.numJChests++;
					GenVars.JChestX[index] = _window.ToLocalX(center.X);
					GenVars.JChestY[index] = center.Y;
				}
				if (_window.ContainsGlobal(start.X, start.Y) && _window.ContainsGlobal(start.X + width - 1, start.Y + height - 1))
					GenVars.structures.AddProtectedStructure(new Rectangle(_window.ToLocalX(start.X), start.Y, width, height));
			}
		}
		{
			GenVars.numOasis = 0;
			foreach ((GlobalTilePosition center, int width) in generator.InitialRegion.OasisPositions)
			{
				if (!_window!.ContainsGlobal(center.X, center.Y)) continue;
				int index = GenVars.numOasis++;
				GenVars.oasisPosition[index] = new Point(_window.ToLocalX(center.X), center.Y);
				GenVars.oasisWidth[index] = width;
			}
		}
		if (generator.InitialRegion.ShellStarts is { } shells)
		{
			if (_window!.ContainsGlobal(shells.Left.X, shells.Left.Y))
			{
				GenVars.shellStartXLeft = _window.ToLocalX(shells.Left.X);
				GenVars.shellStartYLeft = shells.Left.Y;
			}
			if (_window.ContainsGlobal(shells.Right.X, shells.Right.Y))
			{
				GenVars.shellStartXRight = _window.ToLocalX(shells.Right.X);
				GenVars.shellStartYRight = shells.Right.Y;
			}
		}
		PublishInitialCrackedBricks(generator.InitialRegion, _window!);
		ProjectInitialDecorationState(generator, _window!);
		if (generator.InitialRegion.SettleQuickFall)
			Liquid.quickFall = true;
		for (int version = ChunkGenerator.RegionalJungleChestsVersion; version <= Math.Min(settings.GeneratorVersion, ChunkGenerator.RegionalJunglePlantsVersion); version++)
			foreach ((ushort type, bool solid) in generator.InitialRegion.SolidityChanges(version)) Main.tileSolid[type] = solid;
		Mod.Logger.Info($"Initial terrain v{generator.ActiveVersion}, {coords.Count} chunks: first={firstChunkMs}ms, remaining={chunksMs - firstChunkMs}ms, publish={clock.ElapsedMilliseconds - chunksMs}ms, setup={setupMs}ms, firstReady={setupMs + firstChunkMs}ms, second={secondChunkMs}ms, maxRemaining={maxRemainingMs}ms, owner={slowestOwner}");
		return waveQueue;
	}

	internal static void PublishInitialCrackedBricks(RegionalTerrain region, ActiveWindow window)
	{
		while (Main.netMode != NetmodeID.MultiplayerClient && region.PublishedCrackedBrickEffects < region.CrackedBrickEffects.Count)
		{
			RegionalTerrain.CrackedBrickEffect effect = region.CrackedBrickEffects[region.PublishedCrackedBrickEffects++];
			if (!window.ContainsGlobal(effect.Tile.X, effect.Tile.Y)) continue;
			int x = window.ToLocalX(effect.Tile.X), y = effect.Tile.Y;
			if (effect.BrickType == 0)
			{
				if (Main.netMode == NetmodeID.Server) NetMessage.TrySendData(MessageID.TileManipulation, number: 20, number2: x, number3: y);
			}
			else
			{
				int type = ProjectileID.BlueDungeonDebris + effect.BrickType - TileID.CrackedBlueDungeonBrick;
				int slot = Projectile.NewProjectile(new EntitySource_TileBreak(x, y), x * 16 + 8, y * 16 + 8, 0f, 0.41f, type, 20, 0f, Main.myPlayer);
				Projectile projectile = Main.projectile[slot];
				if (Main.netMode == NetmodeID.Server) projectile.netUpdate = true;
				projectile.wet = effect.Wet && !projectile.ignoreWater;
				projectile.honeyWet = Collision.honey = effect.Wet && effect.Liquid == LiquidID.Honey;
				projectile.shimmerWet = Collision.shimmer = effect.Wet && effect.Liquid == LiquidID.Shimmer;
			}
		}
	}

	internal static void ProjectInitialDecorationState(ChunkGenerator generator, ActiveWindow window)
	{
		RegionalTerrain region = generator.InitialRegion;
		GenVars.extraBastStatueCount = region.InitialBastCount;
		GenVars.hellChest = region.StructureHellChestIndex;
		GenVars.generatedShadowKey = region.StructureShadowKeyGenerated;
		foreach (StoneRectangle room in region.InitialCaveRooms)
			GenVars.structures.AddProtectedStructure(new Rectangle(window.ToLocalX(room.X), room.Y, room.Width, room.Height));
		GenVars.JungleItemCount = region.InitialJungleLootIndex;
		(WorldGen.numTileCount, WorldGen.maxTileCount, WorldGen.rockCount, WorldGen.iceCount, WorldGen.sandCount, WorldGen.lavaCount, WorldGen.shroomCount) = region.CaveCounts;
		if (region.MossState is { } moss)
		{
			FieldInfo palette = typeof(WorldGen).GetField("mossType", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;
			moss.Colors.CopyTo((int[])palette.GetValue(null)!, 0);
			typeof(WorldGen).GetField("neonMossType", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!.SetValue(null, moss.Neon);
			if (moss.Tile != 0) (GenVars.mossTile, GenVars.mossWall) = (moss.Tile, moss.Wall);
		}
		if (region.InitialMerge is { } merge)
		{
			const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
			typeof(WorldGen).GetField("mergeUp", flags)!.SetValue(null, merge.Up);
			typeof(WorldGen).GetField("mergeDown", flags)!.SetValue(null, merge.Down);
			typeof(WorldGen).GetField("mergeLeft", flags)!.SetValue(null, merge.Left);
			typeof(WorldGen).GetField("mergeRight", flags)!.SetValue(null, merge.Right);
		}
		GenVars.skyIslandHouseCount = region.InitialFurnishedIslandCount;
		{
			GenVars.numOrePatch = 0;
			foreach (int globalX in region.InitialOrePatches)
				GenVars.orePatchX[GenVars.numOrePatch++] = window.ToLocalX(globalX);
		}
		{
			(int x, int y) = region.InitialFallenLog;
			GenVars.logX = x < 0 ? x : window.ToLocalX(x);
			GenVars.logY = y;
		}
	}

	internal static void ProjectInitialIslands(ActiveWindow window, IEnumerable<StructureOrigin> origins, bool housesComplete)
	{
		GenVars.numIslandHouses = 0;
		GenVars.skyIslandHouseCount = 0;
		foreach (StructureOrigin origin in origins.OrderBy(island => island.IslandOrder))
		{
			int slot = GenVars.numIslandHouses++;
			GenVars.floatingIslandHouseX[slot] = window.ToLocalX(origin.OriginX);
			GenVars.floatingIslandHouseY[slot] = origin.OriginY;
			GenVars.floatingIslandStyle[slot] = origin.IslandStyle;
			GenVars.skyLake[slot] = origin.IsSkyLake;
			if (housesComplete && !origin.IsSkyLake) GenVars.skyIslandHouseCount++;
		}
	}

	public override void LoadWorldData(TagCompound tag)
	{
		if (!IsInfiniteWorld)
		{
			_initialized = false;
			_window = null;
			_store = null;
			_generator = null;
			_lastSyncedLayout = null;
			_hasWorldSpawn = false;
			_worldSpawnGlobalX = 0L;
			_worldSpawnTileY = 0;
			return;
		}

		bool hasInfiniteWorldMarker = WindowLayoutSaveData.HasLayoutData(tag) || HasInfiniteWorldHeaderTag(tag);
		bool hasLegacyData = HasLegacyInfiniteWorldData(tag);
		if (!hasInfiniteWorldMarker && !hasLegacyData)
		{
			_terrainVersion = ChunkGenerator.DirectSamplingVersion;
			_regionSettings = null;
			_initialized = false;
			_window = CreateActiveWindow(0L, Main.maxTilesX, Main.maxTilesY);
			_lastSyncedLayout = null;
			_store = new TwldChunkStore();
			EnsureRuntime();
			TryCaptureWorldSpawnTruthFromMain();
			ReadDungeonEntrances(tag);
			return;
		}

		ActiveWindow savedLayout = WindowLayoutSaveData.Read(tag, (Main.maxTilesX, Main.maxTilesY));

		int savedTerrainVersion = tag.ContainsKey(TerrainVersionKey) ? tag.GetInt(TerrainVersionKey) : ChunkGenerator.LegacyVersion;
		if (savedTerrainVersion < ChunkGenerator.LegacyVersion || savedTerrainVersion > ChunkGenerator.GeneratorVersion)
			throw new InvalidDataException($"Unsupported infinite-world terrain generator version {savedTerrainVersion}.");

		TwldChunkStore loadedStore = new();
		int skippedChunkCount = loadedStore.LoadWorldData(tag, out bool chunksContainerCorrupted);
		if (chunksContainerCorrupted)
		{
			throw new InvalidDataException("Infinite world chunk container is unreadable. Restore a backup before loading this world.");
		}
		else if (skippedChunkCount > 0)
		{
			throw new InvalidDataException($"Failed to read {skippedChunkCount} saved infinite-world chunks. Restore a backup before loading this world.");
		}

		_initialized = tag.GetBool("initialized");
		_window = savedLayout;
		RestoreActiveLiquidTypes(tag);
		ReadDungeonEntrances(tag);
		_lastSyncedLayout = _window;
		_store = loadedStore;
		// 版本8已落盘的完整区块继续读取快照，缺失区块使用统一算法。
		if (savedTerrainVersion == ChunkGenerator.VanillaTileWritesVersion)
			savedTerrainVersion = ChunkGenerator.DirectSamplingVersion;
		TerrainRegionSettings? regions = null;
		if (savedTerrainVersion >= ChunkGenerator.RegionalTerrainVersion)
		{
			if (!tag.ContainsKey(RegionSettingsKey)) throw new InvalidDataException("Missing infinite terrain region settings.");
			regions = JsonSerializer.Deserialize<TerrainRegionSettings>(tag.GetString(RegionSettingsKey));
			if (regions == null || regions.Width != Main.maxTilesX || regions.Height != Main.maxTilesY)
				throw new InvalidDataException("Invalid infinite terrain region dimensions.");
			regions = regions with { StructureAdapter = StructureAdapter };
		}
		if (_terrainVersion != savedTerrainVersion || _regionSettings != regions ||
			(savedTerrainVersion >= ChunkGenerator.RegionalDungeonVersion && _generator is ChunkGenerator loadedGenerator && loadedGenerator.DungeonEntrances != _dungeonEntrances))
		{
			// OnWorldLoad 可先于模组数据加载创建生成器，此时还未开始区块更新。
			_chunkPump?.Dispose();
			_chunkPump = null;
			_generator = null;
			_terrainVersion = savedTerrainVersion;
			_regionSettings = regions;
		}

		EnsureRuntime();
		if (tag.ContainsKey(WorldSpawnGlobalXKey) && tag.ContainsKey(WorldSpawnTileYKey))
		{
			_hasWorldSpawn = true;
			_worldSpawnGlobalX = tag.GetLong(WorldSpawnGlobalXKey);
			_worldSpawnTileY = tag.GetInt(WorldSpawnTileYKey);
		}
		else
		{
			TryCaptureWorldSpawnTruthFromMain();
		}
	}

	public override void SaveWorldData(TagCompound tag)
	{
		if (!IsInfiniteWorld || UsesRemoteWindowState)
		{
			return;
		}

		Stopwatch saveTimer = Stopwatch.StartNew();
		CompletePendingLoadedWorldChunking();
		EnsureRuntime();
		FlushActiveWindow();
		RefreshDynamicBoundaryCoverage();
		if (!_hasWorldSpawn)
		{
			TryCaptureWorldSpawnTruthFromMain();
		}

		if (_dungeonEntrances != null)
			tag[DungeonEntrancesKey] = _dungeonEntrances.Snapshot().Select(entrance => new TagCompound { ["x"] = entrance.X, ["y"] = entrance.Y, ["visited"] = _visitedDungeonEntrances.Contains(entrance) }).ToList();
		tag[TerrainVersionKey] = _terrainVersion;
		if (_regionSettings != null)
		{
			if (_regionSettings.PublishedLevels == null && _generator is ChunkGenerator { PublishedLevels: WorldDepthLevels levels })
				_regionSettings = _regionSettings with { PublishedLevels = levels };
			if (_regionSettings.InitialOceanEdges == null && _generator is ChunkGenerator { InitialOceanEdges: OceanEdges oceanEdges })
				_regionSettings = _regionSettings with { InitialOceanEdges = oceanEdges };
			tag[RegionSettingsKey] = JsonSerializer.Serialize(_regionSettings);
		}
		tag["version"] = DataVersion;
		tag["initialized"] = _initialized;
		WindowLayoutSaveData.Write(tag, _window!);
		if (_hasWorldSpawn)
		{
			tag[WorldSpawnGlobalXKey] = _worldSpawnGlobalX;
			tag[WorldSpawnTileYKey] = _worldSpawnTileY;
		}

		if (_store is TwldChunkStore twldStore)
		{
			// 活动区不重复保存区块，只补原版图格流无法表达的液体。
			SaveActiveLiquidTypes(tag);
			// 保持运行时 chunk 状态不变，仅在导出时筛选活动 chunk。
			HashSet<ChunkCoord> activeChunks = new(EnumerateActiveChunks());
			twldStore.SaveWorldData(tag, activeChunks, _chunkPump?.CompletedSnapshot);
			Mod.Logger.Debug($"[InfiniteWorld] World chunk snapshot: {saveTimer.ElapsedMilliseconds} ms.");
		}
	}

	public override void SaveWorldHeader(TagCompound tag)
	{
		if (!IsInfiniteWorld)
		{
			return;
		}

		tag["saveKind"] = "InfiniteWorld";
		if (_regionSettings?.BothEvils == true) tag[nameof(TerrainRegionSettings.BothEvils)] = true;
	}

	internal static bool HasInfiniteWorldHeaderTag(TagCompound tag)
	{
		return tag.ContainsKey("saveKind")
			&& tag.GetString("saveKind") == "InfiniteWorld";
	}

	private static bool HasLegacyInfiniteWorldData(TagCompound tag)
	{
		return tag.ContainsKey("initialized")
			|| tag.ContainsKey("chunks");
	}

	public override void NetSend(BinaryWriter writer)
	{
		TryGetWindowState(out InfiniteWorldWindowSyncState state);
		state.Write(writer);
		writer.Write(state.IsInfiniteWorld && _hasWorldSpawn);
		writer.Write(state.IsInfiniteWorld ? _worldSpawnGlobalX : 0L);
		writer.Write(state.IsInfiniteWorld ? _worldSpawnTileY : 0);
	}

	public override void NetReceive(BinaryReader reader)
	{
		InfiniteWorldWindowSyncState state = InfiniteWorldWindowSyncState.Read(reader, (Main.maxTilesX, Main.maxTilesY));
		bool hasWorldSpawn = reader.ReadBoolean();
		long worldSpawnGlobalX = reader.ReadInt64();
		int worldSpawnTileY = reader.ReadInt32();
		if (state.IsInfiniteWorld && state.Revision < _receivedLayoutRevision)
			return;
		ReceiveWindowState(state);
		if (!IsInfiniteWorld)
		{
			return;
		}

		_hasWorldSpawn = hasWorldSpawn;
		_worldSpawnGlobalX = worldSpawnGlobalX;
		_worldSpawnTileY = worldSpawnTileY;
	}

	public override void PreSaveAndQuit()
	{
		if (!IsInfiniteWorld || UsesRemoteWindowState)
		{
			return;
		}

		EnsureRuntime();
		if (Main.netMode == NetmodeID.Server)
		{
			MarkActivePlayerAreasDirty();
		}
		else
		{
			MarkActivePlayerAreaDirty(Main.LocalPlayer);
		}
		FlushActiveWindow();
	}

	public override void OnWorldUnload()
	{
		_dungeonRecoveryCancellation?.Cancel();
		_pendingLoadedWorldChunking = false;
		if (_store != null)
		{
			FlushActiveWindow();
		}

		_chunkPump?.Dispose();
		_chunkPump = null;
		_boundaries.RestoreFinite();
	}

	public override bool HijackGetData(ref byte messageType, ref BinaryReader reader, int playerNumber)
	{
		bool blocked = false;
		if (Main.netMode == NetmodeID.Server && (uint)playerNumber < Main.maxPlayers &&
			Netplay.Clients[playerNumber].State == PlayingState && IsInfiniteWorld)
		{
			InfiniteWorldPlayer peer = Main.player[playerNumber].GetModPlayer<InfiniteWorldPlayer>();
			blocked = RejectWorldPacket(peer, (messageType, reader));
		}
		return blocked;
	}

	public override void PreUpdatePlayers()
	{
		if (!IsInfiniteWorld)
		{
			return;
		}

		UpdateDynamicWorldBounds();
		KeepPlayersInsideMappedSegments();
	}

	public override void PostUpdatePlayers()
	{
		if (IsInfiniteWorld)
			KeepPlayersInsideMappedSegments();
	}

	public override void ModifyScreenPosition()
	{
		if (!IsInfiniteWorld)
		{
			return;
		}

		UpdateDynamicWorldBounds();
	}

	public override void PreUpdateWorld()
	{
		if (!IsInfiniteWorld)
		{
			return;
		}

		_boundaries.RestoreFinite();
		CompletePendingLoadedWorldChunking();
		VanillaPersistenceAdapter.RemoveUnsafeLiquidUpdates(_window);
	}

	public override void PostUpdateWorld()
	{
		if (!IsInfiniteWorld)
		{
			return;
		}

		if (Main.netMode == NetmodeID.MultiplayerClient)
		{
			return;
		}

		EnsureRuntime();
		FinishDungeonRecovery();
		PrepareNearbyRecenterTargetWindows();
		if (Main.netMode == NetmodeID.Server)
		{
			if (_preloadCountdown == 0 && _window != null && _store != null && _chunkPump != null)
			{
				AdvanceServerJoins();
				RefreshPlayerChunkDemand();
				if (_window is { IsContiguous: false } && _joinRequests.Count == 0 && !_pendingLayoutSections)
					TryReunitePlayers();
				_preloadCountdown = PreloadRefreshTicks;
			}
			if (_preloadCountdown > 0)
				_preloadCountdown--;
			TryRecenterAroundPlayers();
			MarkActivePlayerAreasDirty();
			SyncWindowStateIfNeeded(force: false);
			if (_pendingLayoutSections)
				CompleteLayoutSections();
		}
		else if (!Main.dedServ)
		{
			if (!TryRecenterAroundPlayer(Main.LocalPlayer))
			{
				TryRecenterAroundScreen();
			}

			MarkActivePlayerAreaDirty(Main.LocalPlayer);
		}

		// 把后台已完成的 chunk 按帧预算写进世界，并补充在途任务。
		_chunkPump?.Pump(ApplyPumpedChunk);
		LogChunkPumpStats();
	}

	/// <summary>
	/// 每 10 秒打印一次生成泵统计，用来判断 recenter 卡顿到底来自生成耗时还是调度。
	/// </summary>
	private void LogChunkPumpStats()
	{
		if (_chunkPump == null)
		{
			return;
		}

		if (++_pumpStatsLogTimer < 600)
		{
			return;
		}

		_pumpStatsLogTimer = 0;
		ChunkPumpStats stats = _chunkPump.GetStats();
		if (stats.Queued == 0 && stats.InFlight == 0 && stats.Completed == 0 && stats.AppliedTotal == 0)
		{
			return;
		}

		Mod.Logger.Info(
			$"[InfiniteWorld] chunk pump: queued={stats.Queued} inFlight={stats.InFlight} " +
			$"avgGen={stats.AverageGenerationMs:0.0}ms applied={stats.AppliedTotal} " +
			$"stale={stats.DroppedStale} overflow={stats.DroppedOverflow}");
	}

	private static ChunkPumpSettings ResolveChunkPumpSettings()
	{
		if (Main.netMode == NetmodeID.Server)
		{
			return ChunkPumpSettings.Default;
		}

		if (Main.netMode == NetmodeID.MultiplayerClient)
		{
			return ChunkPumpSettings.LowLatency;
		}

		return ChunkPumpSettings.HighThroughput;
	}

	/// <summary>
	/// 泵的应用回调（主线程）。
	/// 落盘与窗口位置无关：recenter 预生成的 chunk 在窗口移动前也必须先存进 store，
	/// 否则移动后重新生成会丢掉结构注册表已经产生的跨区块一致性。
	/// 只有确实落在当前窗口内的 chunk 才写 Main.tile 并做 section framing。
	/// </summary>
	private bool ApplyPumpedChunk(ChunkData chunk)
	{
		// 请求排队后可能已捕获到更新的快照，迟到的生成结果不能覆盖它。
		if (!chunk.Generated || _window == null || _store == null || _store.Exists(chunk.Coord))
		{
			return false;
		}

		SaveChunk(chunk);

		long chunkStartX = _geometry.GetChunkStartX(chunk.Coord);
		int chunkStartY = _geometry.GetChunkStartY(chunk.Coord);
		int chunkEndY = chunkStartY + chunk.Height - 1;

		if (!_window.ContainsGlobal(chunkStartX, 0))
		{
			return true;
		}

		if (chunkEndY < 0 || chunkStartY >= _window.Height)
		{
			return true;
		}

		ApplyChunk(chunk);
		FrameChunkRange(new[] { chunk.Coord });
		if (_dungeonEntrances != null && _dungeonEntrances.TryGet(chunkStartX, out GlobalTilePosition entrance) && _geometry.GetChunkCoord(entrance.X, entrance.Y) == chunk.Coord)
			ReconcileDungeonOldMan();
		return true;
	}

	private void OnSmashAltar(On_WorldGen.orig_SmashAltar orig, int i, int j)
	{
		if (!UsesRemoteWindowState && Main.hardMode && !WorldGen.noTileActions && !WorldGen.gen && !Main.drunkWorld && IsInfiniteWorld)
		{
			// 对齐醉酒世界的存档时序：每次换精金档，第二次换秘银档，第三次为下一轮换钴档。
			// 未解锁的档位保留 -1，由原版首次抽取并同步。
			const int tiersPerCycle = 3;
			int tier = WorldGen.altarCount % tiersPerCycle;
			SavedOreTiers.Adamantite = SavedOreTiers.Adamantite switch
			{
				TileID.Adamantite => TileID.Titanium,
				TileID.Titanium => TileID.Adamantite,
				_ => SavedOreTiers.Adamantite
			};
			if (tier == 1)
			{
				SavedOreTiers.Mythril = SavedOreTiers.Mythril switch
				{
					TileID.Mythril => TileID.Orichalcum,
					TileID.Orichalcum => TileID.Mythril,
					_ => SavedOreTiers.Mythril
				};
			}
			else if (tier == 2)
			{
				SavedOreTiers.Cobalt = SavedOreTiers.Cobalt switch
				{
					TileID.Cobalt => TileID.Palladium,
					TileID.Palladium => TileID.Cobalt,
					_ => SavedOreTiers.Cobalt
				};
			}
		}
		orig(i, j);
	}

	private void OnOreRunner(On_WorldGen.orig_OreRunner orig, int i, int j, double strength, int steps, ushort type)
	{
		orig(i, j, strength, steps, type);
		if (_window != null && !UsesRemoteWindowState && Main.hardMode && !WorldGen.gen && strength > 0 && steps > 0
			&& type is TileID.Cobalt or TileID.Palladium or TileID.Mythril or TileID.Orichalcum or TileID.Adamantite or TileID.Titanium)
		{
			// OreRunner 直接写图格，不触发放置回调。中心最多移动 steps - 1 格，另计一格刷帧边界。
			int radius = steps + (int)Math.Ceiling(strength * 0.5);
			MarkLocalAreaDirty(i - radius, j - radius, i + radius, j + radius);
		}
	}

	private void OnSignTextChanged(On_Sign.orig_TextSign orig, int index, string text)
	{
		// 文字编辑不会触发图格更新，告示牌也可能位于玩家所在区块之外。
		Sign? sign = Main.sign[index];
		string? previous = sign?.text;
		orig(index, text);
		if (sign != null && (Main.sign[index] != sign || previous != sign.text))
		{
			MarkLocalAreaDirty(sign.x, sign.y, sign.x, sign.y);
		}
	}

	private void MarkActivePlayerAreasDirty()
	{
		for (int i = 0; i < Main.maxPlayers; i++)
		{
			MarkActivePlayerAreaDirty(Main.player[i]);
		}
	}

	private void MarkActivePlayerAreaDirty(Player player)
	{
		if (!player.active || player.dead)
		{
			return;
		}

		int left = (int)(player.position.X / 16f) - 2;
		int right = (int)((player.position.X + player.width) / 16f) + 2;
		int top = (int)(player.position.Y / 16f) - 2;
		int bottom = (int)((player.position.Y + player.height) / 16f) + 2;
		MarkLocalAreaDirty(left, top, right, bottom);
	}

	private void MarkActiveNpcAreasDirty()
	{
		if (_window == null)
		{
			return;
		}

		for (int i = 0; i < Main.npc.Length; i++)
		{
			NPC npc = Main.npc[i];
			if (!npc.active || !NPCLoader.SavesAndLoads(npc))
			{
				continue;
			}

			int tileX = (int)(npc.position.X / 16f);
			int tileY = (int)(npc.position.Y / 16f);
			if (!_window.ContainsLocal(tileX, tileY))
			{
				continue;
			}

			ChunkCoord coord = _geometry.GetChunkCoord(_window.ToGlobalX(tileX), tileY);
			_dirtyChunks.MarkDirty(coord);
		}
	}

	public bool TryCapturePlayerPosition(Player player, out double globalPixelX, out float pixelY)
	{
		globalPixelX = 0d;
		pixelY = 0f;
		if (!IsInfiniteWorld || !_initialized || _window == null || !player.active || player.dead)
		{
			return false;
		}

		if (Main.netMode == NetmodeID.MultiplayerClient && player.whoAmI != Main.myPlayer)
		{
			return false;
		}

		int localX = (int)Math.Floor(player.position.X / 16d);
		if (!_window.ContainsLocal(localX, 0))
			return false;
		globalPixelX = _window.ToGlobalX(localX) * 16d + (player.position.X - localX * 16d);
		pixelY = player.position.Y;
		return true;
	}

	public bool TryRestorePlayerPosition(Player player, double globalPixelX, float pixelY)
	{
		if (!IsInfiniteWorld)
		{
			return false;
		}

		if (Main.netMode == NetmodeID.MultiplayerClient && player.whoAmI != Main.myPlayer)
		{
			return false;
		}

		if (!_initialized || !player.active || player.dead || !double.IsFinite(globalPixelX) || !float.IsFinite(pixelY)
			|| globalPixelX / 16d <= long.MinValue || (globalPixelX + player.width) / 16d >= long.MaxValue)
		{
			return false;
		}

		EnsureRuntime();
		if (_window == null)
		{
			return false;
		}

		long globalTileX = (long)Math.Floor(globalPixelX / 16d);
		long rightTileX = (long)Math.Ceiling((globalPixelX + player.width) / 16d) - 1;
		if (rightTileX < globalTileX || !TryCoverRelocationRange(new GlobalRange(globalTileX, rightTileX), player))
		{
			return false;
		}

		float localPixelX = (float)(_window.ToLocalX(globalTileX) * 16d + (globalPixelX - globalTileX * 16d));
		if (localPixelX < 0f || localPixelX > _window.Width * 16f - player.width)
		{
			return false;
		}

		float maxPixelY = Math.Max(0f, _window.Height * 16f - player.height);
		player.position = new Vector2(localPixelX, Math.Clamp(pixelY, 0f, maxPixelY));
		player.oldPosition = player.position + player.BlehOldPositionFixer;
		player.velocity = Vector2.Zero;
		if (Main.netMode == NetmodeID.Server && Netplay.Clients[player.whoAmI].State == PlayingState)
			RemoteClient.CheckSection(player.whoAmI, player.Center);
		player.fallStart = (int)(player.position.Y / 16f);
		player.fallStart2 = player.fallStart;
		if (player.whoAmI == Main.myPlayer)
		{
			Main.screenPosition = player.Center - new Vector2(Main.screenWidth / 2f, Main.screenHeight / 2f);
		}
		return true;
	}

	public bool TryTeleportationPotionWithinLoadedView(Player player)
	{
		if (!IsInfiniteWorld)
		{
			return false;
		}

		if (!CanOverridePlayerTeleport(player))
		{
			return false;
		}

		if (UsesRemoteWindowState)
		{
			return true;
		}

		int playerX = (int)Math.Floor(player.Center.X / 16d);
		if (!_window!.TryGetLocalSegment(playerX, out int segmentStart, out int segmentEnd))
			return false;

		int safePadding = Math.Clamp(RecenterThresholdTiles + 16, 100, Math.Max(100, (segmentEnd - segmentStart) / 4));
		if (_window.IsContiguous)
			safePadding = Math.Max(100, RecenterThresholdTiles + 16);
		int startX = segmentStart + safePadding;
		int endExclusive = segmentEnd - safePadding;
		if (endExclusive <= startX)
		{
			return false;
		}

		int rangeX = endExclusive - startX;
		int rangeY = Math.Max(1, Main.UnderworldLayer - 100);
		bool canSpawn = false;
		Vector2 target = player.CheckForGoodTeleportationSpot(ref canSpawn, startX, rangeX, 100, rangeY, new Player.RandomTeleportationAttemptSettings
		{
			avoidLava = true,
			avoidHurtTiles = true,
			maximumFallDistanceFromOrignalPoint = 100,
			attemptsBeforeGivingUp = 1000
		});
		TeleportPlayer(player, canSpawn ? target : player.position, TeleportationStyleID.TeleportationPotion, !canSpawn);
		return true;
	}

	private bool TryProjectSavedPlayerSpawnIntoWindow(Player player, out int localTileX, out int localTileY)
	{
		localTileX = 0;
		localTileY = 0;
		InfiniteWorldPlayer infinitePlayer = player.GetModPlayer<InfiniteWorldPlayer>();
		if (!infinitePlayer.TryGetSavedPositionForCurrentWorld(out double globalPixelX, out float pixelY))
		{
			return false;
		}

		// 尽量与原版 Spawn_SetPosition 的逆运算保持一致：
		// X = floorX * 16 + 8 - width / 2，Y = floorY * 16 - height。
		long spawnGlobalTileX = (long)Math.Round((globalPixelX + player.width / 2d - 8d) / 16d, MidpointRounding.AwayFromZero);
		int spawnTileY = Math.Clamp((int)Math.Round((pixelY + player.height) / 16f, MidpointRounding.AwayFromZero), 0, Main.maxTilesY - 1);
		if (!MoveWindowToContain(spawnGlobalTileX, player))
		{
			return false;
		}

		localTileX = _window!.ToLocalX(spawnGlobalTileX);
		localTileY = spawnTileY;
		if (!WorldGen.InWorld(localTileX, localTileY, 0))
		{
			return false;
		}
		return true;
	}

	private bool TryCaptureWorldSpawnTruthFromMain()
	{
		if (!IsInfiniteWorld)
		{
			return false;
		}

		if (Main.spawnTileY < 0 || (_window != null && !_window.ContainsLocal(Main.spawnTileX, Main.spawnTileY)))
		{
			return false;
		}

		_worldSpawnGlobalX = _window == null
			? Main.spawnTileX
			: _window.ToGlobalX(Main.spawnTileX);
		_worldSpawnTileY = Main.spawnTileY;
		_hasWorldSpawn = true;
		return true;
	}

	private bool TryProjectGlobalTileIntoCurrentWindow(long globalTileX, int tileY, out int localTileX, out int localTileY)
	{
		localTileX = 0;
		localTileY = tileY;
		if (!IsInfiniteWorld || _window == null || !_window.ContainsGlobal(globalTileX, 0))
		{
			return false;
		}

		localTileX = _window.ToLocalX(globalTileX);
		return WorldGen.InWorld(localTileX, localTileY, 0);
	}

	private bool TryProjectGlobalTileIntoWindow(Player player, long globalTileX, int tileY, out int localTileX, out int localTileY)
	{
		localTileX = 0;
		localTileY = tileY;
		if (!IsInfiniteWorld)
		{
			return false;
		}

		EnsureRuntime();
		if (_window == null || !MoveWindowToContain(globalTileX, player))
		{
			return false;
		}

		localTileX = _window.ToLocalX(globalTileX);
		localTileY = tileY;
		return WorldGen.InWorld(localTileX, localTileY, 0);
	}

	internal bool TrySetInfiniteBedSpawn(Player player, int localTileX, int tileY)
	{
		if (!IsInfiniteWorld || _window == null || !_window.ContainsLocal(localTileX, tileY))
		{
			return false;
		}

		long globalTileX = _window.ToGlobalX(localTileX);
		player.GetModPlayer<InfiniteWorldPlayer>().SetInfiniteBedSpawn(globalTileX, tileY);
		return true;
	}

	internal bool TryProjectInfiniteBedSpawnIntoWindow(Player player, out int localTileX, out int localTileY)
	{
		InfiniteWorldPlayer infinitePlayer = player.GetModPlayer<InfiniteWorldPlayer>();
		if (!infinitePlayer.TryGetInfiniteBedSpawn(out long globalTileX, out int tileY))
		{
			localTileX = 0;
			localTileY = 0;
			return false;
		}

		return TryProjectGlobalTileIntoWindow(player, globalTileX, tileY, out localTileX, out localTileY);
	}

	internal void MigrateLegacyBedSpawn(Player player)
	{
		InfiniteWorldPlayer infinitePlayer = player.GetModPlayer<InfiniteWorldPlayer>();
		if (infinitePlayer.TryGetInfiniteBedSpawn(out _, out _))
		{
			return;
		}

		if (player.SpawnX < 0 || player.SpawnY < 0)
		{
			return;
		}

		TrySetInfiniteBedSpawn(player, player.SpawnX, player.SpawnY);
	}

	private bool CanOverridePlayerTeleport(Player player)
	{
		return _initialized && _window != null && !Main.gameMenu && player.active && !player.dead;
	}

	private static void TeleportPlayer(Player player, Vector2 position, int style, bool failed)
	{
		player.Teleport(position, style);
		player.velocity = Vector2.Zero;
		if (Main.netMode == NetmodeID.Server)
		{
			RemoteClient.CheckSection(player.whoAmI, player.position);
			NetMessage.SendData(MessageID.TeleportEntity, -1, -1, null, 0, player.whoAmI, position.X, position.Y, style, failed ? 1 : 0);
		}
	}

	private static void GrowCactusDetour(GrowCactusOrig orig, int i, int j)
	{
		if (!ModContent.GetInstance<InfiniteWorldSystem>().IsInfiniteWorld)
		{
			orig(i, j);
			return;
		}

		if (!IsSafeCactusGrowthLocation(i, j))
		{
			return;
		}

		orig(i, j);
	}

	private static void CheckModTileDetour(CheckModTileOrig orig, int i, int j, int type)
	{
		if (!ModContent.GetInstance<InfiniteWorldSystem>().IsInfiniteWorld)
		{
			orig(i, j, type);
			return;
		}

		if (_modTileCheckDepth > 0)
		{
			return;
		}

		_modTileCheckDepth++;
		try
		{
			orig(i, j, type);
		}
		finally
		{
			_modTileCheckDepth--;
		}
	}

	private static void TeleportationPotionDetour(TeleportationPotionOrig orig, Player self)
	{
		if (!ModContent.GetInstance<InfiniteWorldSystem>().TryTeleportationPotionWithinLoadedView(self))
		{
			orig(self);
		}
	}

	private static bool SpawnGetPositionAtWorldSpawnDetour(SpawnGetPositionAtWorldSpawnOrig orig, Player self, ref int floorX, ref int floorY)
	{
		InfiniteWorldSystem system = ModContent.GetInstance<InfiniteWorldSystem>();
		RespawnDestination? prepared = _spawnContextDepth > 0 && _currentSpawnContext == PlayerSpawnContext.ReviveFromDeath
			&& _currentSpawningPlayer == self.whoAmI ? self.GetModPlayer<InfiniteWorldPlayer>().PreparedRespawn : null;
		bool projected = system.IsInfiniteWorld && system._initialized && !Main.gameMenu && system._hasWorldSpawn
			&& (system._window!.ContainsGlobal(system._worldSpawnGlobalX, system._worldSpawnTileY)
				|| (Main.netMode == NetmodeID.SinglePlayer && system.MoveWindowToContain(system._worldSpawnGlobalX, self)));
		bool foundSafeSpawn = false;
		if (projected && prepared is { IsBed: false } destination)
		{
			floorX = system._window!.ToLocalX(destination.Tile.X);
			floorY = destination.Tile.Y;
		}
		else if (projected)
		{
			int previousX = Main.spawnTileX;
			int previousY = Main.spawnTileY;
			try
			{
				// 原版从 Main 取搜索起点。找不到净空时，原版继续用传入的地板坐标。
				floorX = Main.spawnTileX = system._window!.ToLocalX(system._worldSpawnGlobalX);
				floorY = Main.spawnTileY = system._worldSpawnTileY;
				if (floorX > 0 && floorX < Main.maxTilesX - 1 && floorY >= WorldSpawnSearchUp + WorldSpawnClearance
					&& floorY <= Main.maxTilesY - WorldSpawnSearchDown)
					foundSafeSpawn = orig(self, ref floorX, ref floorY);
			}
			finally
			{
				Main.spawnTileX = previousX;
				Main.spawnTileY = previousY;
			}

			int clearFloor = floorX > 0 && floorX < Main.maxTilesX - 1 ? FindClearWorldSpawnFloor(floorX, floorY) : -1;
			if (clearFloor < 0 && system._window!.TryGetLocalSegment(floorX, out int start, out int end))
			{
				for (int offset = 1; offset < RespawnWindowPaddingTiles && clearFloor < 0; offset++)
				{
					int candidate = floorX - offset;
					if (candidate > start)
						clearFloor = FindClearWorldSpawnFloor(candidate, floorY);
					if (clearFloor < 0 && floorX + offset < end - 1)
					{
						candidate = floorX + offset;
						clearFloor = FindClearWorldSpawnFloor(candidate, floorY);
					}
					if (clearFloor >= 0)
						floorX = candidate;
				}
			}
			if (clearFloor >= 0 && clearFloor != floorY)
			{
				floorY = clearFloor;
				foundSafeSpawn = true;
			}
		}
		else
		{
			foundSafeSpawn = orig(self, ref floorX, ref floorY);
		}
		return foundSafeSpawn;
	}

	private static void SpawnDetour(SpawnOrig orig, Player self, PlayerSpawnContext context)
	{
		InfiniteWorldSystem system = ModContent.GetInstance<InfiniteWorldSystem>();
		if (!system.IsInfiniteWorld)
		{
			orig(self, context);
			return;
		}

		InfiniteWorldPlayer infinitePlayer = self.GetModPlayer<InfiniteWorldPlayer>();
		if (context == PlayerSpawnContext.SpawningIntoWorld)
			system.PrepareServerJoinSpawn(self);
		bool reviving = context == PlayerSpawnContext.ReviveFromDeath;
		if (reviving && UsesRemoteWindowState && self.whoAmI == Main.myPlayer && !system.IsClientRespawnReady(infinitePlayer))
			return;

		if (reviving && Main.netMode == NetmodeID.Server && infinitePlayer.PreparedRespawn is RespawnDestination destination)
		{
			self.SpawnX = system._window!.ToLocalX(destination.Tile.X);
			self.SpawnY = destination.Tile.Y;
		}

		int previousDepth = _spawnContextDepth;
		PlayerSpawnContext previousContext = _currentSpawnContext;
		int previousPlayer = _currentSpawningPlayer;
		_spawnContextDepth++;
		_currentSpawnContext = context;
		_currentSpawningPlayer = self.whoAmI;
		try
		{
			using MapLightTransition mapLightTransition = !Main.dedServ && self.whoAmI == Main.myPlayer
				? new(system, waitForLocalPlayer: true) : default;
			orig(self, context);
			if (reviving)
			{
				infinitePlayer.PreparedRespawn = null;
				infinitePlayer.AwaitingRespawn = false;
				infinitePlayer.NextRespawnRequest = 0;
			}
			if (context == PlayerSpawnContext.SpawningIntoWorld)
			{
				self.GetModPlayer<InfiniteWorldPlayer>().TryRestoreSavedSpawnPlacement(system);
			}
		}
		finally
		{
			_spawnContextDepth = previousDepth;
			_currentSpawnContext = previousContext;
			_currentSpawningPlayer = previousPlayer;
		}
	}

	private static void FindSpawnDetour(FindSpawnOrig orig, Player self)
	{
		orig(self);

		InfiniteWorldSystem system = ModContent.GetInstance<InfiniteWorldSystem>();
		if (!system.IsInfiniteWorld)
		{
			return;
		}

		if (_spawnContextDepth > 0 && _currentSpawningPlayer == self.whoAmI && _currentSpawnContext == PlayerSpawnContext.ReviveFromDeath
			&& self.GetModPlayer<InfiniteWorldPlayer>().PreparedRespawn is RespawnDestination destination)
		{
			self.SpawnX = destination.IsBed ? system._window!.ToLocalX(destination.Tile.X) : -1;
			self.SpawnY = destination.IsBed ? destination.Tile.Y : -1;
			return;
		}

		if (IsPlayerSpawningIntoWorld(self) && system.TryProjectSavedPlayerSpawnIntoWindow(self, out int savedLocalTileX, out int savedLocalTileY))
		{
			self.SpawnX = savedLocalTileX;
			self.SpawnY = savedLocalTileY;
			return;
		}

		system.MigrateLegacyBedSpawn(self);
		if (!system.TryProjectInfiniteBedSpawnIntoWindow(self, out int localTileX, out int localTileY))
		{
			return;
		}

		self.SpawnX = localTileX;
		self.SpawnY = localTileY;
	}

	private static void ChangeSpawnDetour(ChangeSpawnOrig orig, Player self, int x, int y)
	{
		InfiniteWorldSystem system = ModContent.GetInstance<InfiniteWorldSystem>();
		if (system.IsInfiniteWorld)
		{
			system.TrySetInfiniteBedSpawn(self, x, y);
		}

		orig(self, x, y);
	}

	private static void RemoveSpawnDetour(RemoveSpawnOrig orig, Player self)
	{
		InfiniteWorldSystem system = ModContent.GetInstance<InfiniteWorldSystem>();
		if (system.IsInfiniteWorld)
		{
			self.GetModPlayer<InfiniteWorldPlayer>().ClearInfiniteBedSpawn();
		}

		orig(self);
	}

	private static void SpawnMapLayerDrawDetour(SpawnMapLayerDrawOrig orig, SpawnMapLayer self, ref MapOverlayDrawContext context, ref string text)
	{
		InfiniteWorldSystem system = ModContent.GetInstance<InfiniteWorldSystem>();
		if (!system.IsInfiniteWorld)
		{
			orig(self, ref context, ref text);
			return;
		}

		if (!system._hasWorldSpawn)
		{
			system.TryCaptureWorldSpawnTruthFromMain();
		}

		if (system._hasWorldSpawn
			&& system.TryProjectGlobalTileIntoCurrentWindow(system._worldSpawnGlobalX, system._worldSpawnTileY, out int worldSpawnX, out int worldSpawnY)
			&& context.Draw(TextureAssets.SpawnPoint.Value, new Vector2(worldSpawnX, worldSpawnY), Alignment.Bottom).IsMouseOver)
		{
			text = Language.GetTextValue("UI.SpawnPoint");
		}

		Player localPlayer = Main.LocalPlayer;
		system.MigrateLegacyBedSpawn(localPlayer);
		InfiniteWorldPlayer infinitePlayer = localPlayer.GetModPlayer<InfiniteWorldPlayer>();
		if (infinitePlayer.TryGetInfiniteBedSpawn(out long bedGlobalTileX, out int bedTileY)
			&& system.TryProjectGlobalTileIntoCurrentWindow(bedGlobalTileX, bedTileY, out int bedSpawnX, out int bedSpawnY)
			&& context.Draw(TextureAssets.SpawnBed.Value, new Vector2(bedSpawnX, bedSpawnY), Alignment.Bottom).IsMouseOver)
		{
			text = Language.GetTextValue("UI.SpawnBed");
		}
	}

	private static void SpawnNPCDetour(SpawnNPCOrig orig)
	{
		InfiniteWorldSystem system = ModContent.GetInstance<InfiniteWorldSystem>();
		if (!system.IsInfiniteWorld)
		{
			orig();
			return;
		}

		if (!system.TryApplyPerViewNearbyNpcCounts(out float[] originalNearbyNpcCounts, out bool[] activeBeforeSpawn))
		{
			orig();
			return;
		}

		try
		{
			orig();
		}
		finally
		{
			system.AssignNewNpcSpawnLimitViews(activeBeforeSpawn);
			RestoreNearbyNpcCounts(originalNearbyNpcCounts);
		}
	}

	private static bool StructureCanPlaceDetour(StructureCanPlaceOrig orig, StructureMap self, Rectangle area, bool[] validTiles, int padding)
	{
		if (!ModContent.GetInstance<InfiniteWorldSystem>().IsInfiniteWorld)
		{
			return orig(self, area, validTiles, padding);
		}

		if (!IsStructurePlacementInTileMap(area, padding))
		{
			return false;
		}

		try
		{
			return orig(self, area, validTiles, padding);
		}
		catch (IndexOutOfRangeException)
		{
			return false;
		}
	}

	private static void HardUpdateWorldDetour(HardUpdateWorldOrig orig, int i, int j)
	{
		if (!Main.hardMode || i < 0 || i >= Main.maxTilesX || j < 0 || j >= Main.maxTilesY)
		{
			orig(i, j);
			return;
		}

		int tileType = Main.tile[i, j].TileType;
		if (!BiomeSpreadLimiter.IsSpreadingSourceTile(tileType))
		{
			orig(i, j);
			return;
		}

		InfiniteWorldSystem? system = ModContent.GetInstance<InfiniteWorldSystem>();
		if (system == null || !system.IsInfiniteWorld || system._window == null)
		{
			orig(i, j);
			return;
		}

		// 确定性生成模式下，群系蔓延伸用原版的全局范围判定。
		orig(i, j);
	}

	private static void BroadcastLiquidsDetour(BroadcastLiquidsOrig orig, HashSet<int> changes)
	{
		// NetPacket 的 16 位长度包含 5 字节头、2 字节计数和每格 6 字节数据。
		const int maxChanges = (ushort.MaxValue - 5 - sizeof(ushort)) / (sizeof(int) + 2 * sizeof(byte));
		if (changes.Count <= maxChanges || !ModContent.GetInstance<InfiniteWorldSystem>().IsInfiniteWorld)
		{
			orig(changes);
		}
		else
		{
			HashSet<int> batch = new(maxChanges);
			foreach (int coordinate in changes)
			{
				batch.Add(coordinate);
				if (batch.Count < maxChanges) continue;
				orig(batch);
				batch.Clear();
			}
			if (batch.Count != 0) orig(batch);
		}
	}

	private static void LiquidUpdateDetour(LiquidUpdateOrig orig, Liquid self)
	{
		InfiniteWorldSystem? system = ModContent.GetInstance<InfiniteWorldSystem>();
		if (system == null || !system.IsInfiniteWorld || system._window == null)
		{
			orig(self);
			return;
		}

		// 非水液体流动可能留下带类型的干格，也可能把扩展 ID 带到相邻区块。
		if (!UsesRemoteWindowState && system._window.ContainsLocal(self.x, self.y) && Main.tile[self.x, self.y].LiquidType != LiquidID.Water)
			system.MarkLocalAreaDirty(self.x - LiquidSpreadRadius, self.y - 1, self.x + LiquidSpreadRadius, self.y + 1);
		system.CaptureOutboundLiquidFlow(self);
		orig(self);
		system.CaptureOutboundLiquidFlow(self);
	}

	private void CaptureOutboundLiquidFlow(Liquid liquid)
	{
		if (_window == null || _store == null || liquid == null || !_window.ContainsLocal(liquid.x, liquid.y) ||
			!_window.TryGetLocalSegment(liquid.x, out int start, out int end))
		{
			return;
		}

		Tile sourceTile = Main.tile[liquid.x, liquid.y];
		if (sourceTile == null || sourceTile.LiquidAmount == 0)
		{
			return;
		}

		long first = _window.ToGlobalX(start);
		long last = _window.ToGlobalX(end - 1);
		if (liquid.x - start < LiquidCrossViewEdgePadding && first > long.MinValue && !_window.ContainsGlobal(first - 1, liquid.y))
		{
			TryCaptureOutboundLiquidUpdate(sourceTile, first - 1, liquid.y);
		}

		if (end - 1 - liquid.x < LiquidCrossViewEdgePadding && last < long.MaxValue && !_window.ContainsGlobal(last + 1, liquid.y))
		{
			TryCaptureOutboundLiquidUpdate(sourceTile, last + 1, liquid.y);
		}
	}

	/// <summary>主线程只读查询。活动投影可包含尚未写回的修改，未生成的远区不视为空气。</summary>
	public bool TryReadGlobalTile(GlobalTilePosition position, out TileSnapshot tile)
	{
		TileSnapshot? snapshot = null;
		if (_initialized && _window != null && !UsesRemoteWindowState && IsInfiniteWorld &&
			(uint)position.Y < (uint)_window.Height)
		{
			if (_window.ContainsGlobal(position.X, position.Y))
				snapshot = TileSnapshotAdapter.Capture(Main.tile[_window.ToLocalX(position.X), position.Y]);
			else if (_store is TwldChunkStore store)
				snapshot = store.ReadTile(position, _geometry);
		}
		tile = snapshot.GetValueOrDefault();
		return snapshot.HasValue;
	}

	private void TryCaptureOutboundLiquidUpdate(Tile sourceTile, long globalX, int y)
	{
		if (!TryReadGlobalTile(new GlobalTilePosition(globalX, y), out TileSnapshot snapshot) ||
			snapshot.LiquidAmount == 0 || snapshot.LiquidType != sourceTile.LiquidType)
			return;

		// 只有需要写入延迟队列的候选才复制区块。
		ChunkData? chunk = LoadStoredChunk(_geometry.GetChunkCoord(globalX, y));
		if (chunk == null || chunk.Liquids.Exists(liquid => liquid.GlobalX == globalX && liquid.Y == y))
			return;

		chunk.Liquids.Add(new StoredLiquid
		{
			GlobalX = globalX,
			Y = y,
			Deferred = true
		});
		chunk.Dirty = true;
		SaveChunk(chunk);
	}

	private static void WOFTongueDetour(WOFTongueOrig orig, Player self)
	{
		InfiniteWorldSystem? system = ModContent.GetInstance<InfiniteWorldSystem>();
		if (system == null || !system.IsInfiniteWorld || system._window == null)
		{
			orig(self);
			return;
		}

		if (Main.wofNPCIndex < 0 || !Main.npc[Main.wofNPCIndex].active)
		{
			return;
		}

		NPC wof = Main.npc[Main.wofNPCIndex];
		int playerX = (int)Math.Floor(self.Center.X / 16d);
		int wofX = (int)Math.Floor(wof.Center.X / 16d);
		if (!system._window.TryGetLocalSegment(playerX, out int start, out int end) || wofX < start || wofX >= end)
			return;

		float savedX = wof.position.X;
		float safeMin = start * 16f + 700f;
		float safeMax = (end - 40) * 16f;

		if (wof.position.X < safeMin)
		{
			wof.position.X = safeMin;
		}
		else if (wof.position.X > safeMax)
		{
			wof.position.X = safeMax;
		}

		try
		{
			orig(self);
		}
		finally
		{
			wof.position.X = savedX;
		}
	}

	private static bool IsStructurePlacementInTileMap(Rectangle area, int padding)
	{
		long left = (long)area.X - padding;
		long top = (long)area.Y - padding;
		long right = (long)area.X + area.Width + padding;
		long bottom = (long)area.Y + area.Height + padding;
		return right > left &&
			bottom > top &&
			left >= 0L &&
			top >= 0L &&
			right <= Main.tile.Width &&
			bottom <= Main.tile.Height &&
			right <= Main.maxTilesX &&
			bottom <= Main.maxTilesY;
	}

	private bool TryApplyPerViewNearbyNpcCounts(out float[] originalNearbyNpcCounts, out bool[] activeBeforeSpawn)
	{
		originalNearbyNpcCounts = Array.Empty<float>();
		activeBeforeSpawn = Array.Empty<bool>();
		if (!IsInfiniteWorld || _window == null || Main.gameMenu || Main.netMode == NetmodeID.MultiplayerClient)
		{
			return false;
		}

		EnsureNpcSpawnLimitViews();
		ClearInactiveNpcSpawnLimitViews();
		originalNearbyNpcCounts = new float[Main.maxPlayers];
		activeBeforeSpawn = CaptureActiveNpcSlots();
		for (int i = 0; i < Main.maxPlayers; i++)
		{
			Player player = Main.player[i];
			if (player == null)
			{
				continue;
			}

			originalNearbyNpcCounts[i] = player.nearbyActiveNPCs;
			if (player.active && !player.dead)
			{
				player.nearbyActiveNPCs = CountNearbyNpcsInCurrentSpawnLimitView(player);
			}
		}

		return true;
	}

	private static void RestoreNearbyNpcCounts(float[] originalNearbyNpcCounts)
	{
		for (int i = 0; i < originalNearbyNpcCounts.Length && i < Main.maxPlayers; i++)
		{
			Player player = Main.player[i];
			if (player != null)
			{
				player.nearbyActiveNPCs = originalNearbyNpcCounts[i];
			}
		}
	}

	private static bool IsPlayerSpawningIntoWorld(Player player)
	{
		return _spawnContextDepth > 0
			&& _currentSpawnContext == PlayerSpawnContext.SpawningIntoWorld
			&& _currentSpawningPlayer == player.whoAmI;
	}

	private static bool[] CaptureActiveNpcSlots()
	{
		bool[] activeSlots = new bool[Main.npc.Length];
		for (int i = 0; i < Main.npc.Length; i++)
		{
			NPC npc = Main.npc[i];
			activeSlots[i] = npc != null && npc.active;
		}

		return activeSlots;
	}

	private float CountNearbyNpcsInCurrentSpawnLimitView(Player player)
	{
		Rectangle activeRange = GetNpcActiveRange(player);
		float nearbyNpcSlots = 0f;
		for (int i = 0; i < Main.npc.Length; i++)
		{
			NPC npc = Main.npc[i];
			if (!CountsTowardSpawnLimit(npc) || !activeRange.Intersects(npc.Hitbox) || !IsNpcInCurrentSpawnLimitView(i, player))
			{
				continue;
			}

			nearbyNpcSlots += GetNpcSpawnSlots(npc);
		}

		return nearbyNpcSlots;
	}

	private static Rectangle GetNpcActiveRange(Player player)
	{
		int activeRangeX = (int)(NPC.sWidth * 2.1);
		int activeRangeY = (int)(NPC.sHeight * 2.1);
		return new Rectangle((int)(player.Center.X - activeRangeX), (int)(player.Center.Y - activeRangeY), activeRangeX * 2, activeRangeY * 2);
	}

	private static bool CountsTowardSpawnLimit(NPC npc)
	{
		return npc != null && npc.active && !npc.townNPC && npc.type != NPCID.BoundGoblin && npc.type != NPCID.BoundWizard && npc.type != NPCID.BoundMechanic && npc.releaseOwner == byte.MaxValue && npc.lifeMax > 0;
	}

	private bool IsNpcInCurrentSpawnLimitView(int npcIndex, Player player)
	{
		bool nearby;
		if (_window is { IsContiguous: false } segmented)
		{
			int playerX = (int)Math.Floor(player.Center.X / 16d);
			int npcX = (int)Math.Floor(Main.npc[npcIndex].Center.X / 16d);
			nearby = segmented.TryGetLocalSegment(playerX, out int start, out int end) && npcX >= start && npcX < end;
		}
		else
		{
			long originX = npcIndex < _npcSpawnLimitViewOrigins.Length ? _npcSpawnLimitViewOrigins[npcIndex] : UnassignedNpcSpawnLimitView;
			nearby = originX == UnassignedNpcSpawnLimitView || (_window != null && originX == _window.OriginX);
		}
		return nearby;
	}

	private static float GetNpcSpawnSlots(NPC npc)
	{
		float slots = npc.npcSlots;
		if (Main.slimeRain && npc.type >= NPCID.None && npc.type < Main.slimeRainNPC.Length && Main.slimeRainNPC[npc.type])
		{
			slots *= Main.slimeRainNPCSlots;
		}

		return slots;
	}

	private void AssignNewNpcSpawnLimitViews(bool[] activeBeforeSpawn)
	{
		if (!TryGetWindowOrigin(out long originX))
		{
			return;
		}

		EnsureNpcSpawnLimitViews();
		for (int i = 0; i < Main.npc.Length && i < activeBeforeSpawn.Length; i++)
		{
			NPC npc = Main.npc[i];
			if (npc != null && npc.active && !activeBeforeSpawn[i])
			{
				_npcSpawnLimitViewOrigins[i] = originX;
			}
		}
	}

	private void AssignUntrackedNpcSpawnLimitViews()
	{
		if (!TryGetWindowOrigin(out long originX))
		{
			return;
		}

		EnsureNpcSpawnLimitViews();
		for (int i = 0; i < Main.npc.Length && i < _npcSpawnLimitViewOrigins.Length; i++)
		{
			NPC npc = Main.npc[i];
			if (npc == null || !npc.active || _npcSpawnLimitViewOrigins[i] != UnassignedNpcSpawnLimitView)
			{
				continue;
			}

			int tileX = (int)(npc.position.X / 16f);
			int tileY = (int)(npc.position.Y / 16f);
			if (_window?.ContainsLocal(tileX, tileY) == true)
			{
				_npcSpawnLimitViewOrigins[i] = originX;
			}
		}
	}

	internal static void AssignNpcCurrentView(NPC npc)
	{
		if (npc == null || !ModContent.GetInstance<InfiniteWorldSystem>().TryGetWindowOrigin(out long originX))
		{
			return;
		}

		EnsureNpcSpawnLimitViews();
		int npcIndex = npc.whoAmI;
		if (npcIndex >= 0 && npcIndex < _npcSpawnLimitViewOrigins.Length)
		{
			_npcSpawnLimitViewOrigins[npcIndex] = originX;
		}
	}

	internal bool TryGetCurrentLayout(out ActiveWindow window)
	{
		window = _window!;
		return IsInfiniteWorld && window != null;
	}

	internal bool TryGetWindowOrigin(out long originX)
	{
		if (!IsInfiniteWorld)
		{
			originX = 0L;
			return false;
		}

		bool contiguous = _window?.IsContiguous == true;
		originX = contiguous ? _window!.OriginX : 0L;
		return contiguous;
	}

	internal bool TryGetDebugViewSnapshot(out ActiveWindow window, out ChunkCoord[] activeChunks, out int chunkWidth, out int chunkHeight, out int recenterThresholdTiles)
	{
		chunkWidth = _geometry.Width;
		chunkHeight = _geometry.Height;
		recenterThresholdTiles = RecenterThresholdTiles;
		activeChunks = Array.Empty<ChunkCoord>();
		window = _window ?? CreateActiveWindow(0L, Main.maxTilesX, Main.maxTilesY);
		if (!IsInfiniteWorld || _window == null)
		{
			return false;
		}

		activeChunks = EnumerateActiveChunks().ToArray();
		return true;
	}

	private static void EnsureNpcSpawnLimitViews()
	{
		if (_npcSpawnLimitViewOrigins.Length == Main.npc.Length)
		{
			return;
		}

		_npcSpawnLimitViewOrigins = new long[Main.npc.Length];
		ResetNpcSpawnLimitViews();
	}

	private static void ResetNpcSpawnLimitViews()
	{
		EnsureNpcSpawnLimitViews();
		Array.Fill(_npcSpawnLimitViewOrigins, UnassignedNpcSpawnLimitView);
	}

	private static void ClearInactiveNpcSpawnLimitViews()
	{
		EnsureNpcSpawnLimitViews();
		for (int i = 0; i < Main.npc.Length && i < _npcSpawnLimitViewOrigins.Length; i++)
		{
			NPC npc = Main.npc[i];
			if (npc == null || !npc.active)
			{
				_npcSpawnLimitViewOrigins[i] = UnassignedNpcSpawnLimitView;
			}
		}
	}

	private static bool IsSafeCactusGrowthLocation(int i, int j)
	{
		return WorldGen.InWorld(i, j, Math.Max(WorldGen.cactusWaterWidth, WorldGen.cactusWaterHeight));
	}

	private void UpdateDynamicWorldBounds()
	{
		// 多人布局只发布已就绪列。另一端没有平移余量时，收紧全服边界会把已落位玩家挤出原列。
		bool lockEdges = Main.netMode == NetmodeID.SinglePlayer && _window?.IsContiguous == true && _initialized && _store != null;
		_boundaries.Apply(_window, lockEdges, _leftEdgeGenerated, _rightEdgeGenerated);
	}

	private void RefreshDynamicBoundaryCoverage()
	{
		if (UsesRemoteWindowState)
		{
			return;
		}

		if (_window == null || _store == null)
		{
			_leftEdgeGenerated = false;
			_rightEdgeGenerated = false;
			InvalidateBoundaryCoverage();
			return;
		}

		if (_boundaryCoverageLayout == _window)
			return;

		_leftEdgeGenerated = _window.IsContiguous && TryEnsureRecenterTargetWindowReady(-1, generateMissing: false);
		_rightEdgeGenerated = _window.IsContiguous && TryEnsureRecenterTargetWindowReady(1, generateMissing: false);
		_boundaryCoverageLayout = _window;
	}

	private void PrepareNearbyRecenterTargetWindows()
	{
		if (_window == null || Main.gameMenu || UsesRemoteWindowState)
		{
			return;
		}

		if (!_window.IsContiguous)
		{
			for (int i = 0; i < Main.maxPlayers; i++)
			{
				Player player = Main.player[i];
				if (player.active && !player.dead)
					TryRecenterAroundSegment(player, preloadOnly: true);
			}
			return;
		}

		bool prepareLeft = false;
		bool prepareRight = false;
		for (int i = 0; i < Main.maxPlayers; i++)
		{
			Player player = Main.player[i];
			if (!player.active || player.dead)
			{
				continue;
			}

			int playerTileX = (int)(player.Center.X / 16f);
			prepareLeft |= IsNearLeftRecenterBoundary(playerTileX);
			prepareRight |= IsNearRightRecenterBoundary(playerTileX);
		}

		if (Main.netMode != NetmodeID.Server && !Main.dedServ)
		{
			int screenLeftTile = (int)(Main.screenPosition.X / 16f);
			int screenRightTile = (int)((Main.screenPosition.X + Main.screenWidth) / 16f);
			prepareLeft |= IsNearLeftRecenterBoundary(screenLeftTile);
			prepareRight |= IsNearRightRecenterBoundary(screenRightTile);
		}

		if (prepareLeft)
		{
			TryEnsureRecenterTargetWindowReady(-1, generateMissing: true);
		}

		if (prepareRight)
		{
			TryEnsureRecenterTargetWindowReady(1, generateMissing: true);
		}

		if (prepareLeft || prepareRight)
		{
			RefreshDynamicBoundaryCoverage();
		}
	}

	private void RefreshPlayerChunkDemand()
	{
		ActiveWindow window = _window!;
		_demandSources.Clear();
		for (int i = 0; i < Main.maxPlayers; i++)
		{
			Player player = Main.player[i];
			if (!player.active)
				continue;

			InfiniteWorldPlayer peer = player.GetModPlayer<InfiniteWorldPlayer>();
			if (player.dead && peer.PreparedRespawn is RespawnDestination spawn)
				_demandSources.Add(_geometry.GetChunkCoord(spawn.Tile.X, spawn.Tile.Y));
			if (player.dead)
				continue;

			// 未获得槽位的目标只登记位置，不为其临时出生点和远区提交预取。
			if (peer.AwaitingRestoreAck && !peer.JoinPlaced)
				continue;
			int x = (int)Math.Floor(player.Center.X / 16d);
			int y = Math.Clamp((int)Math.Floor(player.Center.Y / 16d), 0, window.Height - 1);
			if (window.ContainsLocal(x, y))
				_demandSources.Add(_geometry.GetChunkCoord(window.ToGlobalX(x), y));
		}

		int rows = ChunkGeometry.FloorDiv(window.Height - 1, _geometry.Height) + 1;
		_playerDemand.Refresh(_demandSources, rows);
		int available = _chunkPump!.ReconcileBackground(_playerDemand.Required, _joinChunks);
		foreach (ChunkCoord coord in _joinChunks)
		{
			if (available <= 0)
				break;
			if (_chunkPump.Request(coord, ChunkGenPriority.Background))
				available--;
		}
		IReadOnlyList<ChunkCoord> ordered = _playerDemand.Ordered;
		for (int i = 0; i < ordered.Count && available > 0; i++)
		{
			ChunkCoord coord = ordered[i];
			if (window.ContainsGlobal(_geometry.GetChunkStartX(coord), 0) || _store!.Exists(coord))
				continue;
			if (_chunkPump.Request(coord, ChunkGenPriority.Background))
				available--;
		}
	}

	private bool IsNearLeftRecenterBoundary(int tileX)
	{
		return tileX < GetRecenterPreloadThresholdTiles();
	}

	private bool IsNearRightRecenterBoundary(int tileX)
	{
		return tileX > _window!.Width - GetRecenterPreloadThresholdTiles();
	}

	/// <summary>
	/// recenter 的预生成起点（距窗口边缘的格数）。
	/// 必须显著大于 recenter 触发点（<see cref="RecenterThresholdTiles"/>）：
	/// 否则 entering chunk 会全压在触发之后才生成，玩家先撞软墙、再看到地形补上来。
	/// </summary>
	private int GetRecenterPreloadThresholdTiles()
	{
		int width = _window!.Width;
		int padded = RecenterThresholdTiles + DynamicBoundaryPaddingChunks * _geometry.Width / 2;
		int byWidth = width / 3;
		return Math.Clamp(Math.Max(padded, byWidth), 64, Math.Max(64, width / 2));
	}

	private bool TryEnsureRecenterTargetWindowReady(int direction, bool generateMissing)
	{
		if (_window?.IsContiguous != true || _store == null)
		{
			return false;
		}

		if (generateMissing && UsesRemoteWindowState)
		{
			return false;
		}

		int shiftTiles = GetRecenterShiftTiles();
		long firstColumn = _geometry.GetChunkCoord(_window.ToGlobalX(0), 0).X;
		long pastLastColumn = firstColumn + _window.Width / _geometry.Width;
		int count = shiftTiles / _geometry.Width;
		long start = direction < 0 ? firstColumn - count : pastLastColumn;
		return TryEnsureRecenterColumnsReady(start, count, generateMissing);
	}

	private bool TryEnsureRecenterColumnsReady(long start, int count, bool generateMissing)
	{
		int lastRow = ChunkGeometry.FloorDiv(_window!.Height - 1, _geometry.Height);
		bool ready = true;
		for (long column = start; column < start + count; column++)
		{
			for (int row = 0; row <= lastRow; row++)
			{
				ChunkCoord coord = new(column, row);
				if (IsChunkGenerated(coord))
					continue;

				ready = false;
				if (generateMissing && _store?.Exists(coord) == false)
					_chunkPump?.Request(coord, ChunkGenPriority.Predictive);
			}
		}

		return ready;
	}

	internal bool IsChunkGenerated(ChunkCoord coord)
	{
		if (_generatedChunks.Contains(coord))
		{
			return true;
		}

		ChunkData? chunk = LoadStoredChunk(coord);
		return chunk?.Generated == true;
	}

	private int GetRecenterShiftTiles()
	{
		int limit = Math.Min(RecenterShiftChunks * _geometry.Width, _window!.Width / 3);
		return limit / _geometry.Width * _geometry.Width;
	}

	internal bool TryGetWindowState(out InfiniteWorldWindowSyncState state, bool refreshBoundaryCoverage = true)
	{
		if (!IsInfiniteWorld)
		{
			state = default;
			return false;
		}

		EnsureRuntime();
		if (_window == null)
		{
			state = default;
			return false;
		}

		if (refreshBoundaryCoverage && !UsesRemoteWindowState)
		{
			RefreshDynamicBoundaryCoverage();
		}

		bool leftOpen = _leftEdgeGenerated && GetSafeRecenterShift(-1) != 0;
		bool rightOpen = _rightEdgeGenerated && GetSafeRecenterShift(1) != 0;
		state = new InfiniteWorldWindowSyncState(_window, UsesRemoteWindowState ? _receivedLayoutRevision : _layoutRevision, _initialized, leftOpen, rightOpen);
		return true;
	}

	internal void ReceiveWindowState(InfiniteWorldWindowSyncState state)
	{
		if (UsesRemoteWindowState)
		{
			_clientIsInfiniteWorld = state.IsInfiniteWorld;
		}

		if (!IsInfiniteWorld)
		{
			return;
		}

		ActiveWindow next = state.Layout!;
		if (state.Revision < _receivedLayoutRevision)
			return;
		bool layoutChanged = _window == null || !_window.Columns.SequenceEqual(next.Columns);
		if (state.Revision == _receivedLayoutRevision && layoutChanged)
			throw new InvalidDataException("Conflicting window layouts for the same revision.");
		bool wasInitialized = _initialized;
		ActiveWindow? previous = _window;
		bool shouldMove = UsesRemoteWindowState && wasInitialized && previous != null && layoutChanged;
		WindowColumnTransition? transition = shouldMove ? new WindowColumnTransition(previous!, next) : null;
		bool shouldRefreshClientMap = UsesRemoteWindowState && (wasInitialized != state.Initialized || layoutChanged);
		using MapLightTransition mapLightTransition = shouldRefreshClientMap
			? new(this, waitForLocalPlayer: true) : default;
		if (UsesRemoteWindowState && wasInitialized && _window != null && shouldRefreshClientMap)
		{
			ModContent.GetInstance<InfiniteWorldPlayerMapSystem>().CaptureCurrentWindow(_window);
		}

		_initialized = state.Initialized;
		_window = layoutChanged ? next : previous!;
		_receivedLayoutRevision = state.Revision;
		EnsureRuntime();
		if (Main.netMode == NetmodeID.MultiplayerClient)
		{
			_leftEdgeGenerated = state.LeftEdgeGenerated;
			_rightEdgeGenerated = state.RightEdgeGenerated;
		}
		else
		{
			RefreshDynamicBoundaryCoverage();
		}

		UpdateDynamicWorldBounds();
		if (Main.netMode == NetmodeID.MultiplayerClient)
		{
			if (transition != null)
			{
				if (!previous!.KeepsLocalSegment(next, (int)(Main.LocalPlayer.Center.X / EntityTilePixels)))
					Main.LocalPlayer.CloseSign();
				VanillaPersistenceAdapter.RemapWindowObjects(previous!, next);
				ShiftEntities(previous!, next);
				RemapLocalTiles(transition);
				mapLightTransition.CompleteMove(next);
			}

			if (shouldRefreshClientMap)
			{
				if (_initialized)
				{
					ModContent.GetInstance<InfiniteWorldPlayerMapSystem>().RestoreCurrentWindow(_window);
				}

				// 原版允许客户端网络线程处理封包，地图绘制标志在主线程统一更新。
				Main.QueueMainThreadAction(RequestMapRedraw);
			}

			if (_initialized)
			{
				InfiniteWorldTownNpcHomeSystem.RefreshProjectedHomes();
				Main.LocalPlayer.GetModPlayer<InfiniteWorldPlayer>().TryRestoreSavedSpawnPlacement(this);
			}

			return;
		}

		if (_initialized)
		{
			RestoreActiveWindow();
			InfiniteWorldTownNpcHomeSystem.RefreshProjectedHomes();
		}
	}

	private static void RemapSectionState(WindowColumnTransition transition)
	{
		WorldSections previous = Main.sectionManager;
		WorldSections moved = new(Main.maxSectionsX, Main.maxSectionsY);
		for (int x = 0; x < Main.maxSectionsX; x++)
		{
			int source = transition.SourceSlots[x];
			if (source < 0)
				continue;
			for (int y = 0; y < Main.maxSectionsY; y++)
			{
				if (!previous.SectionLoaded(source, y))
				{
					continue;
				}

				moved.SetSectionLoaded(x, y);
				if (previous.SectionFramed(source, y) && !previous.SectionNeedsRefresh(source, y))
				{
					moved.SetSectionFramed(x, y);
				}
			}
		}

		Main.sectionManager = moved;
	}

	private void SyncWindowStateIfNeeded(bool force, WindowColumnTransition? transition = null)
	{
		if (Main.netMode != NetmodeID.Server || !TryGetWindowState(out InfiniteWorldWindowSyncState state))
		{
			return;
		}

		// 边缘请求可能随玩家折返而撤销。给复活和入场重试各留一个完整周期。
		if (transition == null && _lastLayoutAttempt is uint attempt && Main.GameUpdateCount - attempt > RespawnRetryTicks * 2)
			CancelLayoutPreparation();
		_windowSyncTimer++;
		bool boundaryChanged = state.LeftEdgeGenerated != _lastSyncedLeftEdgeGenerated || state.RightEdgeGenerated != _lastSyncedRightEdgeGenerated;
		if (!force && state.Layout == _lastSyncedLayout && !boundaryChanged && _windowSyncTimer < WindowSyncIntervalTicks)
		{
			return;
		}

		if (transition == null && _lastSyncedLayout != null && state.Layout != _lastSyncedLayout)
			transition = new WindowColumnTransition(_lastSyncedLayout, state.Layout!);
		_windowSyncTimer = 0;
		ActiveWindow? previous = _lastSyncedLayout;
		if (transition != null)
			_lastLayoutAttempt = null;
		_lastSyncedLayout = state.Layout;
		_lastSyncedLeftEdgeGenerated = state.LeftEdgeGenerated;
		_lastSyncedRightEdgeGenerated = state.RightEdgeGenerated;

		// ModPacket 广播按 broadcast 选择连接。布局必须先于所有使用新局部坐标的 section 和实体包。
		for (int i = 0; transition != null && i < Main.maxPlayers; i++)
		{
			RemoteClient client = Netplay.Clients[i];
			if (client == null || client.State != PlayingState || !client.IsConnected() ||
				client.PendingTermination || !NetMessage.buffer[i].broadcast)
				continue;
			InfiniteWorldPlayer peer = Main.player[i].GetModPlayer<InfiniteWorldPlayer>();
			if (peer.Handoff.Phase == LayoutPhase.Prepared || (!force && !peer.Handoff.Published))
				peer.Handoff = new LayoutHandoff(LayoutPhase.AwaitingProjection, Main.GameUpdateCount, state.Revision) { Source = previous };
		}
		InfiniteWorldNet.SendWindowState(state);
		if (transition != null)
		{
			RemapSentSections(transition);
			_pendingLayoutSections = true;
			_preloadCountdown = 0;
		}
		else if (!_pendingLayoutSections)
			FinishLayoutSync(state.Revision);
	}

	// 传送和重生会先移窗再落位。按落位后的中心补齐各连接缺失的 section，最后才允许确认。
	private void CompleteLayoutSections()
	{
		for (int i = 0; i < Main.maxPlayers; i++)
		{
			Player player = Main.player[i];
			if (!player.active || player.dead || player.GetModPlayer<InfiniteWorldPlayer>().Handoff.Revision != _layoutRevision)
				continue;
			RemoteClient.CheckSection(i, player.Center);
		}
		for (int i = 0; i < Main.maxPlayers; i++)
		{
			if (Main.player[i].active)
				NetMessage.SendData(MessageID.PlayerControls, number: i);
		}
		for (int i = 0; i < Main.maxNPCs; i++)
		{
			if (Main.npc[i].active)
				NetMessage.SendData(MessageID.SyncNPC, number: i);
		}
		_pendingLayoutSections = false;
		FinishLayoutSync(_layoutRevision);
	}

	private void CompletePendingLoadedWorldChunking()
	{
		if (!_pendingLoadedWorldChunking || Main.netMode == NetmodeID.MultiplayerClient)
		{
			return;
		}

		_pendingLoadedWorldChunking = false;
		EnsureRuntime();
		EnsureLoadedWorldIsChunked();
		if (Main.netMode == NetmodeID.Server)
			UpdateServerSpawnProjection();
		ReconcileDungeonOldMan();
	}

	private void UpdateServerSpawnProjection()
	{
		// 进服握手用 Main.spawnTileX 选择首批 section。出生点不在窗口时只替换临时投影。
		ActiveWindow window = _window!;
		if (_hasWorldSpawn && window.ContainsGlobal(_worldSpawnGlobalX, _worldSpawnTileY))
		{
			Main.spawnTileX = window.ToLocalX(_worldSpawnGlobalX);
			Main.spawnTileY = _worldSpawnTileY;
		}
		else if (!window.TryGetLocalSegment(Main.spawnTileX, out int start, out int end)
			|| Main.spawnTileX <= start || Main.spawnTileX >= end - 1)
		{
			int slot = 0;
			while (!window.Columns[slot].HasValue)
				slot++;
			int x = slot * window.ChunkWidth + window.ChunkWidth / 2;
			int floor = FindClearWorldSpawnFloor(x, Main.spawnTileY);
			Main.spawnTileX = x;
			if (floor >= 0)
				Main.spawnTileY = floor;
		}
	}

	private void EnsureLoadedWorldIsChunked()
	{
		if (Main.netMode == NetmodeID.MultiplayerClient)
		{
			return;
		}

		if (!_initialized)
		{
			_initialized = true;
			AssignUntrackedNpcSpawnLimitViews();
			FlushActiveWindow();
			RefreshDynamicBoundaryCoverage();
			_lastSyncedLayout = _window;
			return;
		}

		FlushActiveWindow();
	}

	private void EnsureRuntime()
	{
			_window ??= CreateActiveWindow(0, Main.maxTilesX, Main.maxTilesY);
		if (Main.netMode == NetmodeID.MultiplayerClient)
		{
			return;
		}

		_store ??= new TwldChunkStore();
		int seed = Main.ActiveWorldFileData?.Seed ?? Main.worldID;
		// OnWorldLoad 可能在持久化的世界创建设置可读之前执行。
		if (_regionSettings == null) return;
		_generator ??= new ChunkGenerator(new WorldGenSettings(seed, Main.worldSurface, Main.rockLayer, Main.maxTilesY, WorldGen.crimson, _terrainVersion) { Regions = _regionSettings, DungeonEntrances = _dungeonEntrances ??= new(Main.maxTilesX, Main.maxTilesY) });

		_chunkPump ??= new AsyncChunkGenerationPump(_generator, _geometry, ResolveChunkPumpSettings());
	}

	public bool TryChooseSurfaceBackgroundStyle(int currentStyle, out int style)
	{
		style = currentStyle;
		if (!IsInfiniteWorld || !CanChooseWindowBackground() || currentStyle > SurfaceBackgroundID.Empty)
		{
			return false;
		}

		int sourceX = GetScreenCenterBackgroundSourceX();
		int sourceY = (int)((Main.screenPosition.Y + Main.screenHeight / 2f) / 16f);
		if (WorldGen.oceanDepths(sourceX, sourceY))
		{
			style = GetOceanSurfaceBackgroundStyle();
			return true;
		}

		if (IsForestSurfaceBackgroundStyle(currentStyle))
		{
			style = GetForestSurfaceBackgroundStyle(sourceX);
			return true;
		}

		return false;
	}

	public bool TryChooseUndergroundBackgroundStyle(int currentStyle, out int style)
	{
		style = currentStyle;
		if (!IsInfiniteWorld || !CanChooseWindowBackground() || currentStyle >= UndergroundBackgroundStylesLoader.VanillaUndergroundBackgroundStylesCount)
		{
			return false;
		}

		int sourceX = GetScreenCenterBackgroundSourceX();
		int sourceY = (int)((Main.screenPosition.Y + Main.screenHeight / 2f) / 16f);
		if (WorldGen.oceanDepths(sourceX, sourceY))
		{
			style = Main.LocalPlayer.ZoneCorrupt ? 19 : Main.LocalPlayer.ZoneCrimson ? 21 : Main.LocalPlayer.ZoneHallow ? 20 : 18;
			return true;
		}

		if (currentStyle >= 3 && currentStyle <= 6)
		{
			style = GetCaveBackgroundStyle(sourceX);
			return true;
		}

		return false;
	}

	private bool CanChooseWindowBackground()
	{
		return _window != null && !Main.dedServ && !Main.gameMenu;
	}

	private int GetScreenCenterBackgroundSourceX()
	{
		int localX = Math.Clamp((int)((Main.screenPosition.X + Main.screenWidth / 2f) / 16f), 0, Main.maxTilesX - 1);
		int playerX = (int)Math.Floor(Main.LocalPlayer.Center.X / 16d);
		if (_window is { IsContiguous: false } window && window.TryGetLocalSegment(playerX, out int start, out int end))
			localX = Math.Clamp(localX, start, end - 1);
		return localX;
	}

	private static int GetOceanSurfaceBackgroundStyle()
	{
		Player player = Main.LocalPlayer;
		if (player.ZoneHallow)
		{
			return SurfaceBackgroundID.Hallow;
		}

		if (player.ZoneCorrupt)
		{
			return Main.SceneMetrics.BloodTileCount <= Main.SceneMetrics.EvilTileCount ? SurfaceBackgroundID.Corruption : SurfaceBackgroundID.Crimson;
		}

		if (player.ZoneCrimson)
		{
			return SurfaceBackgroundID.Crimson;
		}

		return Main.SceneMetrics.HoneyBlockCount <= 400 ? SurfaceBackgroundID.Ocean : SurfaceBackgroundID.Jungle;
	}

	private static bool IsForestSurfaceBackgroundStyle(int style)
	{
		return style == SurfaceBackgroundID.Forest1 || style == SurfaceBackgroundID.Forest2 || style == SurfaceBackgroundID.Forest3 || style == SurfaceBackgroundID.Forest4;
	}

	private static int GetForestSurfaceBackgroundStyle(int sourceX)
	{
		if (sourceX < Main.treeX[0])
		{
			return SurfaceBackgroundID.Forest1;
		}

		if (WorldGen.treeBG1 != WorldGen.treeBG2 && sourceX < Main.treeX[1])
		{
			return SurfaceBackgroundID.Forest2;
		}

		if (WorldGen.treeBG1 != WorldGen.treeBG3 && sourceX < Main.treeX[2])
		{
			return SurfaceBackgroundID.Forest3;
		}

		return WorldGen.treeBG1 != WorldGen.treeBG4 ? SurfaceBackgroundID.Forest4 : SurfaceBackgroundID.Forest1;
	}

	private static int GetCaveBackgroundStyle(int sourceX)
	{
		if (sourceX <= Main.caveBackX[0])
		{
			return Main.caveBackStyle[0] + 3;
		}

		if (sourceX <= Main.caveBackX[1])
		{
			return Main.caveBackStyle[1] + 3;
		}

		return sourceX > Main.caveBackX[2] ? Main.caveBackStyle[3] + 3 : Main.caveBackStyle[2] + 3;
	}

	internal bool TryPrepareRespawnWindow(long globalTileX, Player player)
	{
		bool ready = false;
		if (Main.netMode == NetmodeID.Server && IsInfiniteWorld && _initialized &&
			_window != null && player.active && globalTileX >= long.MinValue + RespawnWindowPaddingTiles &&
			globalTileX <= long.MaxValue - RespawnWindowPaddingTiles)
		{
			GlobalRange target = new(globalTileX - RespawnWindowPaddingTiles, globalTileX + RespawnWindowPaddingTiles);
			ready = TryCoverRelocationRange(target, player);
		}
		return ready;
	}

	private bool TryCoverRelocationRange(GlobalRange target, Player player)
	{
		bool ready = _window!.ContainsGlobalRange(target.LeftInclusive, target.RightInclusive);
		if (!ready && !UsesRemoteWindowState)
		{
			ActiveWindow? next = PlanSharedWindow(target, player);
			ready = next != null && CanApplySharedLayout(next, player)
				&& (Main.netMode != NetmodeID.Server || PrepareEnteringColumns(next))
				&& ExecuteChunkAlignedWindowMove(next, player);
		}
		return ready;
	}

	private bool PrepareEnteringColumns(ActiveWindow next)
	{
		ActiveWindow current = _window!;
		bool ready = true;
		foreach (long? column in next.Columns)
		{
			if (column is not long entering || current.ContainsGlobal(_geometry.GetChunkStartX(new ChunkCoord(entering, 0)), 0))
				continue;

			// 任一列缺失时仍要发完其余请求，避免按列串行等待多个往返。
			ready &= TryEnsureRecenterColumnsReady(entering, 1, generateMissing: true);
		}
		return ready;
	}

	private ActiveWindow? PlanSharedWindow(GlobalRange target, Player? relocatingPlayer)
	{
		ActiveWindow window = _window!;
		List<GlobalRange> required = new() { target };
		CollectOccupiedRanges(required, relocatingPlayer);
		long center = target.LeftInclusive + (target.RightInclusive - target.LeftInclusive) / 2;
		GlobalRange preferred = _geometry.GetPreloadColumns(center, window.Width);
		int marginColumns = relocatingPlayer == null
			? Math.Min(RecenterThresholdTiles / window.ChunkWidth + 1, window.Columns.Length / 4) : 0;
		return SharedWindowLayoutPlanner.Plan(window, required, preferred, marginColumns);
	}

	private void CollectOccupiedRanges(List<GlobalRange> required, Player? relocatingPlayer)
	{
		ActiveWindow window = _window!;
		for (int i = 0; i < Main.maxPlayers; i++)
		{
			Player player = Main.player[i];
			if (!player.active)
				continue;

			if (Main.netMode == NetmodeID.Server && TryGetPendingRespawnTarget(player, out long pendingX))
				required.Add(new GlobalRange(pendingX - RespawnWindowPaddingTiles, pendingX + RespawnWindowPaddingTiles));
			if (!player.dead && player != relocatingPlayer && TryGetPlayerWindowRange(player, out GlobalRange occupied))
			{
				int localX = window.ToLocalX(occupied.LeftInclusive);
				window.TryGetLocalSegment(localX, out int start, out int end);
				int left = Math.Max(start, localX - RespawnWindowPaddingTiles);
				int right = Math.Min(end - 1, window.ToLocalX(occupied.RightInclusive) + RespawnWindowPaddingTiles);
				required.Add(new GlobalRange(window.ToGlobalX(left), window.ToGlobalX(right)));
			}
		}
	}

	private bool TryGetPlayerWindowRange(Player player, out GlobalRange range)
	{
		ActiveWindow window = _window!;
		int left = (int)Math.Floor(player.position.X / 16d);
		int right = (int)Math.Ceiling(((double)player.position.X + player.width) / 16d) - 1;
		bool mapped = window.TryGetLocalSegment(left, out _, out int end) && right >= left && right < end;
		range = mapped ? new GlobalRange(window.ToGlobalX(left), window.ToGlobalX(right)) : default;
		return mapped;
	}

	private bool CanApplySharedLayout(ActiveWindow next, Player? relocatingPlayer)
	{
		bool allowed = true;
		for (int i = 0; Main.netMode == NetmodeID.Server && i < Main.maxPlayers; i++)
		{
			RemoteClient client = Netplay.Clients[i];
			// 入场时原版已发送旧布局的 section，但玩家此时不能接收常规布局广播。
			if (client != null && client.IsActive && client.State >= JoiningState && client.State < PlayingState)
			{
				allowed = false;
				break;
			}

			Player player = Main.player[i];
			if (!player.active)
				continue;

			if (TryGetPendingRespawnTarget(player, out long pendingX) &&
				!next.ContainsGlobalRange(pendingX - RespawnWindowPaddingTiles, pendingX + RespawnWindowPaddingTiles))
			{
				allowed = false;
				break;
			}
			if (!player.dead && player != relocatingPlayer &&
				(!TryGetPlayerWindowRange(player, out GlobalRange occupied) ||
				!next.ContainsGlobalRange(occupied.LeftInclusive, occupied.RightInclusive)))
			{
				allowed = false;
				break;
			}
		}
		return allowed;
	}

	private void KeepPlayersInsideMappedSegments()
	{
		if (_window is { IsContiguous: false } window && _initialized && !Main.gameMenu)
		{
			for (int i = 0; i < Main.maxPlayers; i++)
			{
				Player player = Main.player[i];
				if (!player.active || player.dead || (UsesRemoteWindowState && player.whoAmI != Main.myPlayer))
					continue;

				int tileX = (int)Math.Floor(player.Center.X / 16d);
				int oldTileX = (int)Math.Floor((player.oldPosition.X + player.width * 0.5d) / 16d);
				if (!window.TryGetLocalSegment(tileX, out int start, out int end) &&
					!window.TryGetLocalSegment(oldTileX, out start, out end))
					continue;

				float left = start * 16f;
				float right = end * 16f - player.width;
				float x = Math.Clamp(player.position.X, left, right);
				if (x != player.position.X)
				{
					player.position.X = x;
					player.oldPosition.X = x;
					player.velocity.X = 0f;
				}
			}
		}
	}

	private void TryReunitePlayers()
	{
		// 玩家传送汇合或离线后，剩余玩家可能一直不触发片段边缘检查。
		// 用所有存活玩家的中点选首选列，保留与分段触发相同的双侧余量。
		long left = long.MaxValue;
		long right = long.MinValue;
		for (int i = 0; i < Main.maxPlayers; i++)
		{
			Player player = Main.player[i];
			if (!player.active || player.dead || !TryGetPlayerWindowRange(player, out GlobalRange occupied))
				continue;

			left = Math.Min(left, occupied.LeftInclusive);
			right = Math.Max(right, occupied.RightInclusive);
		}

		if (right >= left && (decimal)right - left < _window!.Width)
		{
			ActiveWindow? joined = PlanSharedWindow(new GlobalRange(left, right), null);
			if (joined is { IsContiguous: true } && CanApplySharedLayout(joined, null) && PrepareEnteringColumns(joined))
				ExecuteChunkAlignedWindowMove(joined);
		}
	}

	private void TryRecenterAroundPlayers()
	{
		if (_window == null || Main.gameMenu)
		{
			return;
		}

		if (!_window.IsContiguous)
		{
			for (int i = 0; i < Main.maxPlayers; i++)
			{
				Player player = Main.player[i];
				if (player.active && !player.dead && TryRecenterAroundSegment(player, preloadOnly: false))
					break;
			}
			return;
		}

		Player? edgePlayer = null;
		bool needsLeft = false;
		bool needsRight = false;
		for (int i = 0; i < Main.maxPlayers; i++)
		{
			Player player = Main.player[i];
			if (!player.active || player.dead)
				continue;

			int x = (int)(player.Center.X / 16f);
			int direction = GetRecenterDirection(x, x);
			if (direction != 0)
				edgePlayer ??= player;
			needsLeft |= direction < 0;
			needsRight |= direction > 0;
		}
		int shiftDirection = needsLeft ? -1 : 1;
		if (needsLeft != needsRight && GetSafeRecenterShift(shiftDirection) != 0)
			TryRecenterInDirection(shiftDirection);
		else if (edgePlayer != null)
			TryRecenterAroundSegment(edgePlayer, preloadOnly: false);
	}

	private bool TryRecenterAroundPlayer(Player player)
	{
		if (_window == null || Main.gameMenu || UsesRemoteWindowState)
		{
			return false;
		}

		if (!player.active || player.dead)
		{
			return false;
		}

		int playerTileX = (int)(player.Center.X / 16f);
		return _window.IsContiguous
			? TryRecenterInDirection(GetRecenterDirection(playerTileX, playerTileX))
			: TryRecenterAroundSegment(player, preloadOnly: false);
	}

	private bool TryRecenterAroundScreen()
	{
		if (_window?.IsContiguous != true || Main.gameMenu || UsesRemoteWindowState)
		{
			return false;
		}

		int screenLeftTile = (int)(Main.screenPosition.X / 16f);
		int screenRightTile = (int)((Main.screenPosition.X + Main.screenWidth) / 16f);
		return TryRecenterInDirection(GetRecenterDirection(screenLeftTile, screenRightTile));
	}

	private bool TryRecenterAroundSegment(Player player, bool preloadOnly)
	{
		ActiveWindow window = _window!;
		int x = (int)Math.Floor(player.Center.X / 16d);
		bool moved = false;
		if (window.TryGetLocalSegment(x, out int start, out int end))
		{
			int width = end - start;
			int threshold = Math.Min(RecenterThresholdTiles, width / 4);
			int trigger = preloadOnly ? Math.Clamp(GetRecenterPreloadThresholdTiles(), threshold, width / 3) : threshold;
			int direction = x - start < trigger ? -1 : end - 1 - x < trigger ? 1 : 0;
			if (direction != 0)
			{
				int steps = Math.Max(1, Math.Min(GetRecenterShiftTiles(), width / 3) / window.ChunkWidth);
				long globalX = window.ToGlobalX(x);
				long firstTile = long.MinValue / window.ChunkWidth * window.ChunkWidth;
				long lastTile = (long.MaxValue - window.ChunkWidth + 1) / window.ChunkWidth * window.ChunkWidth + (window.ChunkWidth - 1);
				long targetX = (long)Math.Clamp((decimal)globalX + direction * (long)window.ChunkWidth, firstTile, lastTile);
				ActiveWindow? shared = PlanSharedWindow(new GlobalRange(Math.Min(globalX, targetX), Math.Max(globalX, targetX)), null);
				ActiveWindow? next = window.IsContiguous || shared?.IsContiguous == true ? shared :
					PlanSegmentRecenter(new GlobalRange(start, end - 1), (direction * steps, threshold));
				if (next == null && !window.ContainsGlobalRange(Math.Min(globalX, targetX), Math.Max(globalX, targetX)))
					next = shared;
				if (next != null && !window.Columns.SequenceEqual(next.Columns) && CanApplySharedLayout(next, null))
				{
					bool ready = PrepareEnteringColumns(next);
					moved = !preloadOnly && ready && ExecuteChunkAlignedWindowMove(next);
				}
			}
		}
		return moved;
	}

	private ActiveWindow? PlanSegmentRecenter(GlobalRange localSegment, (int Steps, int Threshold) shift)
	{
		ActiveWindow window = _window!;
		int width = window.ChunkWidth;
		int start = (int)localSegment.LeftInclusive;
		int end = (int)localSegment.RightInclusive + 1;
		int direction = Math.Sign(shift.Steps);
		int steps = Math.Abs(shift.Steps);
		for (int i = 0; i < Main.maxPlayers; i++)
		{
			Player player = Main.player[i];
			if (!player.active || player.dead || player.Center.X < start * 16f || player.Center.X >= end * 16f)
				continue;

			double clearance = direction > 0 ? player.position.X / 16d - start : end - ((double)player.position.X + player.width) / 16d;
			steps = (int)Math.Clamp(Math.Floor((clearance - shift.Threshold) / width), 0d, steps);
		}

		ActiveWindow? next = null;
		int firstSlot = start / width;
		int lastSlot = end / width - 1;
		long first = window.Columns[firstSlot].Value;
		long last = window.Columns[lastSlot].Value;
		for (int step = steps; step > 0 && next == null; step--)
		{
			long firstColumn = first + direction * step;
			long lastColumn = last + direction * step;
			if (firstColumn < long.MinValue / width || lastColumn > (long.MaxValue - (width - 1)) / width)
				continue;

			bool overlaps = false;
			for (int slot = 0; slot < window.Columns.Length; slot++)
			{
				if ((slot < firstSlot || slot > lastSlot) && window.Columns[slot] is long column && column >= firstColumn && column <= lastColumn)
					overlaps = true;
			}
			if (overlaps)
				continue;

			long?[] columns = window.Columns.ToArray();
			for (int slot = firstSlot; slot <= lastSlot; slot++)
				columns[slot] = firstColumn + (slot - firstSlot);
			ActiveWindow candidate = new(columns, window.Height, width);
			if (CanApplySharedLayout(candidate, null))
				next = candidate;
		}
		return next;
	}

	private int GetRecenterDirection(int leftTile, int rightTile)
	{
		if (leftTile < RecenterThresholdTiles)
		{
			return -1;
		}

		return rightTile > _window!.Width - RecenterThresholdTiles ? 1 : 0;
	}

	private int GetSafeRecenterShift(int direction)
	{
		int limit = _window?.IsContiguous == true ? GetRecenterShiftTiles() : 0;
		if (Main.netMode == NetmodeID.Server)
		{
			for (int i = 0; i < Main.maxPlayers; i++)
			{
				RemoteClient client = Netplay.Clients[i];
				if (client != null && client.IsActive && client.State >= JoiningState && client.State < PlayingState)
				{
					limit = 0;
					break;
				}

				Player player = Main.player[i];
				if (!player.active || limit == 0)
					continue;

				if (TryGetPendingRespawnTarget(player, out long pendingX) && _window!.ContainsGlobal(pendingX, 0))
				{
					int x = _window.ToLocalX(pendingX);
					int pendingClearance = direction > 0 ? x : _window.Width - 1 - x;
					limit = Math.Clamp(pendingClearance - RespawnWindowPaddingTiles, 0, limit);
				}
				if (player.dead)
					continue;

				double clearance = direction > 0 ? player.position.X / 16d
					: _window!.Width - ((double)player.position.X + player.width) / 16d;
				limit = (int)Math.Clamp(clearance - RecenterThresholdTiles, 0d, limit);
			}
		}

		return direction * (limit / _geometry.Width * _geometry.Width);
	}

	private bool TryRecenterInDirection(int direction)
	{
		int shift = direction == 0 ? 0 : GetSafeRecenterShift(direction);
		bool ready = shift != 0 && TryEnsureRecenterTargetWindowReady(direction, generateMissing: true);
		if (ready)
		{
			long origin = checked(_window!.OriginX + shift);
			ready = ExecuteChunkAlignedWindowMove(CreateActiveWindow(origin, _window.Width, _window.Height));
		}
		return ready;
	}

	private bool MoveWindowToContain(long globalTileX, Player relocatingPlayer)
	{
		return _window != null && TryCoverRelocationRange(new GlobalRange(globalTileX, globalTileX), relocatingPlayer);
	}

	private bool ExecuteChunkAlignedWindowMove(ActiveWindow next, Player? relocatingPlayer = null)
	{
		if (!CanApplySharedLayout(next, relocatingPlayer) || !CanCommitNetworkWindowMove(next, relocatingPlayer))
			return false;

		ActiveWindow previous = _window!;
		WindowColumnTransition transition = new(previous, next);
		List<ChunkCoord> leavingChunks = new();
		List<ChunkCoord> enteringChunks = new();
		int rows = ChunkGeometry.FloorDiv(next.Height - 1, _geometry.Height) + 1;
		for (int slot = 0; slot < transition.SourceSlots.Length; slot++)
		{
			long? oldColumn = previous.Columns[slot];
			long? newColumn = next.Columns[slot];
			if (oldColumn == newColumn)
				continue;

			if (oldColumn.HasValue && !next.ContainsGlobal(previous.ToGlobalX(slot * _geometry.Width), 0))
			{
				for (int row = 0; row < rows; row++)
					leavingChunks.Add(new ChunkCoord(oldColumn.Value, row));
			}
			if (newColumn.HasValue && transition.SourceSlots[slot] < 0)
			{
				for (int row = 0; row < rows; row++)
					enteringChunks.Add(new ChunkCoord(newColumn.Value, row));
			}
		}

		PlayerAnchor[] playerAnchors = CapturePlayerAnchors(previous);
		long revision = checked(_layoutRevision + 1);
		// 专服只发布已就绪的列。后台请求按全局坐标归属，A 换列不能取消 B 的预取。
		if (Main.netMode != NetmodeID.Server)
		{
			if (_chunkPump?.WaitForIdle() == false)
			{
				Mod.Logger.Warn("Postponed window change while chunk generation is still running.");
				return false;
			}
			_chunkPump?.Pump(ApplyPumpedChunk, drain: true);
			_chunkPump?.Invalidate();
		}

		MarkActiveNpcAreasDirty();

		Dictionary<ChunkCoord, (ChunkData Chunk, bool LoadedFromStore)> enteringChunkData = new(enteringChunks.Count);
		List<ChunkCoord> missingEnteringChunks = new();
		foreach (ChunkCoord coord in enteringChunks)
		{
			ChunkData? storedChunk = LoadStoredChunk(coord);
			if (storedChunk != null)
			{
				enteringChunkData[coord] = (storedChunk, LoadedFromStore: true);
			}
			else
			{
				missingEnteringChunks.Add(coord);
			}
		}

		if (missingEnteringChunks.Count > 0)
		{
			if (Main.netMode == NetmodeID.Server)
			{
				foreach (ChunkCoord missing in missingEnteringChunks)
					_chunkPump?.Request(missing, ChunkGenPriority.Visible);
				return false;
			}
			if (_generator == null)
			{
				return false;
			}

			if (_generator is IChunkGeneratorPreloader preloader)
			{
				preloader.Prepare(missingEnteringChunks, _geometry);
			}

			foreach (ChunkCoord coord in missingEnteringChunks)
			{
				ChunkData chunk = _generator.Generate(coord, _geometry);
				if (!chunk.Generated)
				{
					return false;
				}

				// 后续坐标生成失败时，重试仍能从存储读取本区块。
				SaveChunk(chunk);
				enteringChunkData[coord] = (chunk, LoadedFromStore: false);
			}
		}

		using MapLightTransition mapLightTransition = Main.dedServ ? default : new(this, waitForLocalPlayer: true);
		ModContent.GetInstance<InfiniteWorldPlayerMapSystem>().CaptureCurrentWindow(_window!);
		FlushWindowChunks(leavingChunks);
		foreach (ChunkCoord coord in leavingChunks)
			_activeLiquidOffsets.Remove(coord);

		VanillaPersistenceAdapter.RemapWindowObjects(previous, next);
		_window = next;
		_layoutRevision = revision;
		ShiftEntities(previous, _window);
		if (!previous.IsContiguous && next.IsContiguous)
			ResetNpcSpawnLimitViews();
		RemapLocalTiles(transition);

		RestoreWindowMoveChunks(enteringChunks, enteringChunkData);
		if (Main.netMode == NetmodeID.Server)
			UpdateServerSpawnProjection();
		ModContent.GetInstance<InfiniteWorldPlayerMapSystem>().RestoreCurrentWindow(_window!);
		RequestMapRedraw();

		InfiniteWorldTownNpcHomeSystem.RefreshProjectedHomes();
		RestorePlayerAnchors(playerAnchors, next);
		mapLightTransition.CompleteMove(next);
		SyncWindowStateIfNeeded(force: true, transition);
		ReconcileDungeonOldMan();
		return true;
	}

	private ActiveWindow CreateActiveWindow(long originX, int width, int height)
	{
		return new ActiveWindow(originX, width, height, _geometry.Width);
	}

	private static void RemapSentSections(WindowColumnTransition transition)
	{
		int rows = Main.maxSectionsY;
		for (int i = 0; i < Main.maxPlayers; i++)
		{
			RemoteClient client = Netplay.Clients[i];
			if (!Main.player[i].active || client == null || !client.IsConnected())
				continue;

			bool[,] sent = client.TileSections;
			foreach ((int source, int dest) in transition.Copies)
			{
				for (int row = 0; row < rows; row++)
					sent[dest, row] = sent[source, row];
			}
			foreach (int dest in transition.ClearSlots)
			{
				for (int row = 0; row < rows; row++)
					sent[dest, row] = false;
			}
		}
	}

	private void FlushActiveWindow()
	{
		if (_window == null || _store == null)
		{
			return;
		}

		// 地图投影不在这里捕获。Main.Map 只在两个时机可靠：窗口平移前
		// （ExecuteChunkAlignedWindowMove）和 WorldMap.Save 钩子里。世界保存路径调用本方法时
		// Main.Map 可能已卸载/重建，在这里捕获会让 NRE 冒进 SaveWorldData，
		// 并连带丢掉整个 mod 的世界数据。
		MarkActiveNpcAreasDirty();
		List<ChunkCoord> activeChunks = new(EnumerateActiveChunks());
		if (_generator is IChunkGeneratorPreloader preloader)
		{
			preloader.Prepare(activeChunks, _geometry);
		}

		foreach (ChunkCoord coord in activeChunks)
		{
			bool isDirty = _dirtyChunks.IsDirty(coord);
			bool existsInStore = _store.Exists(coord);
			if (!isDirty && existsInStore)
			{
				continue;
			}

			SaveChunk(CaptureChunk(coord));
		}

		RefreshDynamicBoundaryCoverage();
	}

	private void RestoreActiveWindow(IReadOnlySet<NpcPersistenceKey>? carriedNpcs = null)
	{
		if (_chunkPump?.WaitForIdle() == false)
		{
			Mod.Logger.Warn("Skipped restoring the active window while chunk generation is still running.");
			return;
		}
		_chunkPump?.Pump(ApplyPumpedChunk, drain: true);
		_chunkPump?.Invalidate();

		int loadedChunkCount = 0;
		int generatedChunkCount = 0;
		int regeneratedChunkCount = 0;

		if (_window == null || _store == null || _generator == null)
		{
			return;
		}

		List<ChunkCoord> activeChunks = new(EnumerateActiveChunks());
		if (_generator is IChunkGeneratorPreloader preloader)
		{
			preloader.Prepare(activeChunks, _geometry);
		}

		HashSet<ChunkCoord> chunksToCapture = new();
		Dictionary<ChunkCoord, ChunkData> chunksToSave = new();
		foreach (ChunkCoord coord in activeChunks)
		{
			ChunkData? storedChunk = LoadStoredChunk(coord);
			bool loadedFromStore = storedChunk != null;
			ChunkData chunk;
			if (storedChunk != null)
			{
				if (_generator is ChunkGenerator gen
					&& !storedChunk.Generated && ChunkGenerationStages.IsBefore(storedChunk.GenerationStage, ChunkGenerationStage.Complete))
				{
					chunk = gen.GenerateUpToStage(coord, _geometry,
						ChunkGenerationStage.Complete, storedChunk);
					regeneratedChunkCount++;
				}
				else
				{
					chunk = storedChunk;
				}
			}
			else
			{
				chunk = _generator.Generate(coord, _geometry);
			}
			if (!loadedFromStore)
			{
				if (!chunk.Generated)
					throw new InvalidOperationException($"Generator did not complete active chunk {coord}.");

				SaveChunk(chunk);
			}

			ApplyChunk(chunk, carriedNpcs);
			if (loadedFromStore)
			{
				loadedChunkCount++;
			}
			else
			{
				generatedChunkCount++;
			}

			if (!loadedFromStore || (chunk.Dirty && _dirtyChunks.IsDirty(coord)))
			{
				chunksToCapture.Add(coord);
			}
			else if (chunk.Dirty)
			{
				chunksToSave[coord] = chunk;
			}
			else
			{
				_dirtyChunks.MarkClean(chunk.Coord);
			}
		}

		if (activeChunks.Count > 0)
		{
			// 对齐原版 section 管线：图格载入局部地图后，将局部 section 标记为已加载，
			// 并按 section 而非零散 chunk 加帧。
			Main.sectionManager?.SetTilesLoaded(0, 0, Main.maxTilesX - 1, Main.maxTilesY - 1);
			bool skippedFullSectionFrame = generatedChunkCount == 0;
			if (!skippedFullSectionFrame)
				FrameChunkRange(activeChunks);
		}

		foreach (ChunkCoord coord in chunksToCapture)
		{
			SaveChunk(CaptureChunk(coord));
		}

		foreach (KeyValuePair<ChunkCoord, ChunkData> pending in chunksToSave)
		{
			if (!chunksToCapture.Contains(pending.Key))
			{
				SaveChunk(pending.Value);
			}
		}

		RefreshDynamicBoundaryCoverage();
		UpdateDynamicWorldBounds();
		RequestMapRedraw();
	}

	private void FlushWindowChunks(IReadOnlyCollection<ChunkCoord> coords)
	{
		if (_store == null || coords.Count == 0)
		{
			return;
		}

		foreach (ChunkCoord coord in coords)
		{
			bool isDirty = _dirtyChunks.IsDirty(coord);
			bool existsInStore = _store.Exists(coord);
			if (!isDirty && existsInStore)
			{
				continue;
			}

			SaveChunk(CaptureChunk(coord));
		}
	}

	private void RestoreWindowMoveChunks(
		IReadOnlyCollection<ChunkCoord> enteringChunks,
		IReadOnlyDictionary<ChunkCoord, (ChunkData Chunk, bool LoadedFromStore)> enteringChunkData)
	{
		if (_window == null)
		{
			return;
		}

		bool generatedAnyEnteringChunk = false;
		HashSet<ChunkCoord> chunksToCapture = new();
		Dictionary<ChunkCoord, ChunkData> chunksToSave = new();
		foreach (ChunkCoord coord in enteringChunks)
		{
			(ChunkData chunk, bool loadedFromStore) = enteringChunkData[coord];
			ApplyChunk(chunk);
			if (!loadedFromStore)
			{
				generatedAnyEnteringChunk = true;
			}

			if (!loadedFromStore || (chunk.Dirty && _dirtyChunks.IsDirty(coord)))
			{
				chunksToCapture.Add(coord);
			}
			else if (chunk.Dirty)
			{
				chunksToSave[coord] = chunk;
			}
			else
			{
				_dirtyChunks.MarkClean(chunk.Coord);
			}
		}

		if (enteringChunks.Count > 0 && (generatedAnyEnteringChunk || Main.sectionManager != null))
		{
			// 一个布局可以同时在两端换列。按列分组，避免把中间保留的片段和隔离槽一起加帧。
			foreach (IGrouping<long, ChunkCoord> column in enteringChunks.GroupBy(coord => coord.X))
			{
				int x = _window.ToLocalX(_geometry.GetChunkStartX(column.First()));
				Main.sectionManager?.SetTilesLoaded(x, 0, x + _geometry.Width - 1, _window.Height - 1);
				if (generatedAnyEnteringChunk)
					FrameChunkRange(column.ToArray());
			}
		}

		foreach (ChunkCoord coord in chunksToCapture)
		{
			SaveChunk(CaptureChunk(coord));
		}

		foreach (KeyValuePair<ChunkCoord, ChunkData> pending in chunksToSave)
		{
			if (!chunksToCapture.Contains(pending.Key))
			{
				SaveChunk(pending.Value);
			}
		}

		RefreshDynamicBoundaryCoverage();
		UpdateDynamicWorldBounds();
	}

	private void RemapLocalTiles(WindowColumnTransition transition)
	{
		int width = _geometry.Width;
		int height = _window!.Height;
		foreach ((int source, int dest) in transition.Copies)
		{
			for (int offset = 0; offset < width; offset++)
			{
				for (int y = 0; y < height; y++)
					Main.tile[dest * width + offset, y].CopyFrom(Main.tile[source * width + offset, y]);
			}
		}
		foreach (int dest in transition.ClearSlots)
		{
			for (int offset = 0; offset < width; offset++)
			{
				for (int y = 0; y < height; y++)
					Main.tile[dest * width + offset, y].ClearEverything();
			}
		}

		// 原版只为尚未加帧的 section 计算方块和墙的连接。完成标记必须跟随源列，不能留在旧槽位。
		if (!Main.dedServ && Main.sectionManager != null)
			RemapSectionState(transition);
	}

	private static void RequestMapRedraw()
	{
		if (Main.dedServ || !Main.mapEnabled || Main.Map == null)
		{
			return;
		}

		// 增量队列中的局部坐标属于旧窗口。未探索格透明，无法覆盖旧窗口的像素。
		// 走原版地图加载的绘制入口，先清空纹理，再让 section 从新投影重绘。
		MapHelper.numUpdateTile = 0;
		Main.sectionManager?.ClearMapDraw();
		Main.clearMap = true;
		Main.loadMap = true;
	}

	private IEnumerable<ChunkCoord> EnumerateActiveChunks()
	{
		if (_window == null)
		{
			yield break;
		}

		int rows = ChunkGeometry.FloorDiv(_window.Height - 1, _geometry.Height) + 1;
		for (int localX = 0; localX < _window.Width; localX += _geometry.Width)
		{
			if (!_window.ContainsLocal(localX, 0))
				continue;

			long column = _geometry.GetChunkCoord(_window.ToGlobalX(localX), 0).X;
			for (int row = 0; row < rows; row++)
				yield return new ChunkCoord(column, row);
		}
	}

	private ChunkData CaptureChunk(ChunkCoord coord)
	{
		ActiveWindow window = _window!;
		ChunkData chunk = LoadStoredChunk(coord) ?? new ChunkData(coord, _geometry.Width, _geometry.Height);
		chunk.Generated = true;
		_activeLiquidOffsets.Remove(coord, out List<ushort>? offsets);
		offsets?.Clear();

		for (int x = 0; x < _geometry.Width; x++)
		{
			long globalX = _geometry.GetChunkStartX(coord) + x;
			if (!window.ContainsGlobal(globalX, 0))
				continue;

			int localX = window.ToLocalX(globalX);
			for (int y = 0; y < _geometry.Height; y++)
			{
				int localY = _geometry.GetChunkStartY(coord) + y;
				if (localY < 0 || localY >= window.Height)
				{
					continue;
				}

				TileSnapshot tile = TileSnapshotAdapter.Capture(Main.tile[localX, localY]);
				chunk.SetTileWithoutDirty(x, y, tile);
				if (tile.LiquidType > LiquidID.Shimmer || tile.LiquidAmount == 0 && tile.LiquidType != LiquidID.Water)
					(offsets ??= new()).Add(checked((ushort)(x * _geometry.Height + y)));
			}
		}

		if (offsets is { Count: > 0 })
			_activeLiquidOffsets.Add(coord, offsets);
		chunk.Dirty = true;
		VanillaPersistenceAdapter.Capture(chunk, _geometry, window);
		return chunk;
	}

	public void MarkLocalAreaDirty(int leftTile, int topTile, int rightTile, int bottomTile)
	{
		if (!IsInfiniteWorld || UsesRemoteWindowState || _window == null)
		{
			return;
		}

		leftTile = Math.Clamp(leftTile, 0, _window.Width - 1);
		rightTile = Math.Clamp(rightTile, 0, _window.Width - 1);
		topTile = Math.Clamp(topTile, 0, _window.Height - 1);
		bottomTile = Math.Clamp(bottomTile, 0, _window.Height - 1);
		if (leftTile > rightTile)
		{
			(leftTile, rightTile) = (rightTile, leftTile);
		}

		if (topTile > bottomTile)
		{
			(topTile, bottomTile) = (bottomTile, topTile);
		}

		int firstLocalX = leftTile - leftTile % _geometry.Width;
		int firstRow = topTile / _geometry.Height;
		int lastRow = bottomTile / _geometry.Height;
		for (int x = firstLocalX; x <= rightTile; x += _geometry.Width)
		{
			if (!_window.ContainsLocal(x, 0))
				continue;

			long column = _geometry.GetChunkCoord(_window.ToGlobalX(x), 0).X;
			for (int row = firstRow; row <= lastRow; row++)
				_dirtyChunks.MarkDirty(new ChunkCoord(column, row));
		}
	}

	private ChunkData? LoadStoredChunk(ChunkCoord coord)
	{
		ChunkData? chunk = _store?.Load(coord);
		if (chunk?.Generated == true)
		{
			_generatedChunks.Add(coord);
		}

		return chunk;
	}

	private void SaveChunk(ChunkData chunk, bool transferOwnership = false)
	{
		if (transferOwnership && _store is TwldChunkStore store) store.SaveOwnedChunk(chunk);
		else _store!.Save(chunk);
		if (chunk.Generated && _generatedChunks.Add(chunk.Coord))
		{
			InvalidateBoundaryCoverage();
		}

		_dirtyChunks.MarkClean(chunk.Coord);
	}

	private void InvalidateBoundaryCoverage()
	{
		_boundaryCoverageLayout = null;
	}

	private void ApplyChunk(ChunkData chunk, IReadOnlySet<NpcPersistenceKey>? carriedNpcs = null, bool applyTiles = true)
	{
		VanillaPersistenceAdapter.ClearLocalRange(chunk, _geometry, _window!, carriedNpcs);
		if (applyTiles) ProjectChunkTiles(chunk);
		VanillaPersistenceAdapter.Restore(chunk, _window!, carriedNpcs);
	}

	private void ProjectChunkTiles(ChunkData chunk)
	{
		ActiveWindow window = _window!;
		long globalStartX = _geometry.GetChunkStartX(chunk.Coord);
		int localStartY = _geometry.GetChunkStartY(chunk.Coord);
		int firstY = Math.Max(0, -localStartY);
		int endY = Math.Min(chunk.Height, window.Height - localStartY);
		_activeLiquidOffsets.Remove(chunk.Coord, out List<ushort>? offsets);
		offsets?.Clear();
		for (int x = 0; x < chunk.Width; x++)
		{
			int localX = window.ToLocalX(globalStartX + x);
			for (int y = firstY; y < endY; y++)
			{
				TileSnapshot tile = chunk[x, y];
				TileSnapshotAdapter.Apply(Main.tile[localX, localStartY + y], tile);
				if (tile.LiquidType > LiquidID.Shimmer || tile.LiquidAmount == 0 && tile.LiquidType != LiquidID.Water)
					(offsets ??= new()).Add(checked((ushort)(x * _geometry.Height + y)));
			}
		}
		if (offsets is { Count: > 0 })
			_activeLiquidOffsets.Add(chunk.Coord, offsets);
	}

	private void PublishInitialGrassWalls(VanillaPersistenceAdapter.InitialWaveQueueOrder waveQueue)
	{
		long started = Stopwatch.GetTimestamp();
		// Grass Wall 的随机流从原版步骤入口重新开始。
		WorldGen._genRand = new UnifiedRandom(WorldGen._lastSeed);
		Main.rand = new UnifiedRandom(WorldGen._lastSeed);
		ChunkCoord first = EnumerateActiveChunks().First();
		ChunkGenerator generator = (ChunkGenerator)_generator!;
		ChunkData previous = _store!.Load(first) ?? throw new InvalidOperationException($"Missing initial chunk {first}.");
		ChunkData chunk = generator.GenerateUpToStage(first, _geometry, ChunkGenerationStage.ResourceAndObject, previous);
		long preparedMs = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
		RegionalTerrain region = generator.InitialRegion;
		IReadOnlyDictionary<ChunkCoord, (int Index, TileSnapshot Tile)[]> changes = region.InitialGrassWallChanges;
		ActiveWindow window = _window!;
		// Guide 需要看到全窗的草墙。其余区块在推进到 Complete 时应用同一层。
		foreach ((ChunkCoord owner, (int Index, TileSnapshot Tile)[] edits) in changes)
		{
			long ownerX = _geometry.GetChunkStartX(owner);
			int ownerY = _geometry.GetChunkStartY(owner);
			foreach ((int offset, TileSnapshot tile) in edits)
			{
				int x = window.ToLocalX(checked(ownerX + offset / _geometry.Height));
				TileSnapshotAdapter.Apply(Main.tile[x, ownerY + offset % _geometry.Height], tile);
			}
		}
		SaveChunk(chunk, transferOwnership: true);
		waveQueue.Apply();
		if (region.GrassWallCount is { } count)
		{
			WorldGen.numTileCount = count.Count;
			WorldGen.maxTileCount = count.Limit;
		}
		Mod.Logger.Info($"Initial Grass Wall publication v{generator.ActiveVersion}, {changes.Count} changed owners, prepare={preparedMs}ms, total={(long)Stopwatch.GetElapsedTime(started).TotalMilliseconds}ms");
	}

	private void AdvanceInitialWindow(ChunkGenerationStage target, GenerationProgress progress, double endProgress)
	{
		long stageStart = Stopwatch.GetTimestamp();
		ChunkGenerator generator = (ChunkGenerator)_generator!;
		bool complete = target == ChunkGenerationStage.Complete;
		if (complete && _initialDecorationPublished) return;
		// 装饰在 Spawn Point 或 Guide 的回调末尾，仍沿用原步骤入口的随机流。
		WorldGen._genRand = new UnifiedRandom(WorldGen._lastSeed);
		Main.rand = new UnifiedRandom(WorldGen._lastSeed);
		bool replaceLiquids = complete;
		Dictionary<(long, int), StoredChest>? chests = complete ? new() : null;
		List<ChunkCoord> coords = new(EnumerateActiveChunks());
		progress.Message = $"0/{coords.Count}";
		double startProgress = progress.Value;
		Stopwatch clock = Stopwatch.StartNew();
		long setupMs = (long)Stopwatch.GetElapsedTime(stageStart).TotalMilliseconds;
		long firstChunkMs = 0, secondChunkMs = 0, previousChunkEnd = 0, maxRemainingMs = 0;
		ChunkCoord slowestOwner = default;
		VanillaPersistenceAdapter.InitialWaveQueueOrder waveQueue = new(_window!, Main.maxTilesX);
		for (int index = 0; index < coords.Count; index++)
		{
			ChunkCoord coord = coords[index];
			ChunkData previous = _store!.Load(coord) ?? throw new InvalidOperationException($"Missing initial chunk {coord}.");
			int activeBefore = replaceLiquids ? 0 : previous.Liquids.Count;
			int bufferedBefore = replaceLiquids ? 0 : previous.LiquidBuffers.Count;
			ChunkData chunk;
			if (index == 0)
			{
				generator.InitialPassStarting = name => progress.Message = name;
				try { chunk = generator.GenerateUpToStage(coord, _geometry, target, previous); }
				finally { generator.InitialPassStarting = null; }
			}
			else chunk = generator.GenerateUpToStage(coord, _geometry, target, previous);
			ProjectChunkTiles(chunk);
			if (replaceLiquids && index == 0) Liquid.numLiquid = LiquidBuffer.numLiquidBuffer = 0;
			if (chests != null)
				foreach (StoredChest chest in chunk.Chests) chests.Add((chest.GlobalX, chest.Y), chest);
			VanillaPersistenceAdapter.RestoreLiquids(chunk, _window!, activeBefore);
			VanillaPersistenceAdapter.RestoreLiquidBuffers(chunk, _window!, bufferedBefore);
			waveQueue.Include(chunk);
			SaveChunk(chunk, transferOwnership: true);
			long chunkEnd = clock.ElapsedMilliseconds;
			if (index == 0) firstChunkMs = chunkEnd;
			else if (index == 1 || chunkEnd - previousChunkEnd > maxRemainingMs)
			{
				maxRemainingMs = chunkEnd - previousChunkEnd;
				slowestOwner = coords[index];
				if (index == 1) secondChunkMs = maxRemainingMs;
			}
			previousChunkEnd = chunkEnd;
			progress.Message = $"{index + 1}/{coords.Count}";
			progress.Set(startProgress + (endProgress - startProgress) * (index + 1) / coords.Count);
		}
		long chunksMs = clock.ElapsedMilliseconds;
		waveQueue.Apply();
		if (target == ChunkGenerationStage.Complete)
		{
			(int x, int y) = generator.InitialRegion.InitialFallenLog;
			GenVars.logX = x < 0 ? x : _window!.ToLocalX(x);
			GenVars.logY = y;
			if (generator.InitialRegion.InitialLateJungleBounds is { } jungle)
			{
				GenVars.jungleMinX = _window!.ToLocalX(jungle.Min);
				GenVars.jungleMaxX = _window.ToLocalX(jungle.Max);
			}
		}
		if (complete && generator.InitialRegion.InitialMerge is { } merge)
		{
			const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
			typeof(WorldGen).GetField("mergeUp", flags)!.SetValue(null, merge.Up);
			typeof(WorldGen).GetField("mergeDown", flags)!.SetValue(null, merge.Down);
			typeof(WorldGen).GetField("mergeLeft", flags)!.SetValue(null, merge.Left);
			typeof(WorldGen).GetField("mergeRight", flags)!.SetValue(null, merge.Right);
		}
		if (complete)
		{
			for (int version = ChunkGenerator.RegionalLarvaVersion; version <= generator.ActiveVersion; version++)
				foreach ((ushort type, bool solid) in generator.InitialRegion.SolidityChanges(version)) Main.tileSolid[type] = solid;
		}
		if (replaceLiquids)
		{
			(int cycle, int stuckCount, int stuckAmount) = generator.InitialRegion.SettleUpdateState;
			Liquid.stuckCount = stuckCount;
			Liquid.stuckAmount = stuckAmount;
			typeof(Liquid).GetField("wetCounter", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, cycle);
			Liquid.quickFall = generator.InitialRegion.SettleQuickFall;
			Liquid.quickSettle = false;
		}
		if (chests != null)
		{
			GenVars.JungleItemCount = generator.InitialRegion.InitialJungleLootIndex;
			if (generator.InitialRegion.MicroCaveCountChanged)
				(WorldGen.numTileCount, WorldGen.maxTileCount, WorldGen.rockCount, WorldGen.iceCount, WorldGen.sandCount, WorldGen.lavaCount, WorldGen.shroomCount) = generator.InitialRegion.CaveCounts;
			VanillaPersistenceAdapter.RestoreInitialChests(chests, generator.InitialRegion, _window!);
			foreach ((StoneRectangle bounds, bool protect) in generator.InitialRegion.InitialMicroStructures)
			{
				int anchor = Math.Clamp(bounds.X, 0, generator.InitialRegion.Settings.Width - 1);
				Rectangle area = new(_window!.ToLocalX(anchor) + (bounds.X - anchor), bounds.Y, bounds.Width, bounds.Height);
				if (protect) GenVars.structures.AddProtectedStructure(area);
				else GenVars.structures.AddStructure(area);
			}
			RegionalStructureAdapter.PublishMicroEffects(generator.InitialRegion, _window!);
		}
		if (target == ChunkGenerationStage.Complete)
		{
			WorldGen.notTheBees = false;
			WorldGen.getGoodWorldGen = false;
			WorldGen.noTileActions = false;
			Main.tileSolid[659] = true;
			Main.tileSolid[GenVars.crackedType] = true;
			Main.tileSolid[484] = true;
			WorldGen.gen = false;
			RegionalStructureAdapter.PublishFinalRandom(generator.InitialRegion);
			Main.AnglerQuestSwap();
			typeof(WorldGen).GetField("skipFramingDuringGen", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, false);
		}
		else if (complete)
			RegionalStructureAdapter.PublishFinalRandom(generator.InitialRegion);
		if (complete) _initialDecorationPublished = true;
		Mod.Logger.Info($"Initial {target} v{generator.ActiveVersion}, {coords.Count} chunks: first={firstChunkMs}ms, remaining={chunksMs - firstChunkMs}ms, publish={clock.ElapsedMilliseconds - chunksMs}ms, setup={setupMs}ms, firstReady={setupMs + firstChunkMs}ms, second={secondChunkMs}ms, maxRemaining={maxRemainingMs}ms, owner={slowestOwner}");
	}

	private void FrameChunkRange(IReadOnlyCollection<ChunkCoord> coords)
	{
		if (_window == null || coords.Count == 0)
		{
			return;
		}

		int minSectionX = int.MaxValue;
		int maxSectionX = int.MinValue;
		int minSectionY = int.MaxValue;
		int maxSectionY = int.MinValue;
		foreach (ChunkCoord coord in coords)
		{
			int localStartX = _window.ToLocalX(_geometry.GetChunkStartX(coord));
			int localStartY = _geometry.GetChunkStartY(coord);
			int sectionX = Netplay.GetSectionX(localStartX);
			int sectionY = Netplay.GetSectionY(localStartY);
			minSectionX = Math.Min(minSectionX, sectionX);
			maxSectionX = Math.Max(maxSectionX, sectionX);
			minSectionY = Math.Min(minSectionY, sectionY);
			maxSectionY = Math.Max(maxSectionY, sectionY);
		}

		if (Main.sectionManager != null)
		{
			WorldGen.SectionTileFrame(minSectionX, minSectionY, maxSectionX, maxSectionY);
		}
		else
		{
			WorldGen.GetSectionBounds(minSectionX, minSectionY, maxSectionX, maxSectionY, out int left, out int right, out int top, out int bottom);
			// 专用服务器没有客户端 section 管理器，仍需对新投影的图格加帧。
			for (int x = left - 1; x <= right; x++)
			{
				for (int y = top - 1; y <= bottom; y++)
					WorldGen.Reframe(x, y, resetFrame: true);
			}
		}
	}

	private static void ShiftEntities(ActiveWindow previous, ActiveWindow next)
	{
		bool contiguous = previous.IsContiguous && next.IsContiguous;
		double uniformShift = contiguous ? (double)((decimal)previous.OriginX - next.OriginX) : 0d;
		bool StaysMapped(float pixelX)
		{
			int x = (int)Math.Floor(pixelX / 16d);
			return previous.ContainsLocal(x, 0) && next.ContainsGlobal(previous.ToGlobalX(x), 0);
		}

		Vector2 OffsetAt(float pixelX)
		{
			int localX = (int)Math.Floor(pixelX / 16d);
			double shift = 0;
			if (contiguous)
				shift = uniformShift;
			else if (previous.ContainsLocal(localX, 0))
			{
				long globalX = previous.ToGlobalX(localX);
				if (next.ContainsGlobal(globalX, 0))
					shift = next.ToLocalX(globalX) - localX;
			}
			return new Vector2((float)(shift * 16d), 0f);
		}

		Vector2 screenOffset = OffsetAt(Main.screenPosition.X);
		for (int i = 0; i < Main.maxPlayers; i++)
		{
			Player player = Main.player[i];
			if (player == null || !player.active)
			{
				continue;
			}

			Vector2 offset = OffsetAt(player.position.X);
			if (!contiguous && i == Main.myPlayer)
				screenOffset = offset;
			player.position += offset;
			player.oldPosition += offset;
		}

		foreach (NPC npc in Main.npc)
		{
			if (npc == null || !npc.active)
			{
				continue;
			}

			if (!StaysMapped(npc.position.X))
			{
				npc.active = false;
				continue;
			}

			Vector2 offset = OffsetAt(npc.position.X);
			npc.position += offset;
			npc.oldPosition += offset;
		}

		foreach (Item item in Main.item)
		{
			if (item == null || !item.active)
			{
				continue;
			}

			if (StaysMapped(item.position.X))
				item.position += OffsetAt(item.position.X);
			else
				item.active = false;
		}

		foreach (Projectile projectile in Main.projectile)
		{
			if (projectile == null || !projectile.active)
			{
				continue;
			}

			if (!StaysMapped(projectile.position.X))
			{
				projectile.active = false;
				continue;
			}

			Vector2 offset = OffsetAt(projectile.position.X);
			projectile.position += offset;
			projectile.oldPosition += offset;
		}

		Main.screenPosition += screenOffset;
	}

	private readonly record struct PlayerAnchor(int WhoAmI, long? GlobalTileX, float PixelOffsetX, float LocalY, float OldLocalY);

	private static PlayerAnchor[] CapturePlayerAnchors(ActiveWindow window)
	{
		List<PlayerAnchor> anchors = new();
		for (int i = 0; i < Main.maxPlayers; i++)
		{
			Player player = Main.player[i];
			if (player == null || !player.active)
				continue;

			int x = (int)Math.Floor(player.position.X / 16d);
			long? globalX = window.ContainsLocal(x, 0) ? window.ToGlobalX(x) : null;
			anchors.Add(new PlayerAnchor(i, globalX, player.position.X - x * 16, player.position.Y, player.oldPosition.Y));
		}
		return anchors.ToArray();
	}

	private static void RestorePlayerAnchors(PlayerAnchor[] anchors, ActiveWindow window)
	{
		foreach (PlayerAnchor anchor in anchors)
		{
			Player player = Main.player[anchor.WhoAmI];
			if (player == null || !player.active)
				continue;

			if (anchor.GlobalTileX is long globalX && window.ContainsGlobal(globalX, 0))
			{
				float x = window.ToLocalX(globalX) * 16 + anchor.PixelOffsetX;
				player.oldPosition.X += x - player.position.X;
				player.position.X = x;
			}
			player.position.Y = anchor.LocalY;
			player.oldPosition.Y = anchor.OldLocalY;
		}
	}

}
