using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.WorldBuilding;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.Config;
using TerrariaInfiniteWorld.Core.Segments;
using TerrariaInfiniteWorld.Core.World;
using TerrariaInfiniteWorld.Core.WorldFeatures;
using TerrariaInfiniteWorld.Core.Worldgen;

namespace TerrariaInfiniteWorld.Systems;

public sealed class InfiniteWorldSystem : ModSystem
{
	private const int DataVersion = 2;
	private const int WindowSyncIntervalTicks = 300;
	private const int DeferredInnoVaultWorldLoadMaxTicks = 1800;
	private readonly ChunkGeometry _geometry = new();
	private readonly InfiniteWorldConfig _config = new();
	private readonly DynamicWorldBoundaryController _boundaries;
	private readonly DirtyChunkTracker _dirtyChunks = new();
	private VanillaSegmentSettings? _segmentSettings;
	private ActiveWindow? _window;
	private FileChunkStore? _store;
	private IChunkGenerator? _generator;
	private IRedirectedWorldgenProvider? _redirectedWorldgen;
	private GlobalWorldFeatureSet? _globalWorldFeatures;
	private IVanillaSegmentEvilProvider? _evilProvider;
	private bool _initialized;
	private bool _leftEdgeGenerated;
	private bool _rightEdgeGenerated;
	private bool _lastSyncedLeftEdgeGenerated;
	private bool _lastSyncedRightEdgeGenerated;
	private int _autosaveTimer;
	private int _windowSyncTimer;
	private int _deferredLoadedWorldChunkingTicks;
	private long _lastSyncedOriginX;
	private bool _deferredLoadedWorldChunking;
	private bool _deferredInnoVaultTileProcessorReload;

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
	}

	public override void ClearWorld()
	{
		_window = null;
		_store = null;
		_generator = null;
		_redirectedWorldgen = null;
		_globalWorldFeatures = null;
		_evilProvider = null;
		_segmentSettings = null;
		_dirtyChunks.Clear();
		_initialized = false;
		_leftEdgeGenerated = false;
		_rightEdgeGenerated = false;
		_lastSyncedLeftEdgeGenerated = false;
		_lastSyncedRightEdgeGenerated = false;
		_autosaveTimer = 0;
		_windowSyncTimer = 0;
		_deferredLoadedWorldChunkingTicks = 0;
		_lastSyncedOriginX = 0L;
		_deferredLoadedWorldChunking = false;
		_deferredInnoVaultTileProcessorReload = false;
		_boundaries.RestoreFinite();
	}

	public override void OnWorldLoad()
	{
		EnsureRuntime();
	}

	public override void PostWorldLoad()
	{
		EnsureRuntime();
		if (TryDeferLoadedWorldChunkingForInnoVault())
		{
			return;
		}

		EnsureLoadedWorldIsChunked();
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
		_lastSyncedOriginX = originX;
		EnsureRuntime();
	}

	public override void SaveWorldData(TagCompound tag)
	{
		EnsureRuntime();
		EnsureGlobalWorldFeatures();
		FlushActiveWindow();
		RefreshDynamicBoundaryCoverage();
		tag["version"] = DataVersion;
		tag["initialized"] = _initialized;
		tag["originX"] = _window?.OriginX ?? 0L;
		GlobalWorldFeaturePersistence.Save(tag, _globalWorldFeatures!);
	}

	public override void NetSend(BinaryWriter writer)
	{
		EnsureRuntime();
		if (Main.netMode != NetmodeID.MultiplayerClient)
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
		_deferredLoadedWorldChunking = false;
		_deferredInnoVaultTileProcessorReload = false;
		_deferredLoadedWorldChunkingTicks = 0;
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
	}

	public override void PreUpdateWorld()
	{
		_boundaries.RestoreFinite();
		if (Main.netMode != NetmodeID.MultiplayerClient && !TryCompleteDeferredLoadedWorldChunking())
		{
			return;
		}

		VanillaPersistenceAdapter.RemoveUnsafeLiquidUpdates();
	}

	public override void PostUpdateWorld()
	{
		if (Main.netMode == NetmodeID.MultiplayerClient)
		{
			return;
		}

		EnsureRuntime();
		if (!TryCompleteDeferredLoadedWorldChunking())
		{
			return;
		}

		EnsureDungeonOldManUsesFeatureAnchor();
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
		FlushActiveWindow();
		_window.MoveOrigin(newOriginX);
		RestoreActiveWindow();
		ShiftEntities((oldOriginX - newOriginX) * 16f);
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
		if (Main.netMode == NetmodeID.MultiplayerClient)
		{
			return;
		}

		_leftEdgeGenerated = IsWindowEdgeGenerated(-1);
		_rightEdgeGenerated = IsWindowEdgeGenerated(1);
	}

	private bool IsWindowEdgeGenerated(int direction)
	{
		if (_window == null || _store == null)
		{
			return false;
		}

		long globalX = direction < 0 ? _window.OriginX : _window.RightExclusive - 1;
		ChunkCoord top = _geometry.GetChunkCoord(globalX, 0);
		ChunkCoord bottom = _geometry.GetChunkCoord(globalX, _window.Height - 1);
		for (int y = top.Y; y <= bottom.Y; y++)
		{
			if (!_store.Exists(new ChunkCoord(top.X, y)))
			{
				return false;
			}
		}

		return true;
	}

	internal bool TryGetWindowState(out InfiniteWorldWindowSyncState state)
	{
		EnsureRuntime();
		if (_window == null)
		{
			state = default;
			return false;
		}

		if (Main.netMode != NetmodeID.MultiplayerClient)
		{
			RefreshDynamicBoundaryCoverage();
		}

		state = new InfiniteWorldWindowSyncState(_initialized, _window.OriginX, _window.Width, _window.Height, _leftEdgeGenerated, _rightEdgeGenerated);
		return true;
	}

	internal void ReceiveWindowState(InfiniteWorldWindowSyncState state)
	{
		long previousOriginX = _window?.OriginX ?? state.OriginX;
		bool shouldShiftClientEntities = Main.netMode == NetmodeID.MultiplayerClient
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

			RequestMapRedraw();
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

	private bool TryDeferLoadedWorldChunkingForInnoVault()
	{
		if (Main.netMode == NetmodeID.MultiplayerClient || !IsInnoVaultWorldLoadStillRunning())
		{
			return false;
		}

		_deferredLoadedWorldChunking = true;
		_deferredInnoVaultTileProcessorReload = true;
		_deferredLoadedWorldChunkingTicks = 0;
		Mod.Logger.Info("Deferring infinite-world chunk restore until InnoVault finishes its world tile-processor load.");
		return true;
	}

	private bool TryCompleteDeferredLoadedWorldChunking()
	{
		if (!_deferredLoadedWorldChunking)
		{
			return true;
		}

		bool innoVaultStillLoading = IsInnoVaultWorldLoadStillRunning();
		if (innoVaultStillLoading && _deferredLoadedWorldChunkingTicks < DeferredInnoVaultWorldLoadMaxTicks)
		{
			_deferredLoadedWorldChunkingTicks++;
			return false;
		}

		if (innoVaultStillLoading)
		{
			Mod.Logger.Warn("InnoVault world tile-processor load did not finish before the deferred chunk restore timeout; restoring the active window now.");
		}

		bool reloadInnoVaultTileProcessors = _deferredInnoVaultTileProcessorReload;
		_deferredLoadedWorldChunking = false;
		_deferredInnoVaultTileProcessorReload = false;
		_deferredLoadedWorldChunkingTicks = 0;
		EnsureLoadedWorldIsChunked();
		if (reloadInnoVaultTileProcessors)
		{
			TryReloadInnoVaultTileProcessors();
		}

		return true;
	}

	private static bool IsInnoVaultWorldLoadStillRunning()
	{
		return TryGetInnoVaultLoadState(out bool loadenWorld, out bool loadenTP) && (!loadenWorld || !loadenTP);
	}

	private static bool TryGetInnoVaultLoadState(out bool loadenWorld, out bool loadenTP)
	{
		loadenWorld = true;
		loadenTP = true;
		if (!TryGetInnoVaultType("InnoVault.GameSystem.VaultSave", out Type? vaultSaveType) || !TryGetInnoVaultType("InnoVault.TileProcessors.TileProcessorLoader", out Type? tileProcessorLoaderType))
		{
			return false;
		}

		PropertyInfo? loadenWorldProperty = vaultSaveType.GetProperty("LoadenWorld", BindingFlags.Public | BindingFlags.Static);
		PropertyInfo? loadenTPProperty = tileProcessorLoaderType.GetProperty("LoadenTP", BindingFlags.Public | BindingFlags.Static);
		if (loadenWorldProperty?.GetValue(null) is not bool currentLoadenWorld || loadenTPProperty?.GetValue(null) is not bool currentLoadenTP)
		{
			return false;
		}

		loadenWorld = currentLoadenWorld;
		loadenTP = currentLoadenTP;
		return true;
	}

	private static bool TryGetInnoVaultType(string typeName, out Type? type)
	{
		type = null;
		if (!ModLoader.TryGetMod("InnoVault", out Mod innoVault) || innoVault.Code == null)
		{
			return false;
		}

		type = innoVault.Code.GetType(typeName);
		return type != null;
	}

	private void TryReloadInnoVaultTileProcessors()
	{
		if (!TryGetInnoVaultType("InnoVault.TileProcessors.TileProcessorLoader", out Type? tileProcessorLoaderType))
		{
			return;
		}

		MethodInfo? loadWorldTileProcessor = tileProcessorLoaderType.GetMethod("LoadWorldTileProcessor", BindingFlags.Public | BindingFlags.Static);
		if (loadWorldTileProcessor == null)
		{
			return;
		}

		try
		{
			loadWorldTileProcessor.Invoke(null, null);
			Mod.Logger.Info("Reloaded InnoVault tile processors after infinite-world chunk restore.");
		}
		catch (TargetInvocationException ex)
		{
			Mod.Logger.Warn($"Could not reload InnoVault tile processors after chunk restore: {ex.InnerException?.Message ?? ex.Message}");
		}
		catch (Exception ex)
		{
			Mod.Logger.Warn($"Could not reload InnoVault tile processors after chunk restore: {ex.Message}");
		}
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
			_initialized = true;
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
		_redirectedWorldgen ??= new RedirectedWorldgenProvider();
		int worldSeed = Main.ActiveWorldFileData?.Seed ?? Main.worldID;
		_evilProvider ??= new VanillaSegmentEvilRandomizer(worldSeed, WorldGen.crimson);
		_generator ??= new VanillaSegmentChunkGenerator(
			new OriginalWorldSegmentProvider(_store, _geometry, Main.maxTilesX, worldSeed),
			_evilProvider,
			new VanillaOreVariantRandomizer(worldSeed),
			_geometry,
			_segmentSettings,
			_globalWorldFeatures);
	}

	public IReadOnlyList<GlobalWorldFeature> GetGlobalWorldFeatures()
	{
		EnsureRuntime();
		return _globalWorldFeatures!.Features;
	}

	public bool RegisterGlobalWorldFeature(GlobalWorldFeature feature)
	{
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
		if (_window == null || Main.gameMenu)
		{
			return false;
		}

		if (!player.active || player.dead)
		{
			return false;
		}

		int playerTileX = (int)(player.Center.X / 16f);
		int direction = 0;
		if (playerTileX < _config.RecenterThresholdTiles)
		{
			direction = -1;
		}
		else if (playerTileX > _window.Width - _config.RecenterThresholdTiles)
		{
			direction = 1;
		}

		if (direction != 0)
		{
			Recenter(direction);
			return true;
		}

		return false;
	}

	private bool TryRecenterAroundScreen()
	{
		if (_window == null || Main.gameMenu)
		{
			return false;
		}

		// Terraria still clamps camera/player movement to the finite Main.leftWorld/rightWorld buffer; screen-based recentering keeps alternate views away from that vanilla boundary.
		int screenLeftTile = (int)(Main.screenPosition.X / 16f);
		int screenRightTile = (int)((Main.screenPosition.X + Main.screenWidth) / 16f);
		int direction = 0;
		if (screenLeftTile < _config.RecenterThresholdTiles)
		{
			direction = -1;
		}
		else if (screenRightTile > _window.Width - _config.RecenterThresholdTiles)
		{
			direction = 1;
		}

		if (direction != 0)
		{
			Recenter(direction);
			return true;
		}

		return false;
	}

	private void Recenter(int direction)
	{
		if (_window == null)
		{
			return;
		}

		PlayerAnchor[] playerAnchors = CapturePlayerAnchors();
		FlushActiveWindow();
		int shiftTiles = Math.Min(_config.RecenterShiftTiles, _window.Width / 3);
		long newOriginX = _window.OriginX + direction * (long)shiftTiles;
		TryGenerateExposedRange(_window.OriginX, newOriginX);
		_window.MoveOrigin(newOriginX);
		RestoreActiveWindow();
		ShiftEntities(-direction * shiftTiles * 16f);
		RestorePlayerAnchors(playerAnchors);
		SyncWindowStateIfNeeded(force: true);
	}

	private bool MoveWindowToContain(long globalTileX)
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
		FlushActiveWindow();
		TryGenerateExposedRange(oldOriginX, newOriginX);
		_window.MoveOrigin(newOriginX);
		RestoreActiveWindow();
		ShiftEntities((oldOriginX - newOriginX) * 16f);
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
	}

	private void TryGenerateExposedRange(long oldOriginX, long newOriginX)
	{
		if (_window == null || _store == null || _redirectedWorldgen == null || _evilProvider == null || _segmentSettings == null || oldOriginX == newOriginX)
		{
			return;
		}

		long left;
		long right;
		if (newOriginX > oldOriginX)
		{
			left = oldOriginX + _window.Width;
			right = newOriginX + _window.Width - 1;
		}
		else
		{
			left = newOriginX;
			right = oldOriginX - 1;
		}

		int worldSeed = Main.ActiveWorldFileData?.Seed ?? Main.worldID;
		GlobalRange exposedRange = new(left, right);
		foreach (RedirectedSegmentRange segmentRange in EnumerateRedirectedSegmentRanges(exposedRange))
		{
			VanillaSegmentEvil targetEvil = _evilProvider.GetSegmentEvil(segmentRange.SegmentIndex);
			RedirectedWorldgenContext context = new(newOriginX, _window.Width, _window.Height, segmentRange.Range, _segmentSettings.OverlapWidth, worldSeed, segmentRange.SegmentIndex, targetEvil);
			if (_redirectedWorldgen.TryGenerate(context))
			{
				SaveRedirectedGeneratedChunks(context);
			}
		}
	}

	private IEnumerable<RedirectedSegmentRange> EnumerateRedirectedSegmentRanges(GlobalRange range)
	{
		int coreWidth = _segmentSettings!.CoreWidth;
		long firstSegment = ChunkGeometry.FloorDiv(range.LeftInclusive, coreWidth);
		long lastSegment = ChunkGeometry.FloorDiv(range.RightInclusive, coreWidth);
		for (long segmentIndex = firstSegment; segmentIndex <= lastSegment; segmentIndex++)
		{
			long segmentLeft = segmentIndex * (long)coreWidth;
			long segmentRight = segmentLeft + coreWidth - 1L;
			long left = Math.Max(range.LeftInclusive, segmentLeft);
			long right = Math.Min(range.RightInclusive, segmentRight);
			if (left <= right)
			{
				yield return new RedirectedSegmentRange(segmentIndex, new GlobalRange(left, right));
			}
		}
	}

	private void SaveRedirectedGeneratedChunks(RedirectedWorldgenContext context)
	{
		ChunkCoord topLeft = _geometry.GetChunkCoord(context.GenerationRange.LeftInclusive, 0);
		ChunkCoord bottomRight = _geometry.GetChunkCoord(context.GenerationRange.RightInclusive, context.WorldHeight - 1);
		for (long x = topLeft.X; x <= bottomRight.X; x++)
		{
			for (int y = topLeft.Y; y <= bottomRight.Y; y++)
			{
				ChunkCoord coord = new(x, y);
				SaveChunk(CaptureChunk(coord, context.WindowOriginX, context.GenerationRange));
			}
		}
	}

	private void FlushActiveWindow()
	{
		if (_window == null || _store == null)
		{
			return;
		}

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

	private void RestoreActiveWindow()
	{
		if (_window == null || _store == null || _generator == null)
		{
			return;
		}

		List<ChunkCoord> activeChunks = new(EnumerateActiveChunks());
		HashSet<ChunkCoord> chunksToSave = new();
		foreach (ChunkCoord coord in activeChunks)
		{
			bool loadedFromStore = _store.Exists(coord);
			ChunkData chunk = _store.Load(coord) ?? _generator.Generate(coord, _geometry);
			ApplyChunk(chunk);
			if (!loadedFromStore && chunk.Dirty)
			{
				chunksToSave.Add(coord);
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

		foreach (ChunkCoord coord in chunksToSave)
		{
			SaveChunk(CaptureChunk(coord));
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

		ChunkCoord topLeft = _geometry.GetChunkCoord(_window.OriginX, 0);
		ChunkCoord bottomRight = _geometry.GetChunkCoord(_window.RightExclusive - 1, _window.Height - 1);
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
		ChunkData chunk = _store?.Load(coord)?.CloneClean() ?? new ChunkData(coord, _geometry.Width, _geometry.Height)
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
		if (_window == null)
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

	private void SaveChunk(ChunkData chunk)
	{
		_store!.Save(chunk);
		_dirtyChunks.MarkClean(chunk.Coord);
	}

	private void ApplyChunk(ChunkData chunk)
	{
		VanillaPersistenceAdapter.ClearLocalRange(chunk, _geometry, _window!);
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

		VanillaPersistenceAdapter.Restore(chunk, _window!);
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

	private readonly record struct RedirectedSegmentRange(long SegmentIndex, GlobalRange Range);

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
