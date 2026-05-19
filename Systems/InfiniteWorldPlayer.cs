using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.IO;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace TerrariaInfiniteWorld.Systems;

/// <summary>
/// Persists and synchronizes player positions in global pixel coordinates.
/// </summary>
public sealed class InfiniteWorldPlayer : ModPlayer
{
	private const double PositionSyncPixels = 64d;
	private const string HasPositionKey = "hasInfiniteWorldPosition";
	private const string GlobalPixelXKey = "infiniteWorldGlobalPixelX";
	private const string PixelYKey = "infiniteWorldPixelY";
	private const string WorldUniqueIdKey = "infiniteWorldPositionWorldUniqueId";
	private bool _hasSavedPosition;
	private double _savedGlobalPixelX;
	private float _savedPixelY;
	private string _savedWorldUniqueId = string.Empty;
	private bool _restoredPosition;
	private bool _requestedServerRestore;
	private InfiniteWorldPlayerSyncState _netState;

	public override void Initialize()
	{
		_hasSavedPosition = false;
		_savedGlobalPixelX = 0d;
		_savedPixelY = 0f;
		_savedWorldUniqueId = string.Empty;
		_restoredPosition = false;
		_requestedServerRestore = false;
		_netState = default;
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
	}

	public override void LoadData(TagCompound tag)
	{
		_hasSavedPosition = tag.ContainsKey(HasPositionKey) && tag.GetBool(HasPositionKey)
			&& tag.TryGet(GlobalPixelXKey, out _savedGlobalPixelX)
			&& tag.TryGet(PixelYKey, out _savedPixelY);
		_savedWorldUniqueId = tag.ContainsKey(WorldUniqueIdKey) ? tag.GetString(WorldUniqueIdKey) : string.Empty;
		_restoredPosition = false;
		_requestedServerRestore = false;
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

		if (!_restoredPosition)
		{
			RestoreSavedPosition();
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
		}

		if (Main.netMode == NetmodeID.Server || Player.whoAmI == Main.myPlayer)
		{
			return;
		}

		if (ModContent.GetInstance<InfiniteWorldSystem>().TryGetWindowState(out InfiniteWorldWindowSyncState windowState))
		{
			InfiniteWorldNet.ApplyPlayerState(Player, state, windowState.OriginX, windowState.Width, windowState.Height);
		}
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

	private void RestoreSavedPosition()
	{
		if (!_hasSavedPosition || _savedWorldUniqueId != GetWorldUniqueId())
		{
			_restoredPosition = true;
			return;
		}

		InfiniteWorldSystem system = ModContent.GetInstance<InfiniteWorldSystem>();
		if (!system.TryRestorePlayerPosition(Player, _savedGlobalPixelX, _savedPixelY))
		{
			RequestServerRestore(system);
			return;
		}

		_restoredPosition = true;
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
