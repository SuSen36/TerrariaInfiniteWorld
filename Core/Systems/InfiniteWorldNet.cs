using System;
using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Systems;

/// <summary>无限世界自定义网络包类型。</summary>
internal enum InfiniteWorldPacketType : byte
{
	WindowState,
	PlayerGlobalPosition,
	PlayerRestorePosition,
	TownNpcHomeTruth,
	GlobalPingRequest,
	GlobalPingBroadcast,
	PrepareRespawn,
	RespawnPrepared,
	LayoutAcknowledged
}

/// <summary>玩家全局位置同步状态。</summary>
internal readonly record struct InfiniteWorldPlayerSyncState(bool HasPosition, double GlobalPixelX, float PixelY);

/// <summary>
/// 无限世界网络通信工具类。处理窗口状态同步、玩家全局位置同步和位置恢复。
/// </summary>
internal static class InfiniteWorldNet
{
	private const float YTolerance = 8f;

	public static void SendWindowState(InfiniteWorldWindowSyncState state, int toClient = -1)
	{
		if (Main.netMode != NetmodeID.Server)
		{
			return;
		}

		ModPacket packet = ModContent.GetInstance<TerrariaInfiniteWorld>().GetPacket();
		packet.Write((byte)InfiniteWorldPacketType.WindowState);
		state.Write(packet);
		packet.Send(toClient);
	}

	public static void SendPlayerPosition(int playerId, InfiniteWorldPlayerSyncState state, int toClient = -1, int ignoreClient = -1)
	{
		if (Main.netMode == NetmodeID.SinglePlayer)
		{
			return;
		}

		ModPacket packet = ModContent.GetInstance<TerrariaInfiniteWorld>().GetPacket();
		packet.Write((byte)InfiniteWorldPacketType.PlayerGlobalPosition);
		packet.Write((byte)playerId);
		packet.Write(state.HasPosition);
		if (state.HasPosition)
		{
			packet.Write(state.GlobalPixelX);
			packet.Write(state.PixelY);
		}

		packet.Send(toClient, ignoreClient);
	}

	public static void SendPlayerRestorePosition(int playerId, InfiniteWorldPlayerSyncState state)
	{
		if (Main.netMode != NetmodeID.MultiplayerClient || !state.HasPosition)
		{
			return;
		}

		ModPacket packet = ModContent.GetInstance<TerrariaInfiniteWorld>().GetPacket();
		packet.Write((byte)InfiniteWorldPacketType.PlayerRestorePosition);
		packet.Write((byte)playerId);
		packet.Write(state.GlobalPixelX);
		packet.Write(state.PixelY);
		packet.Send();
	}

	public static void SendTownNpcHomeTruth(int npcId, bool homeless, long homeGlobalX, int homeTileY, int toClient = -1, int ignoreClient = -1)
	{
		if (Main.netMode != NetmodeID.Server || npcId < 0 || npcId >= Main.maxNPCs)
		{
			return;
		}

		ModPacket packet = ModContent.GetInstance<TerrariaInfiniteWorld>().GetPacket();
		packet.Write((byte)InfiniteWorldPacketType.TownNpcHomeTruth);
		packet.Write((short)npcId);
		packet.Write(homeless);
		packet.Write(homeGlobalX);
		packet.Write(homeTileY);
		packet.Send(toClient, ignoreClient);
	}

	public static void SendGlobalPingRequest(double globalTileX, float tileY)
	{
		ModPacket packet = ModContent.GetInstance<TerrariaInfiniteWorld>().GetPacket();
		packet.Write((byte)InfiniteWorldPacketType.GlobalPingRequest);
		packet.Write(globalTileX);
		packet.Write(tileY);
		packet.Send();
	}

	private static void SendGlobalPingBroadcast(double globalTileX, float tileY, int ignoreClient)
	{
		ModPacket packet = ModContent.GetInstance<TerrariaInfiniteWorld>().GetPacket();
		packet.Write((byte)InfiniteWorldPacketType.GlobalPingBroadcast);
		packet.Write(globalTileX);
		packet.Write(tileY);
		packet.Send(ignoreClient: ignoreClient);
	}

	public static bool NeedsPlayerPositionSync(InfiniteWorldPlayerSyncState current, InfiniteWorldPlayerSyncState previous, double pixelTolerance)
	{
		if (current.HasPosition != previous.HasPosition)
		{
			return true;
		}

		if (!current.HasPosition)
		{
			return false;
		}

		return Math.Abs(current.GlobalPixelX - previous.GlobalPixelX) > pixelTolerance
			|| Math.Abs(current.PixelY - previous.PixelY) > YTolerance;
	}

	public static void HandlePacket(BinaryReader reader, int whoAmI)
	{
		InfiniteWorldPacketType type = (InfiniteWorldPacketType)reader.ReadByte();
		switch (type)
		{
			case InfiniteWorldPacketType.PrepareRespawn when Main.netMode == NetmodeID.Server && (uint)whoAmI < Main.maxPlayers:
				GlobalTilePosition? bed = reader.ReadBoolean() ? new GlobalTilePosition(reader.ReadInt64(), reader.ReadInt32()) : null;
				ModContent.GetInstance<InfiniteWorldSystem>().PrepareNetworkRespawn(Main.player[whoAmI], bed);
				break;
			case InfiniteWorldPacketType.RespawnPrepared when Main.netMode == NetmodeID.MultiplayerClient:
				InfiniteWorldPlayer player = Main.LocalPlayer.GetModPlayer<InfiniteWorldPlayer>();
				RespawnDestination? destination = reader.ReadBoolean() ? new RespawnDestination(new GlobalTilePosition(reader.ReadInt64(), reader.ReadInt32()), reader.ReadBoolean(), reader.ReadInt64()) : null;
				if (Main.LocalPlayer.dead && player.AwaitingRespawn)
				{
					player.PreparedRespawn = destination;
					player.AwaitingRespawn = false;
				}
				break;
			case InfiniteWorldPacketType.LayoutAcknowledged when Main.netMode == NetmodeID.Server && (uint)whoAmI < Main.maxPlayers:
				long revision = reader.ReadInt64();
				InfiniteWorldPlayer sender = Main.player[whoAmI].GetModPlayer<InfiniteWorldPlayer>();
				if (sender.PendingLayoutRevision == revision)
					sender.PendingLayoutRevision = null;
				break;
			case InfiniteWorldPacketType.WindowState:
				ReceiveWindowState(reader);
				break;
			case InfiniteWorldPacketType.PlayerGlobalPosition:
				ReceivePlayerGlobalPosition(reader, whoAmI);
				break;
			case InfiniteWorldPacketType.PlayerRestorePosition:
				ReceivePlayerRestorePosition(reader, whoAmI);
				break;
			case InfiniteWorldPacketType.TownNpcHomeTruth:
				ReceiveTownNpcHomeTruth(reader);
				break;
			case InfiniteWorldPacketType.GlobalPingRequest:
				ReceiveGlobalPingRequest(reader, whoAmI);
				break;
			case InfiniteWorldPacketType.GlobalPingBroadcast:
				ReceiveGlobalPingBroadcast(reader);
				break;
		}
	}

	private static void ReceiveWindowState(BinaryReader reader)
	{
		if (Main.netMode == NetmodeID.MultiplayerClient)
		{
			InfiniteWorldWindowSyncState state = InfiniteWorldWindowSyncState.Read(reader, (Main.maxTilesX, Main.maxTilesY));
			ModContent.GetInstance<InfiniteWorldSystem>().ReceiveWindowState(state);
			if (state.IsInfiniteWorld && state.Initialized)
			{
				ModPacket ack = ModContent.GetInstance<TerrariaInfiniteWorld>().GetPacket();
				ack.Write((byte)InfiniteWorldPacketType.LayoutAcknowledged);
				ack.Write(state.Revision);
				ack.Send();
			}
		}
	}

	private static void ReceivePlayerGlobalPosition(BinaryReader reader, int whoAmI)
	{
		int playerId = reader.ReadByte();
		bool hasPosition = reader.ReadBoolean();
		InfiniteWorldPlayerSyncState state = hasPosition
			? new InfiniteWorldPlayerSyncState(true, reader.ReadDouble(), reader.ReadSingle())
			: default;

		if (playerId < 0 || playerId >= Main.maxPlayers)
		{
			return;
		}

		if (Main.netMode == NetmodeID.Server && playerId != whoAmI)
		{
			return;
		}

		Main.player[playerId].GetModPlayer<InfiniteWorldPlayer>().ReceiveNetPosition(state);
		if (Main.netMode == NetmodeID.Server)
		{
			SendPlayerPosition(playerId, state, ignoreClient: whoAmI);
		}
	}

	private static void ReceivePlayerRestorePosition(BinaryReader reader, int whoAmI)
	{
		int playerId = reader.ReadByte();
		double globalPixelX = reader.ReadDouble();
		float pixelY = reader.ReadSingle();
		if (Main.netMode != NetmodeID.Server || playerId < 0 || playerId >= Main.maxPlayers || playerId != whoAmI)
		{
			return;
		}

		Player player = Main.player[playerId];
		InfiniteWorldSystem system = ModContent.GetInstance<InfiniteWorldSystem>();
		if (!system.TryRestorePlayerPosition(player, globalPixelX, pixelY))
		{
			return;
		}

		if (system.TryCapturePlayerPosition(player, out double syncedGlobalPixelX, out float syncedPixelY))
		{
			SendPlayerPosition(playerId, new InfiniteWorldPlayerSyncState(true, syncedGlobalPixelX, syncedPixelY));
		}

		NetMessage.SendData(MessageID.PlayerControls, remoteClient: -1, ignoreClient: -1, number: playerId);
	}

	private static void ReceiveGlobalPingRequest(BinaryReader reader, int whoAmI)
	{
		double globalTileX = reader.ReadDouble();
		float tileY = reader.ReadSingle();
		if (Main.netMode == NetmodeID.Server)
		{
			SendGlobalPingBroadcast(globalTileX, tileY, whoAmI);
		}
	}

	private static void ReceiveGlobalPingBroadcast(BinaryReader reader)
	{
		double globalTileX = reader.ReadDouble();
		float tileY = reader.ReadSingle();
		if (Main.netMode == NetmodeID.MultiplayerClient)
		{
			ModContent.GetInstance<InfiniteWorldPingSystem>().ReceiveGlobalPing(globalTileX, tileY);
		}
	}

	private static void ReceiveTownNpcHomeTruth(BinaryReader reader)
	{
		if (Main.netMode != NetmodeID.MultiplayerClient)
		{
			return;
		}

		int npcId = reader.ReadInt16();
		bool homeless = reader.ReadBoolean();
		long homeGlobalX = reader.ReadInt64();
		int homeTileY = reader.ReadInt32();
		if (npcId < 0 || npcId >= Main.maxNPCs)
		{
			return;
		}

		NPC npc = Main.npc[npcId];
		if (npc == null || !npc.active || !npc.townNPC || !npc.TryGetGlobalNPC(out InfiniteWorldTownNpcHome home))
		{
			return;
		}

		home.SetTruth(homeless, homeGlobalX, homeTileY);
		if (ModContent.GetInstance<InfiniteWorldSystem>().TryGetWindowState(out InfiniteWorldWindowSyncState state, refreshBoundaryCoverage: false))
		{
			home.ApplyCurrentProjection(npc, state);
		}
	}

	public static void ApplyPlayerState(Player player, InfiniteWorldPlayerSyncState state, ActiveWindow window)
	{
		if (!state.HasPosition || player.dead)
		{
			return;
		}

		long tileX = (long)Math.Floor(state.GlobalPixelX / 16d);
		if (!window.ContainsGlobal(tileX, 0))
			return;
		float localPixelX = (float)(window.ToLocalX(tileX) * 16d + (state.GlobalPixelX - tileX * 16d));
		if (localPixelX < 0f || localPixelX > window.Width * 16f - player.width)
		{
			return;
		}

		float maxPixelY = Math.Max(0f, window.Height * 16f - player.height);
		player.position = new Vector2(localPixelX, Math.Clamp(state.PixelY, 0f, maxPixelY));
		player.oldPosition = player.position + player.BlehOldPositionFixer;
		player.fallStart = (int)(player.position.Y / 16f);
		player.fallStart2 = player.fallStart;
		if (player.whoAmI == Main.myPlayer)
		{
			Main.screenPosition = player.Center - new Vector2(Main.screenWidth / 2f, Main.screenHeight / 2f);
		}
	}
}
