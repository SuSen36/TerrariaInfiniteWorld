using Microsoft.Xna.Framework;
using System;
using System.IO;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;

namespace TerrariaInfiniteWorld.Systems;

/// <summary>无限世界自定义网络包类型。</summary>
internal enum InfiniteWorldPacketType : byte
{
	WindowState,
	PlayerGlobalPosition,
	PlayerRestorePosition,
	PylonTeleportRequest
}

/// <summary>玩家全局位置同步状态。</summary>
internal readonly record struct InfiniteWorldPlayerSyncState(bool HasPosition, double GlobalPixelX, float PixelY);

/// <summary>窗口同步状态，服务端发送给客户端。</summary>
internal readonly record struct InfiniteWorldWindowSyncState(bool Initialized, long OriginX, int Width, int Height, bool LeftEdgeGenerated, bool RightEdgeGenerated);

/// <summary>
/// 无限世界网络通信工具类。处理窗口状态同步、玩家全局位置同步、
/// 位置恢复和晶塔传送请求等自定义网络包。
/// </summary>
// TODO: 每次发送 ModPacket 都通过 ModContent.GetInstance 获取 Mod 实例，可缓存引用
internal static class InfiniteWorldNet
{
	private const float YTolerance = 8f;

	public static void SendWindowState(InfiniteWorldWindowSyncState state, int toClient = -1)
	{
		if (Main.netMode != NetmodeID.Server)
		{
			return;
		}

		ModPacket packet = ModContent.GetInstance<global::TerrariaInfiniteWorld.TerrariaInfiniteWorld>().GetPacket();
		packet.Write((byte)InfiniteWorldPacketType.WindowState);
		packet.Write(state.Initialized);
		packet.Write(state.OriginX);
		packet.Write(state.Width);
		packet.Write(state.Height);
		packet.Write(state.LeftEdgeGenerated);
		packet.Write(state.RightEdgeGenerated);
		packet.Send(toClient);
	}

	public static void SendPlayerPosition(int playerId, InfiniteWorldPlayerSyncState state, int toClient = -1, int ignoreClient = -1)
	{
		if (Main.netMode == NetmodeID.SinglePlayer)
		{
			return;
		}

		ModPacket packet = ModContent.GetInstance<global::TerrariaInfiniteWorld.TerrariaInfiniteWorld>().GetPacket();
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

		ModPacket packet = ModContent.GetInstance<global::TerrariaInfiniteWorld.TerrariaInfiniteWorld>().GetPacket();
		packet.Write((byte)InfiniteWorldPacketType.PlayerRestorePosition);
		packet.Write((byte)playerId);
		packet.Write(state.GlobalPixelX);
		packet.Write(state.PixelY);
		packet.Send();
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
			case InfiniteWorldPacketType.WindowState:
				ReceiveWindowState(reader);
				break;
			case InfiniteWorldPacketType.PlayerGlobalPosition:
				ReceivePlayerGlobalPosition(reader, whoAmI);
				break;
			case InfiniteWorldPacketType.PlayerRestorePosition:
				ReceivePlayerRestorePosition(reader, whoAmI);
				break;
			case InfiniteWorldPacketType.PylonTeleportRequest:
				ReceivePylonTeleportRequest(reader, whoAmI);
				break;
		}
	}

	private static void ReceiveWindowState(BinaryReader reader)
	{
		InfiniteWorldWindowSyncState state = new(reader.ReadBoolean(), reader.ReadInt64(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadBoolean(), reader.ReadBoolean());
		if (Main.netMode == NetmodeID.MultiplayerClient)
		{
			ModContent.GetInstance<InfiniteWorldSystem>().ReceiveWindowState(state);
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

	public static void SendPylonTeleportRequest(int playerId, long sourceGlobalTileX, int sourceTileY, TeleportPylonType sourcePylonType,
		long destinationGlobalTileX, int destinationTileY, TeleportPylonType destinationPylonType)
	{
		if (Main.netMode != NetmodeID.MultiplayerClient)
		{
			return;
		}

		ModPacket packet = ModContent.GetInstance<global::TerrariaInfiniteWorld.TerrariaInfiniteWorld>().GetPacket();
		packet.Write((byte)InfiniteWorldPacketType.PylonTeleportRequest);
		packet.Write((byte)playerId);
		packet.Write(sourceGlobalTileX);
		packet.Write(sourceTileY);
		packet.Write((int)sourcePylonType);
		packet.Write(destinationGlobalTileX);
		packet.Write(destinationTileY);
		packet.Write((int)destinationPylonType);
		packet.Send();
	}

	private static void ReceivePylonTeleportRequest(BinaryReader reader, int whoAmI)
	{
		int playerId = reader.ReadByte();
		long sourceGlobalTileX = reader.ReadInt64();
		int sourceTileY = reader.ReadInt32();
		TeleportPylonType sourcePylonType = (TeleportPylonType)reader.ReadInt32();
		long destinationGlobalTileX = reader.ReadInt64();
		int destinationTileY = reader.ReadInt32();
		TeleportPylonType destinationPylonType = (TeleportPylonType)reader.ReadInt32();

		if (Main.netMode != NetmodeID.Server || playerId < 0 || playerId >= Main.maxPlayers || playerId != whoAmI)
		{
			return;
		}

		Player player = Main.player[playerId];
		InfiniteWorldSystem system = ModContent.GetInstance<InfiniteWorldSystem>();
		system.ExecutePylonTeleport(player, sourceGlobalTileX, sourceTileY, sourcePylonType, destinationGlobalTileX, destinationTileY, destinationPylonType);

		if (system.TryCapturePlayerPosition(player, out double syncedGlobalPixelX, out float syncedPixelY))
		{
			SendPlayerPosition(playerId, new InfiniteWorldPlayerSyncState(true, syncedGlobalPixelX, syncedPixelY));
		}

		NetMessage.SendData(MessageID.PlayerControls, remoteClient: -1, ignoreClient: -1, number: playerId);
	}

	public static void ApplyPlayerState(Player player, InfiniteWorldPlayerSyncState state, long originX, int windowWidth, int windowHeight)
	{
		if (!state.HasPosition || player.dead)
		{
			return;
		}

		float localPixelX = (float)(state.GlobalPixelX - (double)originX * 16d);
		if (localPixelX < 0f || localPixelX > windowWidth * 16f - player.width)
		{
			return;
		}

		float maxPixelY = Math.Max(0f, windowHeight * 16f - player.height);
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
