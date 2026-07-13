using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.GameContent;
using Terraria.GameContent.Generation;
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
using TerrariaInfiniteWorld.Core.Config;
using TerrariaInfiniteWorld.Core.Persistence;
using TerrariaInfiniteWorld.Core.World;
using TerrariaInfiniteWorld.Core.Worldgen;

namespace TerrariaInfiniteWorld.Systems;

/// <summary>
/// 无限世界核心系统。管理滑动窗口、chunk 生成/加载/卸载/持久化、
/// 世界特征扫描、自动保存、边界控制和多人同步等全部逻辑。
/// </summary>
// TODO: 此类承担了过多职责（2500+ 行），可拆分为多个子系统（生成、持久化、同步等）
public sealed class InfiniteWorldSystem : ModSystem
{
	private const int DataVersion = 3;
	private const int SaveFormatVersion = 3;
	/// <summary>窗口状态同步间隔（tick）。</summary>
	private const int WindowSyncIntervalTicks = 300;
	private const int LiquidCrossViewEdgePadding = 8;
	private const long UnassignedNpcSpawnLimitView = long.MinValue;
	private const string WorldSpawnGlobalXKey = "worldSpawnGlobalX";
	private const string WorldSpawnTileYKey = "worldSpawnTileY";
	private static long[] _npcSpawnLimitViewOrigins = Array.Empty<long>();
	private static bool UsesRemoteWindowState => Main.netMode == NetmodeID.MultiplayerClient;
	private readonly ChunkGeometry _geometry = new();
	private readonly InfiniteWorldConfig _config = new();
	private readonly DynamicWorldBoundaryController _boundaries;
	private readonly DirtyChunkTracker _dirtyChunks = new();
	private ActiveWindow? _window;
	private IChunkStore? _store;
	private MacroWorldgenHost? _macroWorldgenHost;
	private MacroWorldgenGenerator? _macroWorldgenGenerator;
	private readonly HashSet<ChunkCoord> _generatedChunks = new();
	private bool _boundaryCoverageCached;
	private long _boundaryCoverageOriginX;
	private int _boundaryCoverageWidth;
	private int _boundaryCoverageHeight;
	private bool _initialized;
	private bool _leftEdgeGenerated;
	private bool _rightEdgeGenerated;
	private bool _lastSyncedLeftEdgeGenerated;
	private bool _lastSyncedRightEdgeGenerated;
	private int _autosaveTimer;
	private int _windowSyncTimer;
	private long _lastSyncedOriginX;
	private bool _pendingLoadedWorldChunking;
	private InfiniteWorldSizeId _worldSizeId = InfiniteWorldSizeId.Large;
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
	private delegate void LiquidUpdateOrig(Liquid self);
	private delegate void LiquidUpdateHook(LiquidUpdateOrig orig, Liquid self);

	public InfiniteWorldSystem()
	{
		_boundaries = new DynamicWorldBoundaryController(_config);
	}

	internal bool IsInfiniteWorld => _worldSizeId == InfiniteWorldSizeId.Infinite;

	private void RefreshWorldSizeId()
	{
		_worldSizeId = InfiniteWorldCreationSystem.ResolveWorldSizeId(Main.ActiveWorldFileData);
	}

	private void RefreshWorldSizeId(int worldWidth, int worldHeight)
	{
		if (InfiniteWorldCreationSystem.TryGetWorldSizeId(worldWidth, worldHeight, out InfiniteWorldSizeId sizeId))
		{
			_worldSizeId = sizeId;
			return;
		}

		RefreshWorldSizeId();
	}

	public override void Load()
	{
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
		_window = null;
		_store = null;
		_macroWorldgenHost = null;
		_macroWorldgenGenerator = null;
		ResetNpcSpawnLimitViews();
		_dirtyChunks.Clear();
		_generatedChunks.Clear();
		InvalidateBoundaryCoverage();
		_initialized = false;
		_leftEdgeGenerated = false;
		_rightEdgeGenerated = false;
		_lastSyncedLeftEdgeGenerated = false;
		_lastSyncedRightEdgeGenerated = false;
		_autosaveTimer = 0;
		_windowSyncTimer = 0;
		_lastSyncedOriginX = 0L;
		_pendingLoadedWorldChunking = false;
		_worldSizeId = InfiniteWorldSizeId.Large;
		_hasWorldSpawn = false;
		_worldSpawnGlobalX = 0L;
		_worldSpawnTileY = 0;
		_boundaries.RestoreFinite();
	}

	public override void OnWorldLoad()
	{
		RefreshWorldSizeId();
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
		RefreshWorldSizeId();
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
		_lastSyncedOriginX = _window?.OriginX ?? 0L;
	}

	public override void ModifyWorldGenTasks(List<GenPass> tasks, ref double totalWeight)
	{
		bool isInfiniteWorld = InfiniteWorldCreationSystem.IsInfiniteWorld(Main.maxTilesX, Main.maxTilesY);
		if (!isInfiniteWorld)
		{
			RefreshWorldSizeId();
			isInfiniteWorld = IsInfiniteWorld;
		}

		if (!isInfiniteWorld)
		{
			return;
		}

		// Capture the complete vanilla order before replacing the adapted Terrain pass.
		// Runtime generation has no WorldGen coordinate redirection: unadapted passes operate
		// against the finite Main.tile macro window exactly as vanilla sees it.
		int seed = Main.ActiveWorldFileData?.Seed ?? Main.worldID;
		_macroWorldgenHost = new MacroWorldgenHost(tasks.ToArray(), seed);
		_macroWorldgenGenerator = new MacroWorldgenGenerator(_macroWorldgenHost);
		int terrainIndex = tasks.FindIndex(task => task.Name == "Terrain");
		if (terrainIndex >= 0)
		{
			double terrainWeight = tasks[terrainIndex].Weight;
			tasks[terrainIndex] = new PassLegacy(
				"Terrain",
				(GenerationProgress progress, GameConfiguration passConfig) => ApplyInitialTerrainAdapter(progress, passConfig),
				terrainWeight);
		}

		InfiniteWorldCreationSystem.MarkWorldGenTasksModified(tasks);
	}

	private void ApplyInitialTerrainAdapter(GenerationProgress progress, GameConfiguration configuration)
	{
		ActiveWindow window = CreateActiveWindow(0, Main.maxTilesX, Main.maxTilesY);
		if (_macroWorldgenHost?.TryApplyAdapter("Terrain", window, progress, configuration) != true)
		{
			throw new InvalidOperationException("Terrain adapter is unavailable during initial world generation.");
		}
	}

	public override void LoadWorldData(TagCompound tag)
	{
		RefreshWorldSizeId();
		if (!IsInfiniteWorld)
		{
			_initialized = false;
			_window = null;
			_store = null;
			_macroWorldgenHost = null;
			_macroWorldgenGenerator = null;
			_lastSyncedOriginX = 0L;
			_hasWorldSpawn = false;
			_worldSpawnGlobalX = 0L;
			_worldSpawnTileY = 0;
			return;
		}

		bool hasInfiniteWorldMarker = HasInfiniteWorldSaveDataVersion(tag) || HasInfiniteWorldHeaderTag(tag);
		bool hasLegacyData = HasLegacyInfiniteWorldData(tag);
		if (!hasInfiniteWorldMarker && !hasLegacyData)
		{
			_initialized = false;
			_window = CreateActiveWindow(0L, Main.maxTilesX, Main.maxTilesY);
			_lastSyncedOriginX = 0L;
			_store = new TwldChunkStore();
			EnsureRuntime();
			TryCaptureWorldSpawnTruthFromMain();
			return;
		}

		if (hasInfiniteWorldMarker && tag.GetInt("saveFormatVersion") != SaveFormatVersion)
		{
			throw new InvalidDataException($"Unsupported TerrariaInfiniteWorld save format version {tag.GetInt("saveFormatVersion")}.");
		}

		_initialized = tag.GetBool("initialized");
		long originX = tag.ContainsKey("originX") ? AlignWindowOriginToChunk(tag.GetLong("originX")) : 0L;
		_window = CreateActiveWindow(originX, Main.maxTilesX, Main.maxTilesY);
		_lastSyncedOriginX = originX;
		_store = new TwldChunkStore();
		TwldChunkStore twldStore = (TwldChunkStore)_store;
		int skippedChunkCount = twldStore.LoadWorldData(tag, out bool chunksContainerCorrupted);
		if (chunksContainerCorrupted)
		{
			string twldPath = Path.ChangeExtension(Main.worldPathName, ".twld");
			bool hasTwldBackup = FileUtilities.Exists(twldPath + ".bak", Main.ActiveWorldFileData?.IsCloudSave == true);
			if (hasTwldBackup)
			{
				throw new InvalidDataException("Infinite world chunk container is corrupted. Falling back to tModLoader backup recovery.");
			}

			Mod.Logger.Warn("Infinite world chunk container is corrupted and no .twld.bak backup was found. Loading with an empty chunk store.");
		}
		else if (skippedChunkCount > 0)
		{
			Mod.Logger.Warn($"Skipped {skippedChunkCount} corrupted infinite-world chunks while loading world data.");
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
		RefreshWorldSizeId();
		if (!IsInfiniteWorld || UsesRemoteWindowState)
		{
			return;
		}

		CompletePendingLoadedWorldChunking();
		EnsureRuntime();
		FlushActiveWindow();
		RefreshDynamicBoundaryCoverage();
		if (!_hasWorldSpawn)
		{
			TryCaptureWorldSpawnTruthFromMain();
		}

		tag["saveFormatVersion"] = SaveFormatVersion;
		tag["version"] = DataVersion;
		tag["initialized"] = _initialized;
		tag["originX"] = AlignWindowOriginToChunk(_window?.OriginX ?? 0L);
		if (_hasWorldSpawn)
		{
			tag[WorldSpawnGlobalXKey] = _worldSpawnGlobalX;
			tag[WorldSpawnTileYKey] = _worldSpawnTileY;
		}

		if (_store is TwldChunkStore twldStore)
		{
			// The active window is already persisted by vanilla .wld/.twld save data.
			// Keep runtime chunk state intact and filter active chunks only at export time.
			HashSet<ChunkCoord> activeChunks = new(EnumerateActiveChunks());
			twldStore.SaveWorldData(tag, activeChunks);
		}
	}

	public override void SaveWorldHeader(TagCompound tag)
	{
		RefreshWorldSizeId();
		if (!IsInfiniteWorld)
		{
			return;
		}

		tag["saveKind"] = "InfiniteWorld";
	}

	internal static bool HasInfiniteWorldHeaderTag(TagCompound tag)
	{
		return tag.ContainsKey("saveKind")
			&& tag.GetString("saveKind") == "InfiniteWorld";
	}

	private static bool HasInfiniteWorldSaveDataVersion(TagCompound tag)
	{
		return tag.ContainsKey("saveFormatVersion");
	}

	private static bool HasLegacyInfiniteWorldData(TagCompound tag)
	{
		return tag.ContainsKey("initialized")
			|| tag.ContainsKey("originX")
			|| tag.ContainsKey("chunks");
	}

	public override void NetSend(BinaryWriter writer)
	{
		RefreshWorldSizeId();
		if (!IsInfiniteWorld)
		{
			writer.Write(false);
			writer.Write(0L);
			writer.Write(Main.maxTilesX);
			writer.Write(Main.maxTilesY);
			writer.Write(false);
			writer.Write(false);
			return;
		}

		EnsureRuntime();
		if (!UsesRemoteWindowState)
		{
			RefreshDynamicBoundaryCoverage();
		}

		writer.Write(_initialized);
		writer.Write(AlignWindowOriginToChunk(_window?.OriginX ?? 0L));
		writer.Write(_window?.Width ?? Main.maxTilesX);
		writer.Write(_window?.Height ?? Main.maxTilesY);
		writer.Write(_leftEdgeGenerated);
		writer.Write(_rightEdgeGenerated);
		writer.Write(_hasWorldSpawn);
		writer.Write(_worldSpawnGlobalX);
		writer.Write(_worldSpawnTileY);
	}

	public override void NetReceive(BinaryReader reader)
	{
		InfiniteWorldWindowSyncState state = new(reader.ReadBoolean(), reader.ReadInt64(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadBoolean(), reader.ReadBoolean());
		bool hasWorldSpawn = reader.ReadBoolean();
		long worldSpawnGlobalX = reader.ReadInt64();
		int worldSpawnTileY = reader.ReadInt32();
		RefreshWorldSizeId(state.Width, state.Height);
		if (!IsInfiniteWorld)
		{
			return;
		}

		_hasWorldSpawn = hasWorldSpawn;
		_worldSpawnGlobalX = worldSpawnGlobalX;
		_worldSpawnTileY = worldSpawnTileY;
		ReceiveWindowState(state);
	}

	public override void PreSaveAndQuit()
	{
		RefreshWorldSizeId();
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
		_pendingLoadedWorldChunking = false;
		if (_store != null)
		{
			FlushActiveWindow();
		}

		_boundaries.RestoreFinite();
	}

	public override void PreUpdatePlayers()
	{
		if (!IsInfiniteWorld)
		{
			return;
		}

		UpdateDynamicWorldBounds();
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
		VanillaPersistenceAdapter.RemoveUnsafeLiquidUpdates();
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
		PrepareNearbyRecenterTargetWindows();
		if (Main.netMode == NetmodeID.Server)
		{
			TryRecenterAroundPlayers();
			MarkActivePlayerAreasDirty();
			SyncWindowStateIfNeeded(force: false);
		}
		else if (!Main.dedServ)
		{
			if (!TryRecenterAroundPlayer(Main.LocalPlayer))
			{
				TryRecenterAroundScreen();
			}

			MarkActivePlayerAreaDirty(Main.LocalPlayer);
		}

		_autosaveTimer++;
		if (_autosaveTimer >= _config.AutosaveIntervalTicks)
		{
			_autosaveTimer = 0;
			FlushActiveWindow();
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

		globalPixelX = (double)_window.OriginX * 16d + player.position.X;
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

		if (!_initialized || !player.active || player.dead)
		{
			return false;
		}

		EnsureRuntime();
		if (_window == null)
		{
			return false;
		}

		long previousOriginX = _window.OriginX;
		long globalTileX = (long)Math.Floor(globalPixelX / 16d);
		if (!MoveWindowToContain(globalTileX))
		{
			return false;
		}

		if (Main.netMode == NetmodeID.Server && previousOriginX != _window.OriginX)
		{
			SyncWindowStateIfNeeded(force: true);
		}

		float localPixelX = (float)(globalPixelX - (double)_window.OriginX * 16d);
		if (localPixelX < 0f || localPixelX > _window.Width * 16f - player.width)
		{
			return false;
		}

		float maxPixelY = Math.Max(0f, _window.Height * 16f - player.height);
		player.position = new Vector2(localPixelX, Math.Clamp(pixelY, 0f, maxPixelY));
		player.oldPosition = player.position + player.BlehOldPositionFixer;
		player.velocity = Vector2.Zero;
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

		int safePadding = Math.Max(100, _config.RecenterThresholdTiles + 16);
		int startX = Math.Max(5, safePadding);
		int endExclusive = Math.Min(_window!.Width - 5, _window.Width - safePadding);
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

	private bool TryProjectWorldSpawnIntoWindow(ref int floorX, ref int floorY, out bool foundSafeSpawnArea)
	{
		foundSafeSpawnArea = false;
		if (!IsInfiniteWorld || !_initialized || _window == null || Main.gameMenu)
		{
			return false;
		}

		if (!_hasWorldSpawn && !TryCaptureWorldSpawnTruthFromMain())
		{
			return false;
		}

		long globalSpawnX = _worldSpawnGlobalX;
		if (!MoveWindowToLoadedTeleportView(globalSpawnX))
		{
			return false;
		}

		int localSpawnX = _window.ToLocalX(globalSpawnX);
		int resolvedFloorY = _worldSpawnTileY;
		if (!IsWorldSpawnAreaClear(localSpawnX, resolvedFloorY))
		{
			for (int offsetY = 0; offsetY < 30; offsetY++)
			{
				if (IsWorldSpawnAreaClear(localSpawnX, resolvedFloorY - offsetY))
				{
					resolvedFloorY -= offsetY;
					foundSafeSpawnArea = true;
					break;
				}
			}
		}
		else
		{
			resolvedFloorY = DescendFromDefaultSpawnSpace(localSpawnX, resolvedFloorY);
		}

		floorX = localSpawnX;
		floorY = resolvedFloorY;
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

		// Match the inverse of vanilla Spawn_SetPosition as closely as possible:
		// X = floorX * 16 + 8 - width / 2, Y = floorY * 16 - height.
		long spawnGlobalTileX = (long)Math.Round((globalPixelX + player.width / 2d - 8d) / 16d, MidpointRounding.AwayFromZero);
		int spawnTileY = Math.Clamp((int)Math.Round((pixelY + player.height) / 16f, MidpointRounding.AwayFromZero), 0, Main.maxTilesY - 1);
		if (!MoveWindowToContain(spawnGlobalTileX))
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

		if (Main.spawnTileY < 0)
		{
			return false;
		}

		_worldSpawnGlobalX = _window == null
			? Main.spawnTileX
			: _window.OriginX + Main.spawnTileX;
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

	internal bool TryProjectGlobalTileIntoWindow(long globalTileX, int tileY, out int localTileX, out int localTileY)
	{
		localTileX = 0;
		localTileY = tileY;
		if (!IsInfiniteWorld)
		{
			return false;
		}

		EnsureRuntime();
		if (_window == null || !MoveWindowToContain(globalTileX))
		{
			return false;
		}

		localTileX = _window.ToLocalX(globalTileX);
		localTileY = tileY;
		return WorldGen.InWorld(localTileX, localTileY, 0);
	}

	internal bool TrySetInfiniteBedSpawn(Player player, int localTileX, int tileY)
	{
		if (!IsInfiniteWorld || _window == null)
		{
			return false;
		}

		long globalTileX = _window.OriginX + localTileX;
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

		return TryProjectGlobalTileIntoWindow(globalTileX, tileY, out localTileX, out localTileY);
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

		if (!TrySetInfiniteBedSpawn(player, player.SpawnX, player.SpawnY))
		{
			return;
		}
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

	private bool MoveWindowToLoadedTeleportView(long globalTileX)
	{
		if (Main.netMode == NetmodeID.MultiplayerClient)
		{
			return _window?.ContainsGlobal(globalTileX, 0) == true;
		}

		if (_window == null)
		{
			return false;
		}

		if (_window.ContainsGlobal(globalTileX, 0))
		{
			return true;
		}

		long oldOriginX = _window.OriginX;
		long desiredOriginX = globalTileX - _window.Width / 2L;
		long newOriginX = AlignWindowOriginToChunk(desiredOriginX);
		MoveWindowChunkAligned(newOriginX, syncWindowState: true);
		return _window.ContainsGlobal(globalTileX, 0);
	}

	private static int FindWorldSpawnFloorY(int floorX, int floorY)
	{
		if (!IsWorldSpawnAreaClear(floorX, floorY))
		{
			for (int offsetY = 0; offsetY < 30; offsetY++)
			{
				if (IsWorldSpawnAreaClear(floorX, floorY - offsetY))
				{
					return floorY - offsetY;
				}
			}

			return floorY;
		}

		return DescendFromDefaultSpawnSpace(floorX, floorY);
	}

	private static int DescendFromDefaultSpawnSpace(int x, int y)
	{
		for (int offsetY = 0; offsetY < 50; offsetY++)
		{
			for (int offsetX = -1; offsetX <= 1; offsetX++)
			{
				if (IsSolidSpawnTile(x + offsetX, y + offsetY))
				{
					return y + offsetY;
				}
			}
		}

		return y;
	}

	private static bool IsWorldSpawnAreaClear(int floorX, int floorY)
	{
		for (int x = floorX - 1; x < floorX + 2; x++)
		{
			for (int y = floorY - 3; y < floorY; y++)
			{
				if (!WorldGen.InWorld(x, y, 0))
				{
					return false;
				}

				Tile tile = Main.tile[x, y];
				if ((tile.HasTile && Main.tileSolid[tile.TileType] && !Main.tileSolidTop[tile.TileType]) || tile.LiquidAmount > 0)
				{
					return false;
				}
			}
		}

		return true;
	}

	private static bool IsSolidSpawnTile(int x, int y)
	{
		if (!WorldGen.InWorld(x, y, 0))
		{
			return false;
		}

		Tile tile = Main.tile[x, y];
		return tile.HasTile && (Main.tileSolid[tile.TileType] || !Main.tileSolidTop[tile.TileType]);
	}

	private static void ForceClearSpawnArea(int floorX, int floorY)
	{
		for (int x = floorX - 1; x < floorX + 2; x++)
		{
			for (int y = floorY - 3; y < floorY; y++)
			{
				if (!WorldGen.InWorld(x, y, 0))
				{
					continue;
				}

				Tile tile = Main.tile[x, y];
				if (tile.HasTile && Main.tileSolid[tile.TileType] && !Main.tileSolidTop[tile.TileType])
				{
					WorldGen.KillTile(x, y);
				}

				if (tile.LiquidAmount > 0)
				{
					tile.LiquidAmount = 0;
					WorldGen.SquareTileFrame(x, y);
				}
			}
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
		if (!system.IsInfiniteWorld)
		{
			return orig(self, ref floorX, ref floorY);
		}

		if (!system.TryProjectWorldSpawnIntoWindow(ref floorX, ref floorY, out bool foundSafeSpawnArea))
		{
			return orig(self, ref floorX, ref floorY);
		}

		return foundSafeSpawnArea;
	}

	private static void SpawnDetour(SpawnOrig orig, Player self, PlayerSpawnContext context)
	{
		InfiniteWorldSystem system = ModContent.GetInstance<InfiniteWorldSystem>();
		if (!system.IsInfiniteWorld)
		{
			orig(self, context);
			return;
		}

		int previousDepth = _spawnContextDepth;
		PlayerSpawnContext previousContext = _currentSpawnContext;
		int previousPlayer = _currentSpawningPlayer;
		_spawnContextDepth++;
		_currentSpawnContext = context;
		_currentSpawningPlayer = self.whoAmI;
		try
		{
			orig(self, context);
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

		// Biome spread is allowed everywhere in deterministic generation mode.
		orig(i, j);
	}

	private static void LiquidUpdateDetour(LiquidUpdateOrig orig, Liquid self)
	{
		InfiniteWorldSystem? system = ModContent.GetInstance<InfiniteWorldSystem>();
		if (system == null || !system.IsInfiniteWorld || system._window == null)
		{
			orig(self);
			return;
		}

		system.CaptureOutboundLiquidFlow(self);
		orig(self);
		system.CaptureOutboundLiquidFlow(self);
	}

	private void CaptureOutboundLiquidFlow(Liquid liquid)
	{
		if (_window == null || _store == null || liquid == null || !IsLiquidCrossViewEdgeLocation(liquid.x, liquid.y))
		{
			return;
		}

		Tile sourceTile = Main.tile[liquid.x, liquid.y];
		if (sourceTile == null || sourceTile.LiquidAmount == 0)
		{
			return;
		}

		if (liquid.x < LiquidCrossViewEdgePadding)
		{
			TryCaptureOutboundLiquidUpdate(sourceTile, _window.OriginX - 1L, liquid.y);
		}

		if (liquid.x >= Main.maxTilesX - LiquidCrossViewEdgePadding)
		{
			TryCaptureOutboundLiquidUpdate(sourceTile, _window.RightExclusive, liquid.y);
		}
	}

	private void TryCaptureOutboundLiquidUpdate(Tile sourceTile, long globalX, int y)
	{
		if (_window == null || _store == null || y < 0 || y >= Main.maxTilesY)
		{
			return;
		}

		ChunkCoord coord = _geometry.GetChunkCoord(globalX, y);
		if (!IsChunkGenerated(coord))
		{
			return;
		}

		ChunkData? chunk = LoadStoredChunk(coord);
		if (chunk == null)
		{
			return;
		}

		int chunkLocalX = _geometry.GetLocalX(globalX);
		int chunkLocalY = _geometry.GetLocalY(y);
		TileSnapshot snapshot = chunk[chunkLocalX, chunkLocalY];
		if (snapshot.LiquidAmount == 0 || snapshot.LiquidKind != TileSnapshotAdapter.GetLiquidKind(sourceTile) || chunk.Liquids.Exists(liquid => liquid.GlobalX == globalX && liquid.Y == y))
		{
			return;
		}

		chunk.Liquids.Add(new StoredLiquid
		{
			GlobalX = globalX,
			Y = y,
			Deferred = true
		});
		chunk.Dirty = true;
		SaveChunk(chunk);
	}

	private static bool IsLiquidCrossViewEdgeLocation(int x, int y)
	{
		return x < LiquidCrossViewEdgePadding
			|| x >= Main.maxTilesX - LiquidCrossViewEdgePadding
			|| y < LiquidCrossViewEdgePadding
			|| y >= Main.maxTilesY - LiquidCrossViewEdgePadding;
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
		float savedX = wof.position.X;
		float safeMin = 700f;
		float safeMax = (Main.maxTilesX - 40) * 16f;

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
			if (!CountsTowardSpawnLimit(npc) || !IsNpcInCurrentSpawnLimitView(i) || !activeRange.Intersects(npc.Hitbox))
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

	private bool IsNpcInCurrentSpawnLimitView(int npcIndex)
	{
		long originX = npcIndex >= 0 && npcIndex < _npcSpawnLimitViewOrigins.Length ? _npcSpawnLimitViewOrigins[npcIndex] : UnassignedNpcSpawnLimitView;
		return originX == UnassignedNpcSpawnLimitView || (_window != null && originX == _window.OriginX);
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

	internal bool TryGetWindowOrigin(out long originX)
	{
		if (!IsInfiniteWorld)
		{
			originX = 0L;
			return false;
		}

		originX = _window?.OriginX ?? 0L;
		return _window != null;
	}

	internal bool TryGetDebugViewSnapshot(out ActiveWindow window, out ChunkCoord[] activeChunks, out int chunkWidth, out int chunkHeight, out int recenterThresholdTiles)
	{
		chunkWidth = _geometry.Width;
		chunkHeight = _geometry.Height;
		recenterThresholdTiles = _config.RecenterThresholdTiles;
		activeChunks = Array.Empty<ChunkCoord>();
		window = CreateActiveWindow(0L, Main.maxTilesX, Main.maxTilesY);
		if (!IsInfiniteWorld || _window == null)
		{
			return false;
		}

		window = CreateActiveWindow(_window.OriginX, _window.Width, _window.Height);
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
		bool generated = _initialized && (Main.netMode == NetmodeID.MultiplayerClient || _store != null);
		_boundaries.Apply(_window, generated, _leftEdgeGenerated, _rightEdgeGenerated);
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

		if (_boundaryCoverageCached &&
			_boundaryCoverageOriginX == _window.OriginX &&
			_boundaryCoverageWidth == _window.Width &&
			_boundaryCoverageHeight == _window.Height)
		{
			return;
		}

		_leftEdgeGenerated = TryEnsureRecenterTargetWindowReady(-1, generateMissing: false);
		_rightEdgeGenerated = TryEnsureRecenterTargetWindowReady(1, generateMissing: false);
		_boundaryCoverageOriginX = _window.OriginX;
		_boundaryCoverageWidth = _window.Width;
		_boundaryCoverageHeight = _window.Height;
		_boundaryCoverageCached = true;
	}

	private void PrepareNearbyRecenterTargetWindows()
	{
		if (_window == null || Main.gameMenu || UsesRemoteWindowState)
		{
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

	private bool IsNearLeftRecenterBoundary(int tileX)
	{
		return tileX < GetRecenterPreloadThresholdTiles();
	}

	private bool IsNearRightRecenterBoundary(int tileX)
	{
		return tileX > _window!.Width - GetRecenterPreloadThresholdTiles();
	}

	private int GetRecenterPreloadThresholdTiles()
	{
		int maxPreloadTiles = Math.Max(0, _config.RecenterThresholdTiles);
		int minPreloadTiles = Math.Min(64, maxPreloadTiles);
		int preloadTiles = Math.Clamp(_config.DynamicBoundaryPaddingTiles / 2, minPreloadTiles, maxPreloadTiles);
		return Math.Min(_window!.Width / 2, _config.RecenterThresholdTiles + preloadTiles);
	}

	private bool TryEnsureRecenterTargetWindowReady(int direction, bool generateMissing)
	{
		if (_window == null || _store == null)
		{
			return false;
		}

		if (generateMissing && UsesRemoteWindowState)
		{
			return false;
		}

		long oldOriginX = _window.OriginX;
		long newOriginX = GetRecenterTargetOriginX(direction);
		(_, _, List<ChunkCoord> enteringChunks) = BuildChunkAlignedWindowMovePlan(oldOriginX, newOriginX);
		if (generateMissing && !EnsureMacroChunksGenerated(enteringChunks))
		{
			return false;
		}

		foreach (ChunkCoord coord in enteringChunks)
		{
			if (!IsChunkGenerated(coord))
			{
				return false;
			}
		}

		return true;
	}

	private bool EnsureMacroChunksGenerated(IReadOnlyCollection<ChunkCoord> requestedChunks)
	{
		if (requestedChunks.Count == 0)
		{
			return true;
		}

		if (Main.netMode == NetmodeID.MultiplayerClient || _store == null || _macroWorldgenGenerator == null)
		{
			return false;
		}

		HashSet<long> requestedMacroXs = new();
		HashSet<long> macroXsToGenerate = new();
		List<ChunkCoord> missingChunks = new();
		foreach (ChunkCoord requestedCoord in requestedChunks)
		{
			long macroX = MacroChunkGeometry.GetMacroX(requestedCoord);
			if (!requestedMacroXs.Add(macroX))
			{
				continue;
			}

			bool macroHasMissingChunks = false;
			foreach (ChunkCoord coord in MacroChunkGeometry.EnumerateChunks(macroX, _geometry, Main.maxTilesY))
			{
				if (!IsChunkGenerated(coord))
				{
					macroHasMissingChunks = true;
					missingChunks.Add(coord);
				}
			}

			if (macroHasMissingChunks)
			{
				macroXsToGenerate.Add(macroX);
			}
		}

		if (macroXsToGenerate.Count == 0)
		{
			return true;
		}

		#region debug-point B:runtime-generation-phases
		Stopwatch flushStopwatch = Stopwatch.StartNew();
		#endregion
		FlushActiveWindow();
		#region debug-point B:runtime-generation-phases
		flushStopwatch.Stop();
		Stopwatch generationStopwatch = Stopwatch.StartNew();
		#endregion
		try
		{
			foreach (long macroX in macroXsToGenerate)
			{
				_macroWorldgenGenerator.GenerateMacro(macroX, _geometry);
			}

			#region debug-point B:runtime-generation-phases
			generationStopwatch.Stop();
			Stopwatch saveStopwatch = Stopwatch.StartNew();
			#endregion
			foreach (ChunkCoord coord in missingChunks)
			{
				ChunkData chunk = _macroWorldgenGenerator.Generate(coord, _geometry);
				if (!chunk.Generated)
				{
					return false;
				}

				SaveChunk(chunk);
			}
			#region debug-point B:runtime-generation-phases
			saveStopwatch.Stop();
			Mod.Logger.Info($"[DEBUG] runtime-generation-stall macros={macroXsToGenerate.Count} chunks={missingChunks.Count} flushMs={flushStopwatch.ElapsedMilliseconds} generateMs={generationStopwatch.ElapsedMilliseconds} saveMs={saveStopwatch.ElapsedMilliseconds}");
			#endregion

			return true;
		}
		finally
		{
			#region debug-point C:runtime-generation-restore
			Stopwatch restoreStopwatch = Stopwatch.StartNew();
			#endregion
			RestoreActiveWindow();
			#region debug-point C:runtime-generation-restore
			restoreStopwatch.Stop();
			Mod.Logger.Info($"[DEBUG] runtime-generation-stall restoreMs={restoreStopwatch.ElapsedMilliseconds}");
			#endregion
		}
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

	private long GetRecenterTargetOriginX(int direction)
	{
		int normalizedDirection = direction < 0 ? -1 : 1;
		return _window!.OriginX + normalizedDirection * (long)GetRecenterShiftTiles();
	}

	private int GetRecenterShiftTiles()
	{
		return Math.Min(_config.RecenterShiftTiles, _window!.Width / 3);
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

		long originX = AlignWindowOriginToChunk(_window.OriginX);
		state = new InfiniteWorldWindowSyncState(_initialized, originX, _window.Width, _window.Height, _leftEdgeGenerated, _rightEdgeGenerated);
		return true;
	}

	internal void ReceiveWindowState(InfiniteWorldWindowSyncState state)
	{
		RefreshWorldSizeId(state.Width, state.Height);
		if (!IsInfiniteWorld)
		{
			return;
		}

		long alignedOriginX = AlignWindowOriginToChunk(state.OriginX);
		long previousOriginX = _window?.OriginX ?? alignedOriginX;
		int previousWidth = _window?.Width ?? state.Width;
		int previousHeight = _window?.Height ?? state.Height;
		bool wasInitialized = _initialized;
		bool shouldShiftClientEntities = UsesRemoteWindowState
			&& _initialized
			&& _window != null
			&& previousOriginX != alignedOriginX;
		bool shouldRefreshClientMap = UsesRemoteWindowState
			&& (wasInitialized != state.Initialized || previousOriginX != alignedOriginX || previousWidth != state.Width || previousHeight != state.Height);
		if (UsesRemoteWindowState && wasInitialized && _window != null && shouldRefreshClientMap)
		{
			ModContent.GetInstance<InfiniteWorldPlayerMapSystem>().CaptureCurrentWindow(_window);
		}

		_initialized = state.Initialized;
		_window = CreateActiveWindow(alignedOriginX, state.Width, state.Height);
		_lastSyncedOriginX = alignedOriginX;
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
			if (shouldShiftClientEntities)
			{
				ShiftEntities((previousOriginX - alignedOriginX) * 16f);
			}

			if (shouldRefreshClientMap)
			{
				if (_initialized)
				{
					ModContent.GetInstance<InfiniteWorldPlayerMapSystem>().RestoreCurrentWindow(_window);
				}

				RequestMapRedraw();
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

	private void SyncWindowStateIfNeeded(bool force)
	{
		if (Main.netMode != NetmodeID.Server || !TryGetWindowState(out InfiniteWorldWindowSyncState state))
		{
			return;
		}

		_windowSyncTimer++;
		bool boundaryChanged = state.LeftEdgeGenerated != _lastSyncedLeftEdgeGenerated || state.RightEdgeGenerated != _lastSyncedRightEdgeGenerated;
		if (!force && state.OriginX == _lastSyncedOriginX && !boundaryChanged && _windowSyncTimer < WindowSyncIntervalTicks)
		{
			return;
		}

		bool resyncSections = force || state.OriginX != _lastSyncedOriginX;
		_windowSyncTimer = 0;
		_lastSyncedOriginX = state.OriginX;
		_lastSyncedLeftEdgeGenerated = state.LeftEdgeGenerated;
		_lastSyncedRightEdgeGenerated = state.RightEdgeGenerated;
		InfiniteWorldNet.SendWindowState(state);
		if (resyncSections)
		{
			SyncPlayerSectionsAfterWindowChange();
		}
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
			_lastSyncedOriginX = _window?.OriginX ?? 0L;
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
		if (_macroWorldgenHost == null)
		{
			int seed = Main.ActiveWorldFileData?.Seed ?? Main.worldID;
			_macroWorldgenHost = new MacroWorldgenHost(WorldGen.VanillaGenPasses.Values.ToArray(), seed);
			_macroWorldgenGenerator = new MacroWorldgenGenerator(_macroWorldgenHost);
		}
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
		// In deterministic generation mode, use the local X coordinate directly
		// since there is no segment mapping.
		int localX = (int)((Main.screenPosition.X + Main.screenWidth / 2f) / 16f);
		return Math.Clamp(localX, 0, Main.maxTilesX - 1);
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

	private void TryRecenterAroundPlayers()
	{
		if (_window == null || Main.gameMenu)
		{
			return;
		}

		for (int i = 0; i < Main.maxPlayers; i++)
		{
			if (TryRecenterAroundPlayer(Main.player[i]))
			{
				return;
			}
		}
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
		return TryRecenterInDirection(GetRecenterDirection(playerTileX, playerTileX));
	}

	private bool TryRecenterAroundScreen()
	{
		if (_window == null || Main.gameMenu || UsesRemoteWindowState)
		{
			return false;
		}

		int screenLeftTile = (int)(Main.screenPosition.X / 16f);
		int screenRightTile = (int)((Main.screenPosition.X + Main.screenWidth) / 16f);
		return TryRecenterInDirection(GetRecenterDirection(screenLeftTile, screenRightTile));
	}

	private int GetRecenterDirection(int leftTile, int rightTile)
	{
		if (leftTile < _config.RecenterThresholdTiles)
		{
			return -1;
		}

		return rightTile > _window!.Width - _config.RecenterThresholdTiles ? 1 : 0;
	}

	private bool TryRecenterInDirection(int direction)
	{
		if (direction == 0 || !TryEnsureRecenterTargetWindowReady(direction, generateMissing: true))
		{
			return false;
		}

		Recenter(direction);
		return true;
	}

	private void Recenter(int direction)
	{
		if (_window == null || UsesRemoteWindowState)
		{
			return;
		}

		PlayerAnchor[] playerAnchors = CapturePlayerAnchors();
		int shiftTiles = GetRecenterShiftTiles();
		long oldOriginX = _window.OriginX;
		long newOriginX = oldOriginX + direction * (long)shiftTiles;
		(List<ChunkCoord> overlapChunks, List<ChunkCoord> leavingChunks, List<ChunkCoord> enteringChunks) = BuildChunkAlignedWindowMovePlan(oldOriginX, newOriginX);
		ExecuteChunkAlignedWindowMove(
			oldOriginX,
			newOriginX,
			overlapChunks,
			leavingChunks,
			enteringChunks,
			syncWindowState: true,
			playerAnchors);
	}

	private bool MoveWindowToContain(long globalTileX)
	{
		if (UsesRemoteWindowState)
		{
			return _window?.ContainsGlobal(globalTileX, 0) == true;
		}

		if (_window == null)
		{
			return false;
		}

		if (_window.ContainsGlobal(globalTileX, 0))
		{
			return true;
		}

		long desiredOriginX = globalTileX - _window.Width / 2L;
		long newOriginX = AlignWindowOriginToChunk(desiredOriginX);
		MoveWindowChunkAligned(newOriginX, syncWindowState: false);
		return _window.ContainsGlobal(globalTileX, 0);
	}

	private void MoveWindowChunkAligned(long newOriginX, bool syncWindowState)
	{
		if (_window == null || UsesRemoteWindowState)
		{
			return;
		}

		long oldOriginX = _window.OriginX;
		if (oldOriginX == newOriginX)
		{
			return;
		}

		PlayerAnchor[] playerAnchors = CapturePlayerAnchors();
		(List<ChunkCoord> overlapChunks, List<ChunkCoord> leavingChunks, List<ChunkCoord> enteringChunks) = BuildChunkAlignedWindowMovePlan(oldOriginX, newOriginX);
		ExecuteChunkAlignedWindowMove(oldOriginX, newOriginX, overlapChunks, leavingChunks, enteringChunks, syncWindowState, playerAnchors);
	}

	private (List<ChunkCoord> OverlapChunks, List<ChunkCoord> LeavingChunks, List<ChunkCoord> EnteringChunks) BuildChunkAlignedWindowMovePlan(long oldOriginX, long newOriginX)
	{
		List<ChunkCoord> oldChunks = new(EnumerateWindowChunks(oldOriginX, _window!.Width, _window.Height));
		List<ChunkCoord> newChunks = new(EnumerateWindowChunks(newOriginX, _window.Width, _window.Height));
		HashSet<ChunkCoord> newChunkSet = new(newChunks);
		List<ChunkCoord> overlapChunks = new();
		List<ChunkCoord> leavingChunks = new();
		foreach (ChunkCoord coord in oldChunks)
		{
			if (newChunkSet.Contains(coord))
			{
				overlapChunks.Add(coord);
			}
			else
			{
				leavingChunks.Add(coord);
			}
		}

		HashSet<ChunkCoord> oldChunkSet = new(oldChunks);
		List<ChunkCoord> enteringChunks = new();
		foreach (ChunkCoord coord in newChunks)
		{
			if (!oldChunkSet.Contains(coord))
			{
				enteringChunks.Add(coord);
			}
		}

		return (overlapChunks, leavingChunks, enteringChunks);
	}

	private int ExecuteChunkAlignedWindowMove(
		long oldOriginX,
		long newOriginX,
		IReadOnlyCollection<ChunkCoord> overlapChunks,
		IReadOnlyCollection<ChunkCoord> leavingChunks,
		IReadOnlyCollection<ChunkCoord> enteringChunks,
		bool syncWindowState,
		PlayerAnchor[] playerAnchors)
	{
		HashSet<NpcPersistenceKey> carriedNpcs = VanillaPersistenceAdapter.CaptureActiveNpcKeys(_window!);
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

		bool generatedEnteringChunks = missingEnteringChunks.Count > 0;
		if (generatedEnteringChunks)
		{
			if (!EnsureMacroChunksGenerated(missingEnteringChunks))
			{
				return 0;
			}

			foreach (ChunkCoord coord in missingEnteringChunks)
			{
				ChunkData? chunk = LoadStoredChunk(coord);
				if (chunk == null)
				{
					return 0;
				}

				enteringChunkData[coord] = (chunk, LoadedFromStore: true);
			}
		}

		ModContent.GetInstance<InfiniteWorldPlayerMapSystem>().CaptureCurrentWindow(_window!);
		FlushWindowChunks(leavingChunks, oldOriginX);

		Dictionary<ChunkCoord, ChunkData> overlapChunkData = CaptureOrLoadOverlapChunks(overlapChunks, oldOriginX);

		_window!.MoveOrigin(newOriginX);

		int localShiftX = checked((int)(oldOriginX - newOriginX));
		ShiftEntities(localShiftX * 16f);

		ShiftLocalTiles(localShiftX);

		RestoreWindowMoveChunks(overlapChunkData, enteringChunks, enteringChunkData, carriedNpcs, generatedEnteringChunks);
		ModContent.GetInstance<InfiniteWorldPlayerMapSystem>().RestoreCurrentWindow(_window!);

		InfiniteWorldTownNpcHomeSystem.RefreshProjectedHomes();
		RestorePlayerAnchors(playerAnchors);
		if (syncWindowState)
		{
			SyncWindowStateIfNeeded(force: true);
		}

		return overlapChunkData.Count;
	}

	private long AlignWindowOriginToChunk(long originX)
	{
		return ChunkGeometry.FloorDiv(originX, _geometry.Width) * _geometry.Width;
	}

	private ActiveWindow CreateActiveWindow(long originX, int width, int height)
	{
		return new ActiveWindow(originX, width, height, _geometry.Width);
	}

	private static void SyncPlayerSectionsAfterWindowChange()
	{
		if (Main.netMode != NetmodeID.Server)
		{
			return;
		}

		Netplay.ResetSections();
		for (int i = 0; i < Main.maxPlayers; i++)
		{
			Player player = Main.player[i];
			RemoteClient client = Netplay.Clients[i];
			if (player == null || !player.active || client == null || !client.IsConnected())
			{
				continue;
			}

			RemoteClient.CheckSection(i, player.position, fluff: 2);
			NetMessage.SendData(MessageID.PlayerControls, remoteClient: -1, ignoreClient: -1, number: i);
		}

		for (int i = 0; i < Main.maxNPCs; i++)
		{
			NPC npc = Main.npc[i];
			if (npc == null || !npc.active)
			{
				continue;
			}

			NetMessage.SendData(MessageID.SyncNPC, remoteClient: -1, ignoreClient: -1, number: i);
		}
	}

	private void FlushActiveWindow()
	{
		if (_window == null || _store == null)
		{
			return;
		}

		ModContent.GetInstance<InfiniteWorldPlayerMapSystem>().CaptureCurrentWindow(_window);
		MarkActiveNpcAreasDirty();
		List<ChunkCoord> activeChunks = new(EnumerateActiveChunks());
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
		if (_window == null || _store == null || _macroWorldgenGenerator == null)
		{
			return;
		}

		List<ChunkCoord> activeChunks = new(EnumerateActiveChunks());
		List<ChunkCoord> missingActiveChunks = activeChunks.Where(coord => !IsChunkGenerated(coord)).ToList();
		bool generatedActiveChunks = missingActiveChunks.Count > 0;
		if (generatedActiveChunks && !EnsureMacroChunksGenerated(missingActiveChunks))
		{
			return;
		}

		HashSet<ChunkCoord> chunksToCapture = new();
		Dictionary<ChunkCoord, ChunkData> chunksToSave = new();
		foreach (ChunkCoord coord in activeChunks)
		{
			ChunkData? storedChunk = LoadStoredChunk(coord);
			if (storedChunk == null)
			{
				return;
			}

			ChunkData chunk = storedChunk;
			ApplyChunk(chunk, carriedNpcs);
			if (chunk.Dirty)
			{
				if (_dirtyChunks.IsDirty(coord))
				{
					chunksToCapture.Add(coord);
				}
				else
				{
					chunksToSave[coord] = chunk;
				}
			}
			else
			{
				_dirtyChunks.MarkClean(chunk.Coord);
			}
		}

		if (activeChunks.Count > 0)
		{
			// Mirror the vanilla section pipeline: after tiles are loaded into the local map,
			// mark the local sections as loaded and frame them as sections rather than ad hoc chunks.
			Main.sectionManager.SetTilesLoaded(0, 0, Main.maxTilesX - 1, Main.maxTilesY - 1);
			bool skippedFullSectionFrame = !generatedActiveChunks;
			if (!skippedFullSectionFrame)
			{
				WorldGen.SectionTileFrame(0, 0, Netplay.GetSectionX(Main.maxTilesX - 1), Netplay.GetSectionY(Main.maxTilesY - 1));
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
		RequestMapRedraw();
	}

	private Dictionary<ChunkCoord, ChunkData> CaptureOrLoadOverlapChunks(IReadOnlyCollection<ChunkCoord> overlapChunks, long windowOriginX)
	{
		Dictionary<ChunkCoord, ChunkData> overlapChunkData = new(overlapChunks.Count);
		foreach (ChunkCoord coord in overlapChunks)
		{
			bool captureLiveChunk = _dirtyChunks.IsDirty(coord) || _store?.Exists(coord) != true;
			ChunkData? chunk = captureLiveChunk
				? CaptureChunk(coord, windowOriginX, captureRange: null)
				: LoadStoredChunk(coord);
			if (chunk != null)
			{
				overlapChunkData[coord] = chunk;
			}
		}

		return overlapChunkData;
	}

	private void FlushWindowChunks(IReadOnlyCollection<ChunkCoord> coords, long windowOriginX)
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

			SaveChunk(CaptureChunk(coord, windowOriginX, captureRange: null));
		}
	}

	private void RestoreWindowMoveChunks(
		IReadOnlyDictionary<ChunkCoord, ChunkData> overlapChunkData,
		IReadOnlyCollection<ChunkCoord> enteringChunks,
		IReadOnlyDictionary<ChunkCoord, (ChunkData Chunk, bool LoadedFromStore)> enteringChunkData,
		IReadOnlySet<NpcPersistenceKey>? carriedNpcs,
		bool generatedEnteringChunks)
	{
		if (_window == null)
		{
			return;
		}

		bool generatedAnyEnteringChunk = generatedEnteringChunks;
		HashSet<ChunkCoord> chunksToCapture = new();
		Dictionary<ChunkCoord, ChunkData> chunksToSave = new();
		foreach (ChunkCoord coord in enteringChunks)
		{
			(ChunkData chunk, bool loadedFromStore) = enteringChunkData[coord];
			ApplyChunk(chunk, carriedNpcs);
			if (chunk.Dirty)
			{
				if (!loadedFromStore || _dirtyChunks.IsDirty(coord))
				{
					chunksToCapture.Add(coord);
				}
				else
				{
					chunksToSave[coord] = chunk;
				}
			}
			else
			{
				_dirtyChunks.MarkClean(chunk.Coord);
			}
		}

		foreach (ChunkData overlapChunk in overlapChunkData.Values)
		{
			ApplyChunk(overlapChunk, carriedNpcs, applyTiles: false);
		}

		if (overlapChunkData.Count > 0 || enteringChunks.Count > 0)
		{
			Main.sectionManager.SetTilesLoaded(0, 0, Main.maxTilesX - 1, Main.maxTilesY - 1);
			if (generatedAnyEnteringChunk)
			{
				FrameChunkRange(enteringChunks);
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
		RequestMapRedraw();
	}

	private void ShiftLocalTiles(int localShiftX)
	{
		if (_window == null || localShiftX == 0)
		{
			return;
		}

		int width = _window.Width;
		int height = _window.Height;
		if (Math.Abs(localShiftX) >= width)
		{
			for (int x = 0; x < width; x++)
			{
				for (int y = 0; y < height; y++)
				{
					Main.tile[x, y].ClearEverything();
				}
			}

			return;
		}

		if (localShiftX < 0)
		{
			int offset = -localShiftX;
			for (int x = 0; x < width - offset; x++)
			{
				for (int y = 0; y < height; y++)
				{
					Main.tile[x, y].CopyFrom(Main.tile[x + offset, y]);
				}
			}

			for (int x = width - offset; x < width; x++)
			{
				for (int y = 0; y < height; y++)
				{
					Main.tile[x, y].ClearEverything();
				}
			}

			return;
		}

		for (int x = width - 1; x >= localShiftX; x--)
		{
			for (int y = 0; y < height; y++)
			{
				Main.tile[x, y].CopyFrom(Main.tile[x - localShiftX, y]);
			}
		}

		for (int x = 0; x < localShiftX; x++)
		{
			for (int y = 0; y < height; y++)
			{
				Main.tile[x, y].ClearEverything();
			}
		}
	}

	private static void RequestMapRedraw()
	{
		if (Main.dedServ || !Main.mapEnabled || Main.Map == null)
		{
			return;
		}

		// Main.DrawToMap() consumes MapHelper's incremental update queue without bounds checks.
		// When the active window recenters, queued local coordinates from the old window can
		// survive into the next draw unless we flush them before forcing a full redraw.
		MapHelper.numUpdateTile = 0;
		Main.clearMap = true;
		Main.refreshMap = Main.sectionManager != null;
		Main.updateMap = true;
	}

	private IEnumerable<ChunkCoord> EnumerateActiveChunks()
	{
		if (_window == null)
		{
			yield break;
		}

		foreach (ChunkCoord coord in EnumerateWindowChunks(_window.OriginX, _window.Width, _window.Height))
		{
			yield return coord;
		}
	}

	private IEnumerable<ChunkCoord> EnumerateWindowChunks(long originX, int width, int height)
	{
		ChunkCoord topLeft = _geometry.GetChunkCoord(originX, 0);
		ChunkCoord bottomRight = _geometry.GetChunkCoord(originX + width - 1L, height - 1);
		for (long x = topLeft.X; x <= bottomRight.X; x++)
		{
			for (int y = topLeft.Y; y <= bottomRight.Y; y++)
			{
				yield return new ChunkCoord(x, y);
			}
		}
	}

	private ChunkData CaptureChunk(ChunkCoord coord)
	{
		return CaptureChunk(coord, _window!.OriginX, null);
	}

	private ChunkData CaptureChunk(ChunkCoord coord, long windowOriginX, GlobalRange? captureRange)
	{
		ChunkData chunk = LoadStoredChunk(coord)?.CloneClean() ?? new ChunkData(coord, _geometry.Width, _geometry.Height)
		{
			Generated = true
		};
		chunk.Generated = true;

		for (int x = 0; x < _geometry.Width; x++)
		{
			long globalX = _geometry.GetChunkStartX(coord) + x;
			if (captureRange.HasValue && !captureRange.Value.Contains(globalX))
			{
				continue;
			}

			long localXLong = globalX - windowOriginX;
			if (localXLong < 0 || localXLong >= _window!.Width)
			{
				continue;
			}

			int localX = checked((int)localXLong);
			for (int y = 0; y < _geometry.Height; y++)
			{
				int localY = _geometry.GetChunkStartY(coord) + y;
				if (localY < 0 || localY >= _window.Height)
				{
					continue;
				}

				chunk.SetTileWithoutDirty(x, y, TileSnapshotAdapter.Capture(Main.tile[localX, localY]));
			}
		}

		chunk.Dirty = true;
		ActiveWindow captureWindow = captureRange.HasValue ? CreateActiveWindow(windowOriginX, _window!.Width, _window.Height) : _window!;
		VanillaPersistenceAdapter.Capture(chunk, _geometry, captureWindow);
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

		ChunkCoord topLeft = _geometry.GetChunkCoord(_window.ToGlobalX(leftTile), topTile);
		ChunkCoord bottomRight = _geometry.GetChunkCoord(_window.ToGlobalX(rightTile), bottomTile);
		for (long x = topLeft.X; x <= bottomRight.X; x++)
		{
			for (int y = topLeft.Y; y <= bottomRight.Y; y++)
			{
				_dirtyChunks.MarkDirty(new ChunkCoord(x, y));
			}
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

	private void SaveChunk(ChunkData chunk)
	{
		_store!.Save(chunk);
		if (chunk.Generated && _generatedChunks.Add(chunk.Coord))
		{
			InvalidateBoundaryCoverage();
		}

		_dirtyChunks.MarkClean(chunk.Coord);
	}

	private void InvalidateBoundaryCoverage()
	{
		_boundaryCoverageCached = false;
	}

	private void ApplyChunk(ChunkData chunk, IReadOnlySet<NpcPersistenceKey>? carriedNpcs = null, bool applyTiles = true)
	{
		VanillaPersistenceAdapter.ClearLocalRange(chunk, _geometry, _window!, carriedNpcs);
		if (applyTiles)
		{
			int localStartX = _window.ToLocalX(_geometry.GetChunkStartX(chunk.Coord));
			int localStartY = _geometry.GetChunkStartY(chunk.Coord);
			bool fullyInsideWindow =
				localStartX >= 0 &&
				localStartY >= 0 &&
				localStartX + chunk.Width <= _window.Width &&
				localStartY + chunk.Height <= _window.Height;

			if (fullyInsideWindow)
			{
				for (int x = 0; x < chunk.Width; x++)
				{
					int localX = localStartX + x;
					for (int y = 0; y < chunk.Height; y++)
					{
						TileSnapshotAdapter.Apply(Main.tile[localX, localStartY + y], chunk[x, y]);
					}
				}
			}
			else
			{
				for (int x = 0; x < chunk.Width; x++)
				{
					long globalX = _geometry.GetChunkStartX(chunk.Coord) + x;
					int localX = _window!.ToLocalX(globalX);
					for (int y = 0; y < chunk.Height; y++)
					{
						int localY = _geometry.GetChunkStartY(chunk.Coord) + y;
						if (!_window.ContainsLocal(localX, localY))
						{
							continue;
						}

						TileSnapshotAdapter.Apply(Main.tile[localX, localY], chunk[x, y]);
					}
				}
			}
		}

		VanillaPersistenceAdapter.Restore(chunk, _window!, carriedNpcs);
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

		WorldGen.SectionTileFrame(minSectionX, minSectionY, maxSectionX, maxSectionY);
	}

	private static void ShiftEntities(float shiftPixels)
	{
		Vector2 offset = new(shiftPixels, 0f);
		for (int i = 0; i < Main.maxPlayers; i++)
		{
			Player player = Main.player[i];
			if (player == null || !player.active)
			{
				continue;
			}

			player.position += offset;
			player.oldPosition += offset;
		}

		foreach (NPC npc in Main.npc)
		{
			if (npc == null || !npc.active)
			{
				continue;
			}

			// Saved NPCs belong to chunk persistence and should be restored for the new window,
			// not dragged into a different global position by the window recenter shift.
			if (NPCLoader.SavesAndLoads(npc))
			{
				continue;
			}

			npc.position += offset;
			npc.oldPosition += offset;
		}

		foreach (Item item in Main.item)
		{
			if (item == null || !item.active)
			{
				continue;
			}

			item.position += offset;
		}

		foreach (Projectile projectile in Main.projectile)
		{
			if (projectile == null || !projectile.active)
			{
				continue;
			}

			projectile.position += offset;
			projectile.oldPosition += offset;
		}

		Main.screenPosition += offset;
	}

	private readonly record struct PlayerAnchor(int WhoAmI, float LocalY, float OldLocalY);

	private static PlayerAnchor[] CapturePlayerAnchors()
	{
		List<PlayerAnchor> anchors = new();
		for (int i = 0; i < Main.maxPlayers; i++)
		{
			Player player = Main.player[i];
			if (player == null || !player.active)
			{
				continue;
			}

			anchors.Add(new PlayerAnchor(i, player.position.Y, player.oldPosition.Y));
		}

		return anchors.ToArray();
	}

	private static void RestorePlayerAnchors(PlayerAnchor[] anchors)
	{
		foreach (PlayerAnchor anchor in anchors)
		{
			Player player = Main.player[anchor.WhoAmI];
			if (player == null || !player.active)
			{
				continue;
			}

			player.position = new Vector2(player.position.X, anchor.LocalY);
			player.oldPosition = new Vector2(player.oldPosition.X, anchor.OldLocalY);
			player.fallStart = (int)(player.position.Y / 16f);
			player.fallStart2 = player.fallStart;
		}
	}

}
