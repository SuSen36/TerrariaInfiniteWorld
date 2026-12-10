using System;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Systems;

internal readonly record struct RespawnDestination(GlobalTilePosition Tile, bool IsBed, long Revision);

public sealed partial class InfiniteWorldSystem
{
	private const int RespawnRetryTicks = 60;
	private const int WorldSpawnSearchUp = 30;
	private const int WorldSpawnSearchDown = 50;
	private const int WorldSpawnClearance = 3;
	private const int MinimumSpawnFloor = 10;

	private static int FindClearWorldSpawnFloor(int x, int y)
	{
		int floor = -1;
		int clearRows = 0;
		for (int row = Math.Min(y, Main.maxTilesY) - 1; row >= MinimumSpawnFloor - WorldSpawnClearance && clearRows < WorldSpawnClearance; row--)
		{
			bool clear = true;
			for (int column = x - 1; column <= x + 1 && clear; column++)
			{
				Tile tile = Main.tile[column, row];
				clear = tile.LiquidAmount == 0 && (!tile.HasUnactuatedTile || !Main.tileSolid[tile.TileType] || Main.tileSolidTop[tile.TileType]);
			}
			clearRows = clear ? clearRows + 1 : 0;
			if (clearRows == WorldSpawnClearance)
				floor = row + WorldSpawnClearance;
		}
		return floor;
	}

	internal bool TryGetPendingRespawnTarget(Player player, out long globalTileX)
	{
		RespawnDestination? destination = player.active && player.dead ? player.GetModPlayer<InfiniteWorldPlayer>().PreparedRespawn : null;
		globalTileX = destination?.Tile.X ?? 0L;
		return destination.HasValue;
	}

	internal void PrepareNetworkRespawn(Player player, GlobalTilePosition? requestedBed)
	{
		RespawnDestination? destination = null;
		if (IsInfiniteWorld && _initialized && _window != null && _hasWorldSpawn && player.active && player.dead
			&& Netplay.Clients[player.whoAmI].IsConnected())
		{
			InfiniteWorldPlayer infinitePlayer = player.GetModPlayer<InfiniteWorldPlayer>();
			GlobalTilePosition target = new(_worldSpawnGlobalX, _worldSpawnTileY);
			bool isBed = false;
			if (requestedBed is GlobalTilePosition bed && bed.Y >= MinimumSpawnFloor && bed.Y < _window.Height - 1
				&& (_window.ContainsGlobal(bed.X, bed.Y) || _store?.Exists(_geometry.GetChunkCoord(bed.X, bed.Y)) == true))
			{
				isBed = TryPrepareRespawnWindow(bed.X, player) && Player.CheckSpawn(_window.ToLocalX(bed.X), bed.Y);
				if (isBed)
					target = bed;
			}

			if (isBed || TryPrepareRespawnWindow(target.X, player))
			{
				int x = _window.ToLocalX(target.X);
				int y = target.Y;
				if (!isBed)
					player.Spawn_GetPositionAtWorldSpawn(ref x, ref y);

				if (isBed || FindClearWorldSpawnFloor(x, y) == y)
				{
					destination = new RespawnDestination(new GlobalTilePosition(_window.ToGlobalX(x), y), isBed, _layoutRevision);
					RemoteClient.CheckSection(player.whoAmI, new Vector2(x * 16, y * 16));
				}
				else
				{
					Mod.Logger.Warn($"No clear world spawn near {target.X}, {target.Y} for player {player.whoAmI}.");
				}
			}
			infinitePlayer.PreparedRespawn = destination;
		}

		ModPacket reply = Mod.GetPacket();
		reply.Write((byte)InfiniteWorldPacketType.RespawnPrepared);
		reply.Write(destination.HasValue);
		if (destination is RespawnDestination prepared)
		{
			reply.Write(prepared.Tile.X);
			reply.Write(prepared.Tile.Y);
			reply.Write(prepared.IsBed);
			reply.Write(prepared.Revision);
		}
		reply.Send(player.whoAmI);
	}

	private bool IsClientRespawnReady(InfiniteWorldPlayer player)
	{
		bool ready = false;
		bool retryWithoutBed = false;
		if (player.PreparedRespawn is RespawnDestination prepared && _window != null && _receivedLayoutRevision >= prepared.Revision)
		{
			if (_window.ContainsGlobal(prepared.Tile.X, prepared.Tile.Y) && _receivedLayoutRevision == prepared.Revision)
			{
				int x = _window.ToLocalX(prepared.Tile.X);
				int y = prepared.Tile.Y;
				int column = Netplay.GetSectionX(x);
				int row = Netplay.GetSectionY(y);
				int top = Math.Max(0, row - 1) * _geometry.Height;
				int bottom = Math.Min(Main.maxTilesY, (row + 2) * _geometry.Height) - 1;
				ready = Main.sectionManager != null;
				for (int slot = Math.Max(0, column - 1); slot <= Math.Min(column + 1, _window.Columns.Length - 1) && ready; slot++)
				{
					int left = slot * _geometry.Width;
					int right = left + _geometry.Width - 1;
					ready = !_window.Columns[slot].HasValue || Main.sectionManager.TilesLoaded(left, top, right, bottom);
				}
				if (ready)
				{
					ready = prepared.IsBed ? Player.CheckSpawn(x, y) : FindClearWorldSpawnFloor(x, y) == y;
					retryWithoutBed = prepared.IsBed && !ready;
				}
			}
			if (_receivedLayoutRevision != prepared.Revision || retryWithoutBed)
				player.PreparedRespawn = null;
		}

		if (!ready && !player.AwaitingRespawn && (retryWithoutBed || Main.GameUpdateCount >= player.NextRespawnRequest)
			&& (player.PreparedRespawn == null || _receivedLayoutRevision >= player.PreparedRespawn.Value.Revision))
		{
			ModPacket request = Mod.GetPacket();
			request.Write((byte)InfiniteWorldPacketType.PrepareRespawn);
			bool hasBed = player.TryGetInfiniteBedSpawn(out long globalX, out int tileY) && !retryWithoutBed;
			request.Write(hasBed);
			if (hasBed)
			{
				request.Write(globalX);
				request.Write(tileY);
			}
			player.PreparedRespawn = null;
			player.AwaitingRespawn = true;
			player.NextRespawnRequest = Main.GameUpdateCount + RespawnRetryTicks;
			request.Send();
		}
		return ready;
	}
}
