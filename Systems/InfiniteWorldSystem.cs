using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Terraria;
using Terraria.Chat;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.GameContent.Tile_Entities;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ObjectData;
using Terraria.WorldBuilding;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.Config;
using TerrariaInfiniteWorld.Core.Persistence;
using TerrariaInfiniteWorld.Core.Segments;
using TerrariaInfiniteWorld.Core.World;
using TerrariaInfiniteWorld.Core.WorldFeatures;
using TerrariaInfiniteWorld.Core.Worldgen;

namespace TerrariaInfiniteWorld.Systems;

/// <summary>
/// 无限世界核心系统。管理滑动窗口、chunk 生成/加载/卸载/持久化、
/// 世界特征扫描、自动保存、边界控制和多人同步等全部逻辑。
/// </summary>
// TODO: 此类承担了过多职责（2500+ 行），可拆分为多个子系统（生成、持久化、同步等）
public sealed class InfiniteWorldSystem : ModSystem
{
	private const int DataVersion = 2;
	/// <summary>窗口状态同步间隔（tick）。</summary>
	private const int WindowSyncIntervalTicks = 300;
	private const int LiquidCrossViewEdgePadding = 8;
	private const int ScreenTileAccessPadding = 2;
	private const long UnassignedNpcSpawnLimitView = long.MinValue;
	private static long[] _npcSpawnLimitViewOrigins = Array.Empty<long>();
	private static bool UsesRemoteWindowState => Main.netMode == NetmodeID.MultiplayerClient;
	private readonly ChunkGeometry _geometry = new();
	private readonly InfiniteWorldConfig _config = new();
	private readonly DynamicWorldBoundaryController _boundaries;
	private readonly DirtyChunkTracker _dirtyChunks = new();
	private readonly InfiniteWorldPylonRegistry _pylonRegistry = new();
	private VanillaSegmentSettings? _segmentSettings;
	private ActiveWindow? _window;
	private FileChunkStore? _store;
	private FileChunkStore? _templateStore;
	private IChunkGenerator? _generator;
	private GlobalWorldFeatureSet? _globalWorldFeatures;
	private IVanillaSegmentEvilProvider? _evilProvider;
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

	[ThreadStatic]
	private static int _modTileCheckDepth;

	private delegate void GrowCactusOrig(int i, int j);
	private delegate void GrowCactusHook(GrowCactusOrig orig, int i, int j);
	private delegate void CheckModTileOrig(int i, int j, int type);
	private delegate void CheckModTileHook(CheckModTileOrig orig, int i, int j, int type);
	private delegate void TeleportationPotionOrig(Player self);
	private delegate void TeleportationPotionHook(TeleportationPotionOrig orig, Player self);
	private delegate void ShellphoneSpawnOrig(Player self);
	private delegate void ShellphoneSpawnHook(ShellphoneSpawnOrig orig, Player self);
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

		MethodInfo shellphoneSpawn = typeof(Player).GetMethod(nameof(Player.Shellphone_Spawn), BindingFlags.Public | BindingFlags.Instance);
		if (shellphoneSpawn == null)
		{
			Mod.Logger.Warn("Could not hook Player.Shellphone_Spawn; infinite-world Shellphone spawn correction is disabled.");
		}
		else
		{
			MonoModHooks.Add(shellphoneSpawn, new ShellphoneSpawnHook(ShellphoneSpawnDetour));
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
		_templateStore = null;
		_generator = null;
		ResetNpcSpawnLimitViews();
		_globalWorldFeatures = null;
		_evilProvider = null;
		_segmentSettings = null;
		_dirtyChunks.Clear();
		_generatedChunks.Clear();
		_pylonRegistry.Clear();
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
		_boundaries.RestoreFinite();
	}

	public override void OnWorldLoad()
	{
		EnsureRuntime();
	}

	public override void PostWorldLoad()
	{
		if (Main.netMode != NetmodeID.MultiplayerClient)
		{
			_pendingLoadedWorldChunking = true;
		}
	}

	public override void PostWorldGen()
	{
		EnsureRuntime();
		if (_initialized)
		{
			return;
		}

		EnsureGlobalWorldFeatures();
		_initialized = true;
		FlushActiveWindow();
		RefreshDynamicBoundaryCoverage();
		_lastSyncedOriginX = _window?.OriginX ?? 0L;
	}

	public override void LoadWorldData(TagCompound tag)
	{
		_initialized = tag.GetBool("initialized");
		long originX = tag.ContainsKey("originX") ? tag.GetLong("originX") : 0L;
		_window = new ActiveWindow(originX, Main.maxTilesX, Main.maxTilesY);
		_globalWorldFeatures = GlobalWorldFeaturePersistence.Load(tag);
		_pylonRegistry.Load(tag);
		_lastSyncedOriginX = originX;
		EnsureRuntime();
	}

	public override void SaveWorldData(TagCompound tag)
	{
		if (UsesRemoteWindowState)
		{
			return;
		}

		CompletePendingLoadedWorldChunking();
		EnsureRuntime();
		EnsureGlobalWorldFeatures();
		FlushActiveWindow();
		RefreshDynamicBoundaryCoverage();
		tag["version"] = DataVersion;
		tag["initialized"] = _initialized;
		tag["originX"] = _window?.OriginX ?? 0L;
		GlobalWorldFeaturePersistence.Save(tag, _globalWorldFeatures!);
		_pylonRegistry.Save(tag);
	}

	public override void NetSend(BinaryWriter writer)
	{
		EnsureRuntime();
		if (!UsesRemoteWindowState)
		{
			RefreshDynamicBoundaryCoverage();
		}

		writer.Write(_initialized);
		writer.Write(_window?.OriginX ?? 0L);
		writer.Write(_window?.Width ?? Main.maxTilesX);
		writer.Write(_window?.Height ?? Main.maxTilesY);
		writer.Write(_leftEdgeGenerated);
		writer.Write(_rightEdgeGenerated);
	}

	public override void NetReceive(BinaryReader reader)
	{
		ReceiveWindowState(new InfiniteWorldWindowSyncState(reader.ReadBoolean(), reader.ReadInt64(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadBoolean(), reader.ReadBoolean()));
	}

	public override void PreSaveAndQuit()
	{
		if (UsesRemoteWindowState)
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
		UpdateDynamicWorldBounds();
	}

	public override void ModifyScreenPosition()
	{
		UpdateDynamicWorldBounds();
		ClampScreenPositionToActiveWindow();
	}

	public override void PreUpdateWorld()
	{
		_boundaries.RestoreFinite();
		CompletePendingLoadedWorldChunking();
		VanillaPersistenceAdapter.RemoveUnsafeLiquidUpdates();
	}

	public override void PostUpdateWorld()
	{
		if (Main.netMode == NetmodeID.MultiplayerClient)
		{
			return;
		}

		EnsureRuntime();
		EnsureDungeonOldManUsesFeatureAnchor();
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
		if (!_initialized || _window == null || !player.active || player.dead)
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

	public bool TryShellphoneSpawnAtWorldSpawn(Player player)
	{
		if (!CanOverridePlayerTeleport(player))
		{
			return false;
		}

		if (UsesRemoteWindowState)
		{
			return true;
		}

		long globalSpawnX = Main.spawnTileX;
		if (!MoveWindowToLoadedTeleportView(globalSpawnX))
		{
			return false;
		}

		int localSpawnX = _window!.ToLocalX(globalSpawnX);
		int floorY = FindWorldSpawnFloorY(localSpawnX, Main.spawnTileY);
		if (Main.netMode != NetmodeID.MultiplayerClient && !IsWorldSpawnAreaClear(localSpawnX, floorY))
		{
			ForceClearSpawnArea(localSpawnX, floorY);
		}

		Vector2 target = new(localSpawnX * 16f + 8f - player.width / 2f, floorY * 16f - player.height);
		TeleportPlayer(player, target, TeleportationStyleID.ShellphoneSpawn, failed: false);
		return true;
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
		long newOriginX = globalTileX - _window.Width / 2L;
		PlayerAnchor[] playerAnchors = CapturePlayerAnchors();
		HashSet<NpcPersistenceKey> carriedNpcs = VanillaPersistenceAdapter.CaptureActiveNpcKeys(_window);
		FlushActiveWindow();
		_window.MoveOrigin(newOriginX);
		ShiftEntities((oldOriginX - newOriginX) * 16f);
		RestoreActiveWindow(carriedNpcs);
		RestorePlayerAnchors(playerAnchors);
		SyncWindowStateIfNeeded(force: true);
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
		if (!IsSafeCactusGrowthLocation(i, j))
		{
			return;
		}

		orig(i, j);
	}

	private static void CheckModTileDetour(CheckModTileOrig orig, int i, int j, int type)
	{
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

	private static void ShellphoneSpawnDetour(ShellphoneSpawnOrig orig, Player self)
	{
		if (!ModContent.GetInstance<InfiniteWorldSystem>().TryShellphoneSpawnAtWorldSpawn(self))
		{
			orig(self);
		}
	}

	private static void SpawnNPCDetour(SpawnNPCOrig orig)
	{
		InfiniteWorldSystem system = ModContent.GetInstance<InfiniteWorldSystem>();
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
		if (system?._window == null || system._globalWorldFeatures == null)
		{
			orig(i, j);
			return;
		}

		BiomeSpreadLimiter limiter = new(system._window, system._globalWorldFeatures);
		if (limiter.IsSpreadAllowed(i))
		{
			orig(i, j);
		}
	}

	private static void LiquidUpdateDetour(LiquidUpdateOrig orig, Liquid self)
	{
		InfiniteWorldSystem? system = ModContent.GetInstance<InfiniteWorldSystem>();
		if (system?._window == null)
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
		if (system == null || system._window == null)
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
		if (_window == null || Main.gameMenu || Main.netMode == NetmodeID.MultiplayerClient)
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
		originX = _window?.OriginX ?? 0L;
		return _window != null;
	}

	internal List<StoredPylonEntry> GetPylonEntries()
	{
		if (_window != null)
		{
			Main.PylonSystem.RequestImmediateUpdate();
			_pylonRegistry.UpdateFromActiveWindow(_window, info => IsDestinationPylonValid(info, Main.LocalPlayer));
		}

		List<StoredPylonEntry> all = _pylonRegistry.GetSortedEntries();
		if (_window == null)
		{
			return all;
		}

		List<StoredPylonEntry> valid = new(all.Count);
		foreach (StoredPylonEntry entry in all)
		{
			if (!_window.ContainsGlobal(entry.GlobalX, entry.Y))
			{
				if (entry.IsTeleportDestinationValid && !NPC.AnyDanger(quickBossNPCCheck: false, ignorePillarsAndMoonlordCountdown: true))
				{
					valid.Add(entry);
				}

				continue;
			}

			if (TryFindLoadedPylon(entry, out TeleportPylonInfo found) && IsDestinationPylonValid(found, Main.LocalPlayer))
			{
				valid.Add(entry);
			}
		}

		return valid;
	}

	private bool IsDestinationPylonValid(TeleportPylonInfo info, Player player)
	{
		return IsDestinationPylonValid(info, player, out _);
	}

	private bool IsDestinationPylonValid(TeleportPylonInfo info, Player player, out string? errorKey)
	{
		errorKey = null;
		bool destinationPylonValid = true;
		if (!IsPylonNpcCountValid(info))
		{
			errorKey = "Net.CannotTeleportToPylonBecauseNotEnoughNPCs";
			destinationPylonValid = false;
		}
		else if (!IsPylonDangerValid(info))
		{
			errorKey = "Net.CannotTeleportToPylonBecauseThereIsDanger";
			destinationPylonValid = false;
		}
		else if (IsEarlyLihzahrdTemplePylon(info))
		{
			errorKey = "Net.CannotTeleportToPylonBecauseAccessingLihzahrdTempleEarly";
			destinationPylonValid = false;
		}
		else if (!IsPylonBiomeValid(info, player))
		{
			errorKey = "Net.CannotTeleportToPylonBecauseNotMeetingBiomeRequirements";
			destinationPylonValid = false;
		}

		info.ModPylon?.ValidTeleportCheck_DestinationPostCheck(info, ref destinationPylonValid, ref errorKey);
		return destinationPylonValid;
	}

	private static bool IsPylonNpcCountValid(TeleportPylonInfo info)
	{
		int necessaryNPCCount = GetNecessaryPylonNpcCount(info);
		bool? modNpc = PylonLoader.ValidTeleportCheck_PreNPCCount(info, ref necessaryNPCCount);
		if (modNpc.HasValue)
		{
			return modNpc.Value;
		}

		return info.ModPylon?.ValidTeleportCheck_NPCCount(info, necessaryNPCCount)
			?? TeleportPylonsSystem.DoesPositionHaveEnoughNPCs(necessaryNPCCount, info.PositionInTiles);
	}

	private static bool IsPylonDangerValid(TeleportPylonInfo info)
	{
		bool? modDanger = PylonLoader.ValidTeleportCheck_PreAnyDanger(info);
		if (modDanger.HasValue)
		{
			return modDanger.Value;
		}

		return info.ModPylon?.ValidTeleportCheck_AnyDanger(info)
			?? !NPC.AnyDanger(quickBossNPCCheck: false, ignorePillarsAndMoonlordCountdown: true);
	}

	private static bool IsEarlyLihzahrdTemplePylon(TeleportPylonInfo info)
	{
		return !NPC.downedPlantBoss && (double)info.PositionInTiles.Y > Main.worldSurface &&
			Framing.GetTileSafely(info.PositionInTiles.X, info.PositionInTiles.Y).WallType == WallID.LihzahrdBrickUnsafe;
	}

	private static bool IsPylonBiomeValid(TeleportPylonInfo info, Player player)
	{
		if (Main.netMode != NetmodeID.Server && Main.DroneCameraTracker != null && Main.DroneCameraTracker.IsInUse())
		{
			return false;
		}

		SceneMetrics metrics = new();
		metrics.ScanAndExportToMain(new SceneMetricsScanSettings
		{
			VisualScanArea = null,
			BiomeScanCenterPositionInWorld = info.PositionInTiles.ToWorldCoordinates(),
			ScanOreFinderData = false
		});

		bool? modBiome = PylonLoader.ValidTeleportCheck_PreBiomeRequirements(info, metrics);
		if (modBiome.HasValue)
		{
			return modBiome.Value;
		}

		return info.ModPylon?.ValidTeleportCheck_BiomeRequirements(info, metrics)
			?? IsVanillaPylonBiomeValid(info, metrics);
	}

	private static bool IsVanillaPylonBiomeValid(TeleportPylonInfo info, SceneMetrics metrics)
	{
		switch (info.TypeOfPylon)
		{
			case TeleportPylonType.SurfacePurity:
				bool surface = (double)info.PositionInTiles.Y <= Main.worldSurface;
				if (Main.remixWorld)
				{
					surface = (double)info.PositionInTiles.Y > Main.rockLayer && info.PositionInTiles.Y < Main.maxTilesY - 350;
				}

				bool edge = info.PositionInTiles.X >= Main.maxTilesX - 380 || info.PositionInTiles.X <= 380;
				if (!surface || edge)
				{
					return false;
				}

				return !metrics.EnoughTilesForJungle && !metrics.EnoughTilesForSnow && !metrics.EnoughTilesForDesert &&
					!metrics.EnoughTilesForGlowingMushroom && !metrics.EnoughTilesForHallow && !metrics.EnoughTilesForCrimson &&
					!metrics.EnoughTilesForCorruption;
			case TeleportPylonType.Jungle:
				return metrics.EnoughTilesForJungle;
			case TeleportPylonType.Snow:
				return metrics.EnoughTilesForSnow;
			case TeleportPylonType.Desert:
				return metrics.EnoughTilesForDesert;
			case TeleportPylonType.Beach:
				bool beachHeight = (double)info.PositionInTiles.Y <= Main.worldSurface && (double)info.PositionInTiles.Y > Main.worldSurface * 0.35d;
				bool beachEdge = info.PositionInTiles.X >= Main.maxTilesX - 380 || info.PositionInTiles.X <= 380;
				if (Main.remixWorld)
				{
					beachHeight |= (double)info.PositionInTiles.Y > Main.rockLayer && info.PositionInTiles.Y < Main.maxTilesY - 350;
					beachEdge |= (double)info.PositionInTiles.X < (double)Main.maxTilesX * 0.43d || (double)info.PositionInTiles.X > (double)Main.maxTilesX * 0.57d;
				}

				return beachEdge && beachHeight;
			case TeleportPylonType.GlowingMushroom:
				if (Main.remixWorld && info.PositionInTiles.Y >= Main.maxTilesY - 200)
				{
					return false;
				}

				return metrics.EnoughTilesForGlowingMushroom;
			case TeleportPylonType.Hallow:
				return metrics.EnoughTilesForHallow;
			case TeleportPylonType.Underground:
				return (double)info.PositionInTiles.Y >= Main.worldSurface;
			case TeleportPylonType.Victory:
			default:
				return true;
		}
	}

	private static int GetNecessaryPylonNpcCount(TeleportPylonInfo info)
	{
		return info.TypeOfPylon == TeleportPylonType.Victory ? 0 : 2;
	}

	private bool TryFindLoadedPylon(StoredPylonEntry entry, out TeleportPylonInfo info)
	{
		info = default;
		if (_window == null || !_window.ContainsGlobal(entry.GlobalX, entry.Y))
		{
			return false;
		}

		int localX = _window.ToLocalX(entry.GlobalX);
		foreach (TeleportPylonInfo pylon in Main.PylonSystem.Pylons)
		{
			if (pylon.PositionInTiles.X == localX && pylon.PositionInTiles.Y == entry.Y && pylon.TypeOfPylon == entry.PylonType)
			{
				info = pylon;
				return true;
			}
		}

		return false;
	}

	internal bool TryGetPylonEntryAtLocalTile(int tileX, int tileY, out StoredPylonEntry entry)
	{
		entry = default;
		if (_window == null)
		{
			return false;
		}

		Main.PylonSystem.RequestImmediateUpdate();
		lock (TileEntity.EntityCreationLock)
		{
			foreach (TileEntity tileEntity in TileEntity.ByID.Values)
			{
				if (tileEntity is not IPylonTileEntity || !_window.ContainsLocal(tileEntity.Position.X, tileEntity.Position.Y) ||
					!DoesPylonTileContain(tileEntity.Position, tileX, tileY))
				{
					continue;
				}

				foreach (TeleportPylonInfo pylon in Main.PylonSystem.Pylons)
				{
					if (pylon.PositionInTiles != tileEntity.Position)
					{
						continue;
					}

					entry = new StoredPylonEntry(_window.ToGlobalX(pylon.PositionInTiles.X), pylon.PositionInTiles.Y, pylon.TypeOfPylon,
						IsDestinationPylonValid(pylon, Main.LocalPlayer));
					return true;
				}
			}
		}

		return false;
	}

	private static bool DoesPylonTileContain(Point16 pylonPosition, int tileX, int tileY)
	{
		TileObjectData tileData = TileObjectData.GetTileData(Framing.GetTileSafely(pylonPosition.X, pylonPosition.Y));
		int width = tileData?.Width ?? 3;
		int height = tileData?.Height ?? 4;
		return tileX >= pylonPosition.X && tileX < pylonPosition.X + width && tileY >= pylonPosition.Y && tileY < pylonPosition.Y + height;
	}

	private static bool IsNearbyPylonValid(TeleportPylonInfo info, Player player, out string? errorKey)
	{
		errorKey = null;
		if (!player.InInteractionRange(info.PositionInTiles.X, info.PositionInTiles.Y, TileReachCheckSettings.Pylons))
		{
			errorKey = "Net.CannotTeleportToPylonBecausePlayerIsNotNearAPylon";
			return false;
		}

		if (!IsPylonNpcCountValid(info))
		{
			errorKey = "Net.CannotTeleportToPylonBecauseNotEnoughNPCsAtCurrentPylon";
			return false;
		}

		if (!IsPylonBiomeValid(info, player))
		{
			errorKey = "Net.CannotTeleportToPylonBecauseNotMeetingBiomeRequirements";
			return false;
		}

		return true;
	}

	internal void RequestPylonTeleport(Player player, StoredPylonEntry source, StoredPylonEntry destination)
	{
		if (!CanOverridePlayerTeleport(player))
		{
			return;
		}

		if (Main.netMode == NetmodeID.MultiplayerClient)
		{
			InfiniteWorldNet.SendPylonTeleportRequest(player.whoAmI, source.GlobalX, source.Y, source.PylonType,
				destination.GlobalX, destination.Y, destination.PylonType);
			return;
		}

		ExecutePylonTeleport(player, source.GlobalX, source.Y, source.PylonType, destination.GlobalX, destination.Y, destination.PylonType);
	}

	internal void ExecutePylonTeleport(Player player, long sourceGlobalTileX, int sourceTileY, TeleportPylonType sourcePylonType,
		long destinationGlobalTileX, int destinationTileY, TeleportPylonType destinationPylonType)
	{
		StoredPylonEntry sourceEntry = new(sourceGlobalTileX, sourceTileY, sourcePylonType, true);
		string? errorKey = null;
		if (!TryFindLoadedPylon(sourceEntry, out TeleportPylonInfo sourceInfo) || !IsNearbyPylonValid(sourceInfo, player, out errorKey))
		{
			SendPylonFailure(player, errorKey ?? "Net.CannotTeleportToPylonBecausePlayerIsNotNearAPylon");
			return;
		}

		if (!MoveWindowToLoadedTeleportView(destinationGlobalTileX))
		{
			return;
		}

		Main.PylonSystem.RequestImmediateUpdate();

		StoredPylonEntry destinationEntry = new(destinationGlobalTileX, destinationTileY, destinationPylonType, true);
		if (!TryFindLoadedPylon(destinationEntry, out TeleportPylonInfo destinationInfo))
		{
			return;
		}

		if (!IsDestinationPylonValid(destinationInfo, player, out errorKey))
		{
			SendPylonFailure(player, errorKey ?? "Net.CannotTeleportToPylonBecauseNotMeetingBiomeRequirements");
			return;
		}

		bool destinationPylonValid = true;
		bool anyNearbyValidPylon = true;
		sourceInfo.ModPylon?.ValidTeleportCheck_NearbyPostCheck(sourceInfo, ref destinationPylonValid, ref anyNearbyValidPylon, ref errorKey);
		PylonLoader.PostValidTeleportCheck(destinationInfo, sourceInfo, ref destinationPylonValid, ref anyNearbyValidPylon, ref errorKey);
		if (!destinationPylonValid || !anyNearbyValidPylon)
		{
			SendPylonFailure(player, errorKey ?? "Net.CannotTeleportToPylonBecausePlayerIsNotNearAPylon");
			return;
		}

		Vector2 teleportationPosition = destinationInfo.PositionInTiles.ToWorldCoordinates() - new Vector2(0f, (float)player.HeightOffsetBoost);
		destinationInfo.ModPylon?.ModifyTeleportationPosition(destinationInfo, ref teleportationPosition);
		int teleportStyle = 9;
		int pylonType = (int)destinationInfo.TypeOfPylon;
		player.Teleport(teleportationPosition, teleportStyle, pylonType);
		player.velocity = Vector2.Zero;
		if (Main.netMode == NetmodeID.Server)
		{
			RemoteClient.CheckSection(player.whoAmI, player.position);
			NetMessage.SendData(MessageID.TeleportEntity, -1, -1, null, 0, player.whoAmI, teleportationPosition.X, teleportationPosition.Y,
				teleportStyle, 0, pylonType);
		}
	}

	private static void SendPylonFailure(Player player, string errorKey)
	{
		if (Main.netMode == NetmodeID.Server)
		{
			ChatHelper.SendChatMessageToClient(NetworkText.FromKey(errorKey), new Color(255, 240, 20), player.whoAmI);
			return;
		}

		if (player.whoAmI == Main.myPlayer)
		{
			Main.NewText(Language.GetTextValue(errorKey), 255, 240, 20);
		}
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

	private void ClampScreenPositionToActiveWindow()
	{
		if (!_initialized || _window == null || Main.gameMenu || Main.dedServ)
		{
			return;
		}

		int tileWidth = Math.Min(_window.Width, Main.tile.Width);
		int tileHeight = Math.Min(_window.Height, Main.tile.Height);
		Main.screenPosition.X = ClampScreenAxis(Main.screenPosition.X, tileWidth, Main.screenWidth);
		Main.screenPosition.Y = ClampScreenAxis(Main.screenPosition.Y, tileHeight, Main.screenHeight);
	}

	private static float ClampScreenAxis(float position, int tileCount, int screenSize)
	{
		float worldSize = tileCount * 16f;
		float maximum = Math.Max(0f, worldSize - screenSize);
		float padding = ScreenTileAccessPadding * 16f;
		float minimum = Math.Min(padding, maximum);
		maximum = Math.Max(minimum, maximum - padding);
		return Math.Clamp(position, minimum, maximum);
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

		long originX = GetRecenterTargetOriginX(direction);
		List<ChunkCoord> targetChunks = new(EnumerateWindowChunks(originX, _window.Width, _window.Height));
		bool prepared = false;
		foreach (ChunkCoord coord in targetChunks)
		{
			if (IsChunkGenerated(coord))
			{
				continue;
			}

			if (!generateMissing || _generator == null)
			{
				return false;
			}

			if (!prepared && _generator is IChunkGeneratorPreloader preloader)
			{
				preloader.Prepare(targetChunks, _geometry);
				prepared = true;
			}

			ChunkData chunk = _generator.Generate(coord, _geometry);
			if (!chunk.Generated)
			{
				return false;
			}

			SaveChunk(chunk);
		}

		return true;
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

		state = new InfiniteWorldWindowSyncState(_initialized, _window.OriginX, _window.Width, _window.Height, _leftEdgeGenerated, _rightEdgeGenerated);
		return true;
	}

	internal void ReceiveWindowState(InfiniteWorldWindowSyncState state)
	{
		long previousOriginX = _window?.OriginX ?? state.OriginX;
		int previousWidth = _window?.Width ?? state.Width;
		int previousHeight = _window?.Height ?? state.Height;
		bool wasInitialized = _initialized;
		bool shouldShiftClientEntities = UsesRemoteWindowState
			&& _initialized
			&& _window != null
			&& previousOriginX != state.OriginX;

		_initialized = state.Initialized;
		_window = new ActiveWindow(state.OriginX, state.Width, state.Height);
		_lastSyncedOriginX = state.OriginX;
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
				ShiftEntities((previousOriginX - state.OriginX) * 16f);
			}

			if (wasInitialized != state.Initialized || previousOriginX != state.OriginX || previousWidth != state.Width || previousHeight != state.Height)
			{
				RequestMapRedraw();
			}

			return;
		}

		if (_initialized)
		{
			RestoreActiveWindow();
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

		// PostWorldLoad runs after tModLoader has loaded tiles and mod data; seed sidecar chunks before restore so missing templates are not treated as empty generated terrain.
		if (!_initialized)
		{
			EnsureGlobalWorldFeatures();
			SeedTemplateChunksFromActiveWindow();
			_initialized = true;
			AssignUntrackedNpcSpawnLimitViews();
			FlushActiveWindow();
			RefreshDynamicBoundaryCoverage();
			_lastSyncedOriginX = _window?.OriginX ?? 0L;
			return;
		}

		EnsureGlobalWorldFeatures();
		FlushActiveWindow();
		RestoreActiveWindow();
	}

	private void EnsureRuntime()
	{
		_window ??= new ActiveWindow(0, Main.maxTilesX, Main.maxTilesY);
		_segmentSettings ??= new VanillaSegmentSettings(Main.maxTilesX, Math.Min(400, Main.maxTilesX / 8));
		_globalWorldFeatures ??= new GlobalWorldFeatureSet();
		if (Main.netMode == NetmodeID.MultiplayerClient)
		{
			return;
		}

		_store ??= new FileChunkStore(GetChunkStorePath());
		_templateStore ??= new FileChunkStore(GetTemplateChunkStorePath());
		int worldSeed = Main.ActiveWorldFileData?.Seed ?? Main.worldID;
		_evilProvider ??= CreateDefaultEvilProvider(worldSeed);
		_generator ??= new VanillaSegmentChunkGenerator(
			new OriginalWorldSegmentProvider(_templateStore, _store, _geometry, Main.maxTilesX, worldSeed),
			_evilProvider,
			new VanillaOreVariantRandomizer(worldSeed),
			_geometry,
			_segmentSettings,
			_globalWorldFeatures);
	}

	private static IVanillaSegmentEvilProvider CreateDefaultEvilProvider(int worldSeed)
	{
		bool isDualEvil = Main.drunkWorld || Main.zenithWorld;
		if (isDualEvil)
		{
			return new VanillaSegmentEvilRandomizer(worldSeed, WorldGen.crimson, VanillaSegmentEvilMode.Dual, GenVars.crimsonLeft);
		}

		return new VanillaSegmentEvilRandomizer(worldSeed, WorldGen.crimson);
	}

	public bool SetEvilProvider(IVanillaSegmentEvilProvider provider)
	{
		if (UsesRemoteWindowState)
		{
			return false;
		}

		_evilProvider = provider ?? throw new ArgumentNullException(nameof(provider));
		return true;
	}

	public IVanillaSegmentEvilProvider? GetEvilProvider()
	{
		EnsureRuntime();
		return _evilProvider;
	}

	public IReadOnlyList<GlobalWorldFeature> GetGlobalWorldFeatures()
	{
		EnsureRuntime();
		return _globalWorldFeatures!.Features;
	}

	public bool RegisterGlobalWorldFeature(GlobalWorldFeature feature)
	{
		if (UsesRemoteWindowState)
		{
			return false;
		}

		if (string.IsNullOrWhiteSpace(feature.Id))
		{
			throw new ArgumentException("Global world features must have a stable id.", nameof(feature));
		}

		EnsureRuntime();
		_globalWorldFeatures!.AddOrReplace(feature);
		return true;
	}

	public bool RemoveGlobalWorldFeature(string id)
	{
		if (UsesRemoteWindowState)
		{
			return false;
		}

		EnsureRuntime();
		return _globalWorldFeatures!.Remove(id);
	}

	private void EnsureGlobalWorldFeatures()
	{
		EnsureRuntime();
		if (Main.netMode == NetmodeID.MultiplayerClient)
		{
			return;
		}

		InfiniteWorldModConfig structureConfig = GetStructureConfig();
		bool needsVanillaFeatures = !HasVanillaGlobalWorldFeatures() || !_globalWorldFeatures!.ValidateVanillaFeatureLayout(Main.maxTilesX);
		if (needsVanillaFeatures)
		{
			int worldSeed = Main.ActiveWorldFileData?.Seed ?? Main.worldID;
			foreach (GlobalWorldFeature feature in GlobalWorldFeatureScanner.CreateVanillaInitial(worldSeed).Features)
			{
				_globalWorldFeatures.AddOrReplace(feature);
			}

			if (!_globalWorldFeatures.ValidateVanillaFeatureLayout(Main.maxTilesX))
			{
				Mod.Logger.Warn("Vanilla global world feature layout could not be validated.");
			}
		}

		if (structureConfig.AutoDetectModWorldgenStructures)
		{
			bool hasCurrentScan = _globalWorldFeatures.TryFind(GlobalWorldFeatureScanner.AutoModStructureScanMarkerId, out GlobalWorldFeature scanMarker) &&
				GlobalWorldFeatureScanner.IsCurrentAutomaticModStructureScan(scanMarker, structureConfig);
			if (!hasCurrentScan)
			{
				_globalWorldFeatures.RemoveWhere(GlobalWorldFeatureScanner.IsAutomaticModStructureFeature);
				foreach (GlobalWorldFeature feature in GlobalWorldFeatureScanner.CreateAutomaticModStructures(structureConfig))
				{
					_globalWorldFeatures.AddOrReplace(feature);
				}
			}
		}
		else
		{
			_globalWorldFeatures.RemoveWhere(GlobalWorldFeatureScanner.IsAutomaticModStructureFeature);
		}

		_globalWorldFeatures.RemoveWhere(GlobalWorldFeatureScanner.IsManualCalibratedFeature);
		foreach (GlobalWorldFeature feature in GlobalWorldFeatureScanner.CreateManualCalibrations(structureConfig))
		{
			_globalWorldFeatures.AddOrReplace(feature);
		}
	}

	private static InfiniteWorldModConfig GetStructureConfig()
	{
		return ModContent.GetInstance<InfiniteWorldModConfig>();
	}

	public bool TryChooseSurfaceBackgroundStyle(int currentStyle, out int style)
	{
		style = currentStyle;
		if (!CanChooseWindowBackground() || currentStyle > SurfaceBackgroundID.Empty)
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
		if (!CanChooseWindowBackground() || currentStyle >= UndergroundBackgroundStylesLoader.VanillaUndergroundBackgroundStylesCount)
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
		return _window != null && _segmentSettings != null && !Main.dedServ && !Main.gameMenu;
	}

	private int GetScreenCenterBackgroundSourceX()
	{
		long globalX = _window!.OriginX + (long)((Main.screenPosition.X + Main.screenWidth / 2f) / 16f);
		if (_globalWorldFeatures?.TryMapFeatureColumn(globalX, _segmentSettings!.WorldWidth, _segmentSettings.OverlapWidth, _segmentSettings.CoreWidth, out int featureSourceX) == true)
		{
			return Math.Clamp(featureSourceX, 0, Main.maxTilesX - 1);
		}

		VanillaSegmentColumn source = new VanillaSegmentLayout(_segmentSettings!).MapGlobalX(globalX);
		return Math.Clamp(source.SourceX, 0, Main.maxTilesX - 1);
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

	private void EnsureDungeonOldManUsesFeatureAnchor()
	{
		if (_window == null || _globalWorldFeatures == null || Main.gameMenu || NPC.downedBoss3 || Main.netMode == NetmodeID.MultiplayerClient)
		{
			return;
		}

		if (!_globalWorldFeatures.TryFind("terraria:dungeon:first-view", out GlobalWorldFeature dungeon) || dungeon.Status == GlobalWorldFeatureStatus.Reserved)
		{
			return;
		}

		long globalAnchorX = dungeon.AnchorX;
		if (globalAnchorX < dungeon.GlobalRange.LeftInclusive || globalAnchorX > dungeon.GlobalRange.RightInclusive)
		{
			globalAnchorX = (dungeon.GlobalRange.LeftInclusive + dungeon.GlobalRange.RightInclusive) / 2L;
		}

		if (globalAnchorX < _window.OriginX || globalAnchorX >= _window.OriginX + _window.Width)
		{
			return;
		}

		int localTileX = (int)(globalAnchorX - _window.OriginX);
		int localTileY = Math.Clamp(dungeon.AnchorY, 0, Main.maxTilesY - 1);
		for (int i = 0; i < Main.maxNPCs; i++)
		{
			NPC npc = Main.npc[i];
			if (!npc.active || npc.type != NPCID.OldMan)
			{
				continue;
			}

			npc.homeless = false;
			npc.homeTileX = localTileX;
			npc.homeTileY = localTileY;
			return;
		}

		int npcIndex = NPC.NewNPC(new EntitySource_SpawnNPC(), localTileX * 16 + 8, localTileY * 16, NPCID.OldMan);
		if (npcIndex < 0 || npcIndex >= Main.maxNPCs)
		{
			return;
		}

		NPC oldMan = Main.npc[npcIndex];
		oldMan.homeless = false;
		oldMan.homeTileX = localTileX;
		oldMan.homeTileY = localTileY;
		if (Main.netMode == NetmodeID.Server)
		{
			NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, npcIndex);
		}
	}

	private bool HasVanillaGlobalWorldFeatures()
	{
		return _globalWorldFeatures!.Contains("terraria:ocean:left") &&
			_globalWorldFeatures.Contains("terraria:ocean:right") &&
			_globalWorldFeatures.Contains("terraria:dungeon:first-view") &&
			_globalWorldFeatures.Contains("terraria:jungle-temple:first") &&
			_globalWorldFeatures.Contains("terraria:shimmer:first") &&
			_globalWorldFeatures.Contains("terraria:underworld:structures") &&
			HasMatchingPrimaryEvilFeature() &&
			_globalWorldFeatures.Contains("terraria:meteor:first") &&
			_globalWorldFeatures.Contains("terraria:hardmode-v:conversion");
	}

	private bool HasMatchingPrimaryEvilFeature()
	{
		string expectedVariant = WorldGen.crimson ? "crimson" : "corruption";
		foreach (GlobalWorldFeature feature in _globalWorldFeatures!.Features)
		{
			if (feature.Id != "terraria:evil:primary")
			{
				continue;
			}

			return feature.Kind == GlobalWorldFeatureKind.EvilBiome &&
				feature.Variant == expectedVariant &&
				feature.Status == GlobalWorldFeatureStatus.Generated &&
				feature.GlobalRange.Width > 0 &&
				feature.SourceRange.Width > 0 &&
				feature.GlobalRange.LeftInclusive >= 0 &&
				feature.GlobalRange.RightInclusive < Main.maxTilesX;
		}

		return false;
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
		HashSet<NpcPersistenceKey> carriedNpcs = VanillaPersistenceAdapter.CaptureActiveNpcKeys(_window);
		FlushActiveWindow();
		int shiftTiles = GetRecenterShiftTiles();
		long newOriginX = _window.OriginX + direction * (long)shiftTiles;
		_window.MoveOrigin(newOriginX);
		ShiftEntities(-direction * shiftTiles * 16f);
		RestoreActiveWindow(carriedNpcs);
		RestorePlayerAnchors(playerAnchors);
		SyncWindowStateIfNeeded(force: true);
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

		long oldOriginX = _window.OriginX;
		long newOriginX = globalTileX - _window.Width / 2L;
		PlayerAnchor[] playerAnchors = CapturePlayerAnchors();
		HashSet<NpcPersistenceKey> carriedNpcs = VanillaPersistenceAdapter.CaptureActiveNpcKeys(_window);
		FlushActiveWindow();
		_window.MoveOrigin(newOriginX);
		ShiftEntities((oldOriginX - newOriginX) * 16f);
		RestoreActiveWindow(carriedNpcs);
		RestorePlayerAnchors(playerAnchors);
		return _window.ContainsGlobal(globalTileX, 0);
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

		Main.PylonSystem.RequestImmediateUpdate();
		_pylonRegistry.UpdateFromActiveWindow(_window, info => IsDestinationPylonValid(info, Main.LocalPlayer));
		MarkActiveNpcAreasDirty();
		List<ChunkCoord> activeChunks = new(EnumerateActiveChunks());
		if (_generator is IChunkGeneratorPreloader preloader)
		{
			preloader.Prepare(activeChunks, _geometry);
		}

		foreach (ChunkCoord coord in activeChunks)
		{
			if (!_dirtyChunks.IsDirty(coord) && _store.Exists(coord))
			{
				continue;
			}

			SaveChunk(CaptureChunk(coord));
		}

		RefreshDynamicBoundaryCoverage();
	}

	private void SeedTemplateChunksFromActiveWindow()
	{
		if (_window == null || _templateStore == null)
		{
			return;
		}

		foreach (ChunkCoord coord in EnumerateActiveChunks())
		{
			if (!_templateStore.Exists(coord))
			{
				_templateStore.Save(CaptureChunk(coord));
			}
		}
	}

	private void RestoreActiveWindow(IReadOnlySet<NpcPersistenceKey>? carriedNpcs = null)
	{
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
			ChunkData chunk = storedChunk ?? _generator.Generate(coord, _geometry);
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

		foreach (ChunkCoord coord in activeChunks)
		{
			FrameChunk(coord);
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

	private static void RequestMapRedraw()
	{
		if (Main.dedServ || !Main.mapEnabled || Main.Map == null)
		{
			return;
		}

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
		ActiveWindow captureWindow = captureRange.HasValue ? new ActiveWindow(windowOriginX, _window!.Width, _window.Height) : _window!;
		VanillaPersistenceAdapter.Capture(chunk, _geometry, captureWindow);
		return chunk;
	}

	public void MarkLocalAreaDirty(int leftTile, int topTile, int rightTile, int bottomTile)
	{
		if (UsesRemoteWindowState || _window == null)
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

	private void ApplyChunk(ChunkData chunk, IReadOnlySet<NpcPersistenceKey>? carriedNpcs = null)
	{
		VanillaPersistenceAdapter.ClearLocalRange(chunk, _geometry, _window!, carriedNpcs);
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

		VanillaPersistenceAdapter.Restore(chunk, _window!, carriedNpcs);
	}

	private void FrameChunk(ChunkCoord coord)
	{
		int chunkStartY = _geometry.GetChunkStartY(coord);
		for (int x = 0; x < _geometry.Width; x++)
		{
			long globalX = _geometry.GetChunkStartX(coord) + x;
			int localX = _window!.ToLocalX(globalX);
			if (localX < 1 || localX >= Main.maxTilesX - 1)
			{
				continue;
			}

			for (int y = 0; y < _geometry.Height; y++)
			{
				int localY = chunkStartY + y;
				if (localY < 1 || localY >= Main.maxTilesY - 1 || !_window.ContainsLocal(localX, localY))
				{
					continue;
				}

				Tile tile = Main.tile[localX, localY];
				if (tile.WallType != WallID.None)
				{
					Framing.WallFrame(localX, localY);
				}

				if (tile.HasTile && tile.TileType < Main.tileFrameImportant.Length && !Main.tileFrameImportant[tile.TileType])
				{
					WorldUtils.TileFrame(localX, localY);
				}
			}
		}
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

	private static string GetTemplateChunkStorePath()
	{
		return Path.Combine(GetChunkStorePath(), "templates");
	}

	private static string GetChunkStorePath()
	{
		string worldPath = Main.worldPathName;
		string root = string.IsNullOrEmpty(worldPath)
			? Main.SavePath
			: Path.GetDirectoryName(worldPath) ?? Main.SavePath;
		string worldName = string.IsNullOrEmpty(worldPath)
			? $"world-{Main.worldID}"
			: Path.GetFileNameWithoutExtension(worldPath);
		return Path.Combine(root, "InfiniteWorld", worldName);
	}
}
