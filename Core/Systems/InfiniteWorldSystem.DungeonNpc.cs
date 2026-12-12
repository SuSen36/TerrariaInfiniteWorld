using System;
using System.Collections.Generic;
using System.Reflection;
using Microsoft.Xna.Framework;
using Mono.Cecil;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Systems;

public sealed partial class InfiniteWorldSystem
{
	private readonly HashSet<GlobalTilePosition> _visitedDungeonEntrances = new();
	private readonly List<GlobalTilePosition> _visibleDungeonEntrances = new();
	private ActiveWindow? _dungeonNpcEntranceWindow;
	private bool _dungeonNpcHooksRegistered;

	private readonly record struct DungeonOldManSlot(int Index, int Rank, bool HasHome, bool Relocate);

	private void RegisterDungeonNpcHooks()
	{
		if (!_dungeonNpcHooksRegistered)
		{
			_dungeonNpcHooksRegistered = true;
			MethodInfo? spawn = typeof(Main).GetMethod("UpdateTime_SpawnTownNPCs", BindingFlags.NonPublic | BindingFlags.Static);
			if (spawn != null)
				MonoModHooks.Modify(spawn, PatchDungeonNpcRespawn);
			else
				Mod.Logger.Warn("Could not hook Main.UpdateTime_SpawnTownNPCs for the infinite world Old Man.");

			MethodInfo? ai = typeof(NPC).GetMethod("AI_007_TownEntities", BindingFlags.NonPublic | BindingFlags.Instance);
			if (ai != null)
				MonoModHooks.Modify(ai, PatchDungeonNpcHome);
			else
				Mod.Logger.Warn("Could not hook NPC.AI_007_TownEntities for the infinite world Old Man.");

			MethodInfo? boss = typeof(NPC).GetMethod(nameof(NPC.SpawnSkeletron), new[] { typeof(int) });
			if (boss != null)
				MonoModHooks.Modify(boss, PatchDungeonBossSource);
			else
				Mod.Logger.Warn("Could not hook NPC.SpawnSkeletron for multiple dungeon entrances.");
		}
	}

	private void PatchDungeonNpcRespawn(ILContext il)
	{
		ILCursor cursor = new(il);
		ILLabel afterOldMan = null!;
		if (cursor.TryGotoNext(MoveType.AfterLabel,
			i => i.MatchLdsfld<NPC>(nameof(NPC.downedBoss3)), i => i.MatchBrtrue(out afterOldMan),
			i => i.MatchLdloc(out _), i => i.MatchBrtrue(out ILLabel existingOldMan) && existingOldMan.Target == afterOldMan.Target,
			i => i.MatchCall<NPC>("GetSpawnSourceForTownSpawn"),
			i => i.MatchLdsfld<Main>(nameof(Main.dungeonX)), i => i.MatchLdcI4(16), i => i.MatchMul(),
			i => i.MatchLdcI4(8), i => i.MatchAdd(),
			i => i.MatchLdsfld<Main>(nameof(Main.dungeonY)), i => i.MatchLdcI4(16), i => i.MatchMul(),
			i => i.MatchLdcI4(NPCID.OldMan)))
		{
			// 此处仍受原版城镇刷新计时控制，但每个入口独立判断是否已有老人。
			cursor.EmitDelegate<Func<bool>>(() =>
			{
				bool infinite = IsInfiniteWorld;
				if (infinite && _window is ActiveWindow window && Main.netMode != NetmodeID.MultiplayerClient && !NPC.downedBoss3)
					RefreshDungeonOldMen(window, reconcile: false);
				return infinite;
			});
			cursor.Emit(OpCodes.Brtrue, afterOldMan);
		}
		else
			Mod.Logger.Warn("Could not locate the Old Man respawn branch in Main.UpdateTime_SpawnTownNPCs.");
	}

	private void PatchDungeonNpcHome(ILContext il)
	{
		ILCursor cursor = new(il);
		if (cursor.TryGotoNext(MoveType.AfterLabel,
			i => i.MatchLdarg(0), i => i.MatchLdfld<NPC>(nameof(NPC.type)), i => i.MatchLdcI4(NPCID.OldMan), i => i.MatchBneUn(out _),
			i => i.MatchLdsfld<Main>(nameof(Main.netMode)), i => i.MatchLdcI4(NetmodeID.MultiplayerClient), i => i.MatchBeq(out _),
			i => i.MatchLdarg(0), i => i.MatchLdcI4(0),
			i => i.MatchLdsfld<Main>(nameof(Main.dungeonX)), i => i.MatchLdsfld<Main>(nameof(Main.dungeonY)),
			i => i.MatchCall<NPC>("UpdateHomeTileState"), i => i.MatchLdsfld<NPC>(nameof(NPC.downedBoss3))))
		{
			cursor.Index += 7;
			Instruction update = cursor.Next.Next.Next.Next.Next;
			MethodReference updateHome = (MethodReference)update.Operand;
			ILLabel checkBoss = il.DefineLabel(update.Next);
			VariableDefinition maybeHome = new(il.Import(typeof(Point?)));
			VariableDefinition localHome = new(il.Import(typeof(Point)));
			il.Body.Variables.Add(maybeHome);
			il.Body.Variables.Add(localHome);
			cursor.RemoveRange(5);
			cursor.Emit(OpCodes.Ldarg_0);
			cursor.EmitDelegate<Func<NPC, Point?>>(GetDungeonOldManHome);
			cursor.Emit(OpCodes.Stloc, maybeHome);
			cursor.Emit(OpCodes.Ldloca, maybeHome);
			cursor.Emit(OpCodes.Call, typeof(Point?).GetProperty(nameof(Nullable<Point>.HasValue))!.GetMethod!);
			cursor.Emit(OpCodes.Brfalse, checkBoss);
			cursor.Emit(OpCodes.Ldloca, maybeHome);
			cursor.Emit(OpCodes.Call, typeof(Point?).GetMethod(nameof(Nullable<Point>.GetValueOrDefault), Type.EmptyTypes)!);
			cursor.Emit(OpCodes.Stloc, localHome);
			cursor.Emit(OpCodes.Ldarg_0);
			cursor.Emit(OpCodes.Ldc_I4_0);
			cursor.Emit(OpCodes.Ldloca, localHome);
			cursor.Emit(OpCodes.Ldfld, typeof(Point).GetField(nameof(Point.X))!);
			cursor.Emit(OpCodes.Ldloca, localHome);
			cursor.Emit(OpCodes.Ldfld, typeof(Point).GetField(nameof(Point.Y))!);
			cursor.Emit(OpCodes.Call, updateHome);
		}
		else
			Mod.Logger.Warn("Could not locate the Old Man home update in NPC.AI_007_TownEntities.");
	}

	private Point? GetDungeonOldManHome(NPC npc)
	{
		Point? point = null;
		if (!IsInfiniteWorld)
			point = new Point(Main.dungeonX, Main.dungeonY);
		else if (_window is ActiveWindow window && window == _dungeonNpcEntranceWindow)
		{
			(int index, _) = FindDungeonOldManEntrance(npc, window);
			if (index >= 0)
			{
				GlobalTilePosition entrance = _visibleDungeonEntrances[index];
				point = new Point(window.ToLocalX(entrance.X), entrance.Y);
				// 原版同步 NPCHome 时会读取全局家坐标。
				if (npc.TryGetGlobalNPC(out InfiniteWorldTownNpcHome home))
					home.SetTruth(false, entrance.X, entrance.Y);
			}
		}
		return point;
	}

	private (int Index, bool InArea) FindDungeonOldManEntrance(NPC npc, ActiveWindow window)
	{
		GlobalTilePosition? home = null;
		if (npc.TryGetGlobalNPC(out InfiniteWorldTownNpcHome global) && global.TryGetTruth(out bool homeless, out long homeX, out int homeY) && !homeless)
			home = new GlobalTilePosition(homeX, homeY);
		else if (!npc.homeless && window.ContainsLocal(npc.homeTileX, npc.homeTileY))
			home = new GlobalTilePosition(window.ToGlobalX(npc.homeTileX), npc.homeTileY);

		int tileX = (int)MathF.Floor(npc.Center.X / 16f);
		bool positionMapped = window.TryGetLocalSegment(tileX, out int start, out int end);
		long region = positionMapped ? ChunkGeometry.FloorDiv(window.ToGlobalX(tileX), Main.maxTilesX) : 0;
		int homeIndex = -1;
		int positionIndex = -1;
		for (int i = 0; i < _visibleDungeonEntrances.Count; i++)
		{
			GlobalTilePosition entrance = _visibleDungeonEntrances[i];
			if (home == entrance)
				homeIndex = i;
			int entranceX = window.ToLocalX(entrance.X);
			if (positionMapped && entranceX >= start && entranceX < end && ChunkGeometry.FloorDiv(entrance.X, Main.maxTilesX) == region)
				positionIndex = i;
		}
		// 旧 AI 可能把另一个区的老人错误地登记到默认入口。
		return positionIndex >= 0 ? (positionIndex, true) : (_dungeonRecovery == null ? homeIndex : -1, false);
	}

	private void ReconcileDungeonOldMan()
	{
		if (IsInfiniteWorld && _window is ActiveWindow window && Main.netMode != NetmodeID.MultiplayerClient && !NPC.downedBoss3)
			RefreshDungeonOldMen(window, reconcile: true);
	}

	private void RefreshDungeonOldMen(ActiveWindow window, bool reconcile)
	{
		CollectVisibleDungeonEntrances(_visibleDungeonEntrances);
		_dungeonNpcEntranceWindow = window;
		DungeonOldManSlot?[] occupants = new DungeonOldManSlot?[_visibleDungeonEntrances.Count];
		float wanderRange = Math.Max(NPC.sWidth / 2 + NPC.safeRangeX, NPC.sHeight / 2 + NPC.safeRangeY);
		for (int i = 0; i < Main.maxNPCs; i++)
		{
			NPC npc = Main.npc[i];
			if (npc == null || !npc.active || npc.type != NPCID.OldMan)
				continue;

			(int index, bool inArea) = FindDungeonOldManEntrance(npc, window);
			if (index < 0)
			{
				if (reconcile && _dungeonRecovery == null)
					RemoveIdleOldMan(i);
				continue;
			}

			GlobalTilePosition entrance = _visibleDungeonEntrances[index];
			int localX = window.ToLocalX(entrance.X);
			bool hasHome = !npc.homeless && npc.homeTileX == localX && npc.homeTileY == entrance.Y;
			Vector2 feet = new(localX * 16 + 8, entrance.Y * 16);
			bool relocate = !inArea || (!hasHome && Vector2.DistanceSquared(npc.Center, feet) > wanderRange * wanderRange);
			int rank = npc.ai[3] == 1f ? 3 : relocate ? 0 : hasHome ? 2 : 1;
			DungeonOldManSlot? previous = occupants[index];
			if (previous is null || rank > previous.Value.Rank)
				occupants[index] = new DungeonOldManSlot(i, rank, hasHome, relocate);

			if (reconcile && previous is DungeonOldManSlot duplicate)
				RemoveIdleOldMan(rank > duplicate.Rank ? duplicate.Index : i);
		}

		bool canSpawn = _visibleDungeonEntrances.Count > 0 && !NPC.AnyNPCs(NPCID.SkeletronHead);
		for (int i = 0; i < _visibleDungeonEntrances.Count; i++)
		{
			GlobalTilePosition entrance = _visibleDungeonEntrances[i];
			if (occupants[i] is DungeonOldManSlot occupant)
			{
				_visitedDungeonEntrances.Add(entrance);
				if (reconcile && occupant.Rank != 3 && (!occupant.HasHome || occupant.Relocate))
				{
					if (occupant.Relocate)
					{
						NPC npc = Main.npc[occupant.Index];
						MarkDungeonOldManPositionDirty(npc);
						npc.position = new Vector2(window.ToLocalX(entrance.X) * 16 + 8 - npc.width / 2, entrance.Y * 16 - npc.height);
						npc.oldPosition = npc.position;
						npc.velocity = Vector2.Zero;
					}
					SetDungeonOldManHome(occupant.Index, entrance);
				}
			}
			else if (canSpawn && (!reconcile || !_visitedDungeonEntrances.Contains(entrance)))
			{
				int slot = NPC.NewNPC(Entity.GetSource_TownSpawn(), window.ToLocalX(entrance.X) * 16 + 8, entrance.Y * 16, NPCID.OldMan);
				if (slot < Main.maxNPCs)
				{
					_visitedDungeonEntrances.Add(entrance);
					SetDungeonOldManHome(slot, entrance);
				}
			}
		}
	}

	private void RemoveIdleOldMan(int slot)
	{
		NPC npc = Main.npc[slot];
		if (npc.ai[3] != 1f)
		{
			MarkDungeonOldManPositionDirty(npc);
			npc.active = false;
			if (Main.netMode == NetmodeID.Server)
				NetMessage.SendData(MessageID.SyncNPC, number: slot);
		}
	}

	private void MarkDungeonOldManPositionDirty(NPC npc)
	{
		// 持久化按 NPC 左上角归属区块，迁移还要清理原区块内的旧记录。
		int tileX = (int)(npc.position.X / 16f);
		int tileY = (int)(npc.position.Y / 16f);
		if (_window is ActiveWindow window && window.ContainsLocal(tileX, tileY))
		{
			ChunkCoord chunk = _geometry.GetChunkCoord(window.ToGlobalX(tileX), tileY);
			_dirtyChunks.MarkDirty(chunk);
		}
	}

	private void SetDungeonOldManHome(int slot, GlobalTilePosition entrance)
	{
		NPC npc = Main.npc[slot];
		npc.homeless = false;
		npc.homeTileX = _window!.ToLocalX(entrance.X);
		npc.homeTileY = entrance.Y;
		MarkDungeonOldManPositionDirty(npc);
		npc.netUpdate = true;
		if (npc.TryGetGlobalNPC(out InfiniteWorldTownNpcHome home))
		{
			home.SetTruth(false, entrance.X, entrance.Y);
			if (Main.netMode == NetmodeID.Server)
			{
				// SyncNPC 不传家坐标。布局发给客户端后再发送全局 home。
				Main.QueueMainThreadAction(() =>
				{
					if (Main.netMode == NetmodeID.Server && npc.active && npc.type == NPCID.OldMan && Main.npc[slot] == npc &&
						npc.TryGetGlobalNPC(out InfiniteWorldTownNpcHome currentHome) && currentHome == home &&
						currentHome.TryGetTruth(out bool homeless, out long x, out int y) && !homeless)
					{
						NetMessage.SendData(MessageID.SyncNPC, number: slot);
						InfiniteWorldNet.SendTownNpcHomeTruth(slot, false, x, y);
					}
				});
			}
		}
	}

	private void PatchDungeonBossSource(ILContext il)
	{
		ILCursor cursor = new(il);
		int slot = 0;
		ILLabel nextNpc = null!;
		if (cursor.TryGotoNext(MoveType.AfterLabel,
			i => i.MatchLdsfld<Main>(nameof(Main.npc)), i => i.MatchLdloc(out slot), i => i.OpCode == OpCodes.Ldelem_Ref,
			i => i.MatchLdfld<Entity>(nameof(Entity.active)), i => i.MatchBrfalse(out nextNpc),
			i => i.MatchLdsfld<Main>(nameof(Main.npc)), i => i.MatchLdloc(slot), i => i.OpCode == OpCodes.Ldelem_Ref,
			i => i.MatchLdfld<NPC>(nameof(NPC.type)), i => i.MatchLdcI4(NPCID.OldMan), i => i.MatchBneUn(out _)))
		{
			VariableDefinition summoner = new(il.Import(typeof(int)));
			il.Body.Variables.Add(summoner);
			cursor.Index += 5;
			cursor.Emit(OpCodes.Ldloc, summoner);
			cursor.Emit(OpCodes.Ldloc, il.Body.Variables[slot]);
			cursor.EmitDelegate<Func<int, int, bool>>(static (selected, candidate) => selected >= 0 && selected != candidate);
			cursor.Emit(OpCodes.Brtrue, nextNpc);
			cursor.Index = 0;
			cursor.Emit(OpCodes.Ldarg_0);
			cursor.EmitDelegate<Func<int, int>>(FindDungeonSkeletronSummoner);
			cursor.Emit(OpCodes.Stloc, summoner);
		}
		else
			Mod.Logger.Warn("Could not locate the Old Man source in NPC.SpawnSkeletron.");
	}

	private int FindDungeonSkeletronSummoner(int target)
	{
		int selected = -1;
		if (IsInfiniteWorld && !NPC.downedBoss3 && Main.netMode != NetmodeID.MultiplayerClient && (uint)target < Main.maxPlayers && Main.player[target] is Player player)
		{
			float nearest = float.PositiveInfinity;
			for (int i = 0; i < Main.maxNPCs; i++)
			{
				NPC npc = Main.npc[i];
				if (npc == null || !npc.active || npc.type != NPCID.OldMan)
					continue;
				if (i == player.talkNPC)
				{
					selected = i;
					break;
				}
				float distance = Vector2.DistanceSquared(npc.Center, player.Center);
				if (distance < nearest)
				{
					selected = i;
					nearest = distance;
				}
			}
		}
		return selected;
	}
}
