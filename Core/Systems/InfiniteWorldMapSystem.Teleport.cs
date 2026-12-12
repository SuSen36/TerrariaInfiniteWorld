using System;
using System.Linq;
using System.Threading;
using Microsoft.Xna.Framework;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.Map;
using Terraria.ModLoader;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Systems;

public sealed partial class InfiniteWorldMapSystem
{
	private const long MapTeleportReplyTimeoutMs = 5_000;

	private readonly record struct MapTeleportTarget(Vector2 Position, int Style, int ExtraInfo);
	private sealed record MapTeleportRequest(ActiveWindow Window, Player Player, MapTeleportTarget Target, long ExpiresAt);

	private MapTeleportRequest? _pendingMapTeleport;

	public override void PostSetupContent()
	{
		if (!Main.dedServ)
		{
			On_Player.Teleport += OnPlayerTeleport;
			IL_TeleportPylonsMapLayer.Draw += PatchFullscreenPylonTeleport;
			IL_Main.DrawMap += PatchFullscreenWormholeTeleport;
			IL_MessageBuffer.GetData += PatchMapTeleportResponse;
		}
	}

	public override void OnWorldUnload() => Interlocked.Exchange(ref _pendingMapTeleport, null);

	private void OnPlayerTeleport(On_Player.orig_Teleport orig, Player player, Vector2 destination, int style, int extraInfo)
	{
		// 成功广播会先取走匹配记录；其他本机传送使旧请求失效，但仍照常执行。
		if (Volatile.Read(ref _pendingMapTeleport) != null && Main.netMode == NetmodeID.MultiplayerClient && player == Main.LocalPlayer)
			Interlocked.Exchange(ref _pendingMapTeleport, null);

		// 晶塔先关闭地图再传送，因此以本轮有效点击为准，而不是读取 mapFullscreen。
		bool fromMapClick = _fullscreenClickActive && Main.netMode == NetmodeID.SinglePlayer && player == Main.LocalPlayer;
		Vector2 previousPosition = player.position;
		orig(player, destination, style, extraInfo);
		if (fromMapClick && player.position != previousPosition &&
			ModContent.GetInstance<InfiniteWorldSystem>().TryGetCurrentLayout(out _))
		{
			Main.SetCameraLerp(0f, 0);
		}
	}

	private void PatchFullscreenWormholeTeleport(ILContext il)
	{
		ILCursor cursor = new(il);
		if (cursor.TryGotoNext(MoveType.Before, i => i.MatchCallvirt<Player>(nameof(Player.UnityTeleport))))
		{
			VariableDefinition target = new(il.Import(typeof(Vector2)));
			il.Body.Variables.Add(target);
			cursor.Emit(OpCodes.Stloc, target);
			cursor.Emit(OpCodes.Dup);
			cursor.Emit(OpCodes.Ldloc, target);
			// 地图上的虫洞分支已关图；从实际 UnityTeleport 调用取请求坐标。
			cursor.EmitDelegate<Action<Player, Vector2>>((player, position) =>
				TrackMapTeleport(player, new MapTeleportTarget(position, TeleportationStyleID.RecallPotion, 0)));
			cursor.Emit(OpCodes.Ldloc, target);
		}
		else
			Mod.Logger.Warn($"Could not find UnityTeleport in {il.Method.FullName}.");
	}

	private void PatchFullscreenPylonTeleport(ILContext il)
	{
		ILCursor cursor = new(il);
		bool foundClose = cursor.TryGotoNext(MoveType.Before, i => i.MatchLdcI4(0), i => i.MatchStsfld<Main>(nameof(Main.mapFullscreen)));
		Instruction? closeMap = cursor.Next;
		if (foundClose && cursor.TryGotoNext(MoveType.Before, i => i.MatchCallvirt<TeleportPylonsSystem>(nameof(TeleportPylonsSystem.RequestTeleportation))))
		{
			Instruction request = cursor.Next!;
			VariableDefinition fullscreen = new(il.Import(typeof(bool)));
			VariableDefinition player = new(il.Import(typeof(Player)));
			il.Body.Variables.Add(fullscreen);
			il.Body.Variables.Add(player);

			cursor.Goto(closeMap, MoveType.AfterLabel);
			cursor.EmitDelegate<Func<bool>>(() => Main.mapFullscreen);
			cursor.Emit(OpCodes.Stloc, fullscreen);

			cursor.Goto(request, MoveType.Before);
			cursor.Emit(OpCodes.Stloc, player);
			cursor.Emit(OpCodes.Dup);
			cursor.Emit(OpCodes.Ldloc, player);
			cursor.Emit(OpCodes.Ldloc, fullscreen);
			cursor.EmitDelegate<Action<TeleportPylonInfo, Player, bool>>((pylon, localPlayer, wasFullscreen) =>
			{
				if (wasFullscreen && Main.netMode == NetmodeID.MultiplayerClient)
				{
					// 服务端可修改落点。只有与默认公式及晶塔类型都吻合的回包能确认本次请求。
					Vector2 destination = pylon.PositionInTiles.ToWorldCoordinates() - new Vector2(0f, localPlayer.HeightOffsetBoost);
					TrackMapTeleport(localPlayer, new MapTeleportTarget(destination, TeleportationStyleID.TeleportationPylon, (int)pylon.TypeOfPylon));
				}
			});
			cursor.Emit(OpCodes.Ldloc, player);
		}
		else
			Mod.Logger.Warn($"Could not find the fullscreen pylon request in {il.Method.FullName}.");
	}

	private void TrackMapTeleport(Player player, MapTeleportTarget target)
	{
		if (Main.netMode == NetmodeID.MultiplayerClient && player == Main.LocalPlayer &&
			ModContent.GetInstance<InfiniteWorldSystem>().TryGetCurrentLayout(out ActiveWindow window))
		{
			// 客户端可在网络线程处理回包。完整发布玩家、布局、目标和样式。
			Interlocked.Exchange(ref _pendingMapTeleport, new MapTeleportRequest(window, player, target,
				Environment.TickCount64 + MapTeleportReplyTimeoutMs));
		}
	}

	private void PatchMapTeleportResponse(ILContext il)
	{
		ILCursor cursor = new(il);
		ILLabel[]? cases = null;
		bool found = cursor.TryGotoNext(MoveType.Before, i => i.MatchSwitch(out cases) && cases.Length == 3 &&
			cases[0].Target!.MatchLdsfld<Main>(nameof(Main.player)) && cases[1].Target!.MatchLdsfld<Main>(nameof(Main.npc)) &&
			cases[2].Target!.MatchLdsfld<Main>(nameof(Main.player)));
		if (found)
		{
			// TeleportEntity 的分支 0 是成功广播，分支 1/2 分别是 NPC 和客户端虫洞请求。
			Instruction[] apply = il.Body.Instructions.Skip(il.Body.Instructions.IndexOf(cases![0].Target!))
				.Where(i => i.OpCode != OpCodes.Nop).Take(7).ToArray();
			Instruction action = il.Body.Instructions.Take(cursor.Index).Last(i => i.OpCode != OpCodes.Nop);
			if (apply.Length == 7 && apply[1].MatchLdloc(out int player) && apply[2].MatchLdelemRef() &&
				apply[3].MatchLdloc(out int position) && apply[4].MatchLdloc(out int style) && apply[5].MatchLdloc(out int extraInfo) &&
				apply[6].MatchCallvirt<Player>(nameof(Player.Teleport)) &&
				cursor.TryGotoPrev(MoveType.Before, i => i.MatchBrfalse(out ILLabel? branch) && branch!.Target == action) &&
				il.Body.Instructions.Take(cursor.Index).Last(i => i.OpCode != OpCodes.Nop).MatchLdloc(out int useCurrentPosition))
			{
				VariableDefinition match = new(il.Import(typeof(MapTeleportRequest)));
				il.Body.Variables.Add(match);
				cursor.Goto(apply[0], MoveType.AfterLabel);
				cursor.Emit(OpCodes.Ldloc, il.Body.Variables[player]);
				cursor.Emit(OpCodes.Ldloc, il.Body.Variables[position]);
				cursor.Emit(OpCodes.Ldloc, il.Body.Variables[style]);
				cursor.Emit(OpCodes.Ldloc, il.Body.Variables[extraInfo]);
				cursor.Emit(OpCodes.Ldloc, il.Body.Variables[useCurrentPosition]);
				cursor.EmitDelegate<Func<int, Vector2, int, int, int, MapTeleportRequest?>>(TakeMapTeleportResponse);
				cursor.Emit(OpCodes.Stloc, match);
				cursor.Goto(apply[6], MoveType.After);
				cursor.Emit(OpCodes.Ldloc, match);
				cursor.EmitDelegate<Action<MapTeleportRequest?>>(request =>
				{
					if (request != null && ModContent.GetInstance<InfiniteWorldSystem>().TryGetCurrentLayout(out ActiveWindow window) &&
						ReferenceEquals(request.Window, window) && request.Player.position == request.Target.Position)
					{
						Main.SetCameraLerp(0f, 0);
					}
				});
			}
			else
				found = false;
		}
		if (!found)
			Mod.Logger.Warn("Could not find the successful TeleportEntity branch. Multiplayer map camera transitions will be unchanged.");
	}

	private MapTeleportRequest? TakeMapTeleportResponse(int index, Vector2 target, int style, int extraInfo, int useCurrentPosition)
	{
		MapTeleportRequest? matched = null;
		if (Main.netMode == NetmodeID.MultiplayerClient && index == Main.myPlayer)
		{
			MapTeleportRequest? request = Interlocked.Exchange(ref _pendingMapTeleport, null);
			if (request != null && request.Player == Main.LocalPlayer && useCurrentPosition == 0 &&
				Environment.TickCount64 < request.ExpiresAt && request.Target == new MapTeleportTarget(target, style, extraInfo))
			{
				matched = request;
			}
		}
		return matched;
	}
}
