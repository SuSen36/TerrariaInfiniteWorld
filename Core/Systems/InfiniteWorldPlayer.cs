using System;
using System.Collections.Generic;
using System.Linq;
using Terraria;
using Terraria.ID;
using Terraria.IO;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace TerrariaInfiniteWorld.Core.Systems;

/// <summary>
/// 无限世界玩家扩展。管理玩家在全局坐标系中的位置保存/恢复，
/// 以及多人模式下的位置同步。
/// </summary>
public sealed class InfiniteWorldPlayer : ModPlayer
{
	private const double PositionSyncPixels = 64d;
	private const string HasPositionKey = "hasInfiniteWorldPosition";
	private const string GlobalPixelXKey = "infiniteWorldGlobalPixelX";
	private const string PixelYKey = "infiniteWorldPixelY";
	private const string WorldUniqueIdKey = "infiniteWorldPositionWorldUniqueId";
	private const string BedSpawnEntriesKey = "infiniteWorldBedSpawnEntries";
	private const string BedSpawnWorldUniqueIdKey = "worldUniqueId";
	private const string BedSpawnGlobalXKey = "globalTileX";
	private const string BedSpawnYKey = "tileY";
	private bool _hasSavedPosition;
	private double _savedGlobalPixelX;
	private float _savedPixelY;
	private string _savedWorldUniqueId = string.Empty;
	private bool _restoredPosition;
	private bool _requestedServerRestore;
	private InfiniteWorldPlayerSyncState _netState;
	private readonly Dictionary<string, (long GlobalX, int TileY)> _bedSpawnsByWorld = new();

	internal RespawnDestination? PreparedRespawn { get; set; }
	internal bool AwaitingRespawn { get; set; }
	internal long? PendingLayoutRevision { get; set; }
	internal ulong NextRespawnRequest { get; set; }

	public override void Initialize()
	{
		PreparedRespawn = null;
		PendingLayoutRevision = null;
		AwaitingRespawn = false;
		NextRespawnRequest = 0;
		_hasSavedPosition = false;
		_savedGlobalPixelX = 0d;
		_savedPixelY = 0f;
		_savedWorldUniqueId = string.Empty;
		_restoredPosition = false;
		_requestedServerRestore = false;
		_netState = default;
		_bedSpawnsByWorld.Clear();
	}

	public override void SaveData(TagCompound tag)
	{
		if (Player.whoAmI != Main.myPlayer)
		{
			return;
		}

		if (TryUpdateSavedPosition())
		{
			tag[HasPositionKey] = true;
			tag[GlobalPixelXKey] = _savedGlobalPixelX;
			tag[PixelYKey] = _savedPixelY;
			tag[WorldUniqueIdKey] = GetWorldUniqueId();
		}

		if (_bedSpawnsByWorld.Count > 0)
		{
			tag[BedSpawnEntriesKey] = _bedSpawnsByWorld.Select(entry => new TagCompound
			{
				[BedSpawnWorldUniqueIdKey] = entry.Key,
				[BedSpawnGlobalXKey] = entry.Value.GlobalX,
				[BedSpawnYKey] = entry.Value.TileY,
			}).ToList();
		}
	}

	public override void LoadData(TagCompound tag)
	{
		_hasSavedPosition = tag.ContainsKey(HasPositionKey) && tag.GetBool(HasPositionKey)
			&& tag.TryGet(GlobalPixelXKey, out _savedGlobalPixelX)
			&& tag.TryGet(PixelYKey, out _savedPixelY);
		_savedWorldUniqueId = tag.ContainsKey(WorldUniqueIdKey) ? tag.GetString(WorldUniqueIdKey) : string.Empty;
		_restoredPosition = false;
		_requestedServerRestore = false;
		_bedSpawnsByWorld.Clear();
		if (tag.ContainsKey(BedSpawnEntriesKey))
		{
			foreach (TagCompound entry in tag.GetList<TagCompound>(BedSpawnEntriesKey))
			{
				if (!entry.ContainsKey(BedSpawnWorldUniqueIdKey)
					|| !entry.ContainsKey(BedSpawnGlobalXKey)
					|| !entry.ContainsKey(BedSpawnYKey))
				{
					continue;
				}

				_bedSpawnsByWorld[entry.GetString(BedSpawnWorldUniqueIdKey)] = (entry.GetLong(BedSpawnGlobalXKey), entry.GetInt(BedSpawnYKey));
			}
		}
	}

	public override void SyncPlayer(int toWho, int fromWho, bool newPlayer)
	{
		InfiniteWorldPlayerSyncState state = GetCurrentSyncState();
		if (state.HasPosition || Main.netMode == NetmodeID.Server)
		{
			InfiniteWorldNet.SendPlayerPosition(Player.whoAmI, state, toWho, fromWho);
		}

		if (Main.netMode == NetmodeID.Server && newPlayer && ModContent.GetInstance<InfiniteWorldSystem>().TryGetWindowState(out InfiniteWorldWindowSyncState windowState))
		{
			InfiniteWorldNet.SendWindowState(windowState, toWho);
		}
	}

	public override void CopyClientState(ModPlayer targetCopy)
	{
		InfiniteWorldPlayer clone = (InfiniteWorldPlayer)targetCopy;
		clone._netState = GetCurrentSyncState();
	}

	public override void SendClientChanges(ModPlayer clientPlayer)
	{
		if (Main.netMode != NetmodeID.MultiplayerClient || Player.whoAmI != Main.myPlayer)
		{
			return;
		}

		InfiniteWorldPlayer oldPlayer = (InfiniteWorldPlayer)clientPlayer;
		InfiniteWorldPlayerSyncState current = GetCurrentSyncState();
		if (InfiniteWorldNet.NeedsPlayerPositionSync(current, oldPlayer._netState, PositionSyncPixels))
		{
			InfiniteWorldNet.SendPlayerPosition(Player.whoAmI, current);
		}
	}

	public override void PostUpdate()
	{
		if (Player.whoAmI != Main.myPlayer)
		{
			return;
		}

		TryUpdateSavedPosition();
	}

	internal void ReceiveNetPosition(InfiniteWorldPlayerSyncState state)
	{
		_netState = state;
		if (state.HasPosition)
		{
			_savedGlobalPixelX = state.GlobalPixelX;
			_savedPixelY = state.PixelY;
			_hasSavedPosition = true;
			_restoredPosition = true;
			_requestedServerRestore = false;
		}

		if (Main.netMode == NetmodeID.Server || Player.whoAmI == Main.myPlayer)
		{
			return;
		}

		if (ModContent.GetInstance<InfiniteWorldSystem>().TryGetWindowState(out InfiniteWorldWindowSyncState windowState))
		{
			InfiniteWorldNet.ApplyPlayerState(Player, state, windowState.Layout!);
		}
	}

	internal bool TryGetInfiniteBedSpawn(out long globalTileX, out int tileY)
	{
		if (_bedSpawnsByWorld.TryGetValue(GetWorldUniqueId(), out (long GlobalX, int TileY) bedSpawn))
		{
			globalTileX = bedSpawn.GlobalX;
			tileY = bedSpawn.TileY;
			return true;
		}

		globalTileX = 0L;
		tileY = 0;
		return false;
	}

	internal bool TryGetSavedPositionForCurrentWorld(out double globalPixelX, out float pixelY)
	{
		if (_hasSavedPosition && _savedWorldUniqueId == GetWorldUniqueId())
		{
			globalPixelX = _savedGlobalPixelX;
			pixelY = _savedPixelY;
			return true;
		}

		globalPixelX = 0d;
		pixelY = 0f;
		return false;
	}

	internal void TryRestoreSavedSpawnPlacement(InfiniteWorldSystem system)
	{
		if (_restoredPosition)
		{
			return;
		}

		if (!TryGetSavedPositionForCurrentWorld(out double globalPixelX, out float pixelY))
		{
			_restoredPosition = true;
			_requestedServerRestore = false;
			return;
		}

		double currentGlobalPixelX = 0d;
		float currentPixelY = 0f;
		bool alreadyNearSavedPosition = system.TryCapturePlayerPosition(Player, out currentGlobalPixelX, out currentPixelY)
			&& Math.Abs(currentGlobalPixelX - globalPixelX) <= 8d
			&& Math.Abs(currentPixelY - pixelY) <= 8f;
		if (alreadyNearSavedPosition)
		{
			_restoredPosition = true;
			_requestedServerRestore = false;
			return;
		}

		if (Main.netMode == NetmodeID.MultiplayerClient)
		{
			RequestServerRestore(system);
			return;
		}

		if (!system.TryRestorePlayerPosition(Player, globalPixelX, pixelY))
		{
			return;
		}

		_restoredPosition = true;
		_requestedServerRestore = false;
	}

	internal void SetInfiniteBedSpawn(long globalTileX, int tileY)
	{
		string worldUniqueId = GetWorldUniqueId();
		if (string.IsNullOrEmpty(worldUniqueId))
		{
			return;
		}

		_bedSpawnsByWorld[worldUniqueId] = (globalTileX, tileY);
	}

	internal void ClearInfiniteBedSpawn()
	{
		string worldUniqueId = GetWorldUniqueId();
		if (string.IsNullOrEmpty(worldUniqueId))
		{
			return;
		}

		_bedSpawnsByWorld.Remove(worldUniqueId);
	}

	private bool TryUpdateSavedPosition()
	{
		if (!_restoredPosition && _hasSavedPosition)
		{
			return true;
		}

		InfiniteWorldSystem system = ModContent.GetInstance<InfiniteWorldSystem>();
		if (!system.TryCapturePlayerPosition(Player, out double globalPixelX, out float pixelY))
		{
			return _hasSavedPosition;
		}

		_savedGlobalPixelX = globalPixelX;
		_savedPixelY = pixelY;
		_savedWorldUniqueId = GetWorldUniqueId();
		_hasSavedPosition = true;
		return true;
	}

	private InfiniteWorldPlayerSyncState GetCurrentSyncState()
	{
		InfiniteWorldSystem system = ModContent.GetInstance<InfiniteWorldSystem>();
		return system.TryCapturePlayerPosition(Player, out double globalPixelX, out float pixelY)
			? new InfiniteWorldPlayerSyncState(true, globalPixelX, pixelY)
			: default;
	}

	private void RequestServerRestore(InfiniteWorldSystem system)
	{
		if (Main.netMode != NetmodeID.MultiplayerClient || _requestedServerRestore)
		{
			return;
		}

		if (!system.TryGetWindowState(out InfiniteWorldWindowSyncState windowState) || !windowState.Initialized)
		{
			return;
		}

		_requestedServerRestore = true;
		InfiniteWorldNet.SendPlayerRestorePosition(Player.whoAmI, new InfiniteWorldPlayerSyncState(true, _savedGlobalPixelX, _savedPixelY));
	}

	private static string GetWorldUniqueId()
	{
		WorldFileData worldData = Main.ActiveWorldFileData;
		return worldData == null ? string.Empty : worldData.UniqueId.ToString();
	}
}
