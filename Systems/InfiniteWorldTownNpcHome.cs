using System;
using System.Reflection;
using MonoMod.RuntimeDetour.HookGen;
using Terraria;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;

namespace TerrariaInfiniteWorld.Systems;

public sealed class InfiniteWorldTownNpcHome : GlobalNPC
{
	private bool _truthInitialized;
	private bool _homelessTruth;
	private bool _hasHomeTruth;
	private long _homeGlobalX;
	private int _homeTileY;

	public override bool InstancePerEntity => true;

	public override bool AppliesToEntity(NPC entity, bool lateInstantiation)
	{
		return entity.townNPC;
	}

	public void SetTruth(bool homeless, long homeGlobalX, int homeTileY)
	{
		_truthInitialized = true;
		_homelessTruth = homeless;
		if (homeless || homeGlobalX < 0L || homeTileY < 0)
		{
			_hasHomeTruth = false;
			_homeGlobalX = -1L;
			_homeTileY = -1;
			return;
		}

		_hasHomeTruth = true;
		_homeGlobalX = homeGlobalX;
		_homeTileY = homeTileY;
	}

	public void SetTruthFromLocal(bool homeless, int localHomeX, int homeTileY, long originX)
	{
		SetTruth(homeless, !homeless && localHomeX >= 0 ? originX + localHomeX : -1L, homeTileY);
	}

	public bool TryGetTruth(out bool homeless, out long homeGlobalX, out int homeTileY)
	{
		homeless = _homelessTruth;
		homeGlobalX = _hasHomeTruth ? _homeGlobalX : -1L;
		homeTileY = _hasHomeTruth ? _homeTileY : -1;
		return _truthInitialized;
	}

	internal void EnsureInitializedFromCurrentLocal(NPC npc, long originX)
	{
		if (!_truthInitialized)
		{
			SetTruthFromLocal(npc.homeless, npc.homeTileX, npc.homeTileY, originX);
		}
	}

	internal void SyncTruthFromCurrentLocalIfNeeded(NPC npc, InfiniteWorldWindowSyncState state)
	{
		EnsureInitializedFromCurrentLocal(npc, state.OriginX);
		if (npc.homeless)
		{
			if (!WorldGen.TownManager.HasRoomQuick(npc.type))
			{
				SetTruth(homeless: true, -1L, -1);
			}

			return;
		}

		if (npc.homeTileX >= 0 && npc.homeTileX < state.Width && npc.homeTileY >= 0 && npc.homeTileY < state.Height)
		{
			SetTruth(homeless: false, state.OriginX + npc.homeTileX, npc.homeTileY);
		}
	}

	internal void ApplyCurrentProjection(NPC npc, InfiniteWorldWindowSyncState state)
	{
		EnsureInitializedFromCurrentLocal(npc, state.OriginX);
		ApplyProjectedHome(npc, state.OriginX, state.Width, state.Height);
	}

	internal void ApplyProjectedHome(NPC npc, long originX, int width, int height)
	{
		if (_hasHomeTruth && !_homelessTruth && _homeTileY >= 0 && _homeTileY < height && _homeGlobalX >= originX && _homeGlobalX < originX + width)
		{
			npc.homeless = false;
			npc.homeTileX = (int)(_homeGlobalX - originX);
			npc.homeTileY = _homeTileY;
			return;
		}

		npc.homeless = true;
		npc.homeTileX = Utils.Clamp((int)((npc.position.X + npc.width * 0.5f) / 16f), 0, width - 1);
		npc.homeTileY = -1;
	}

	public override bool PreAI(NPC npc)
	{
		InfiniteWorldSystem system = ModContent.GetInstance<InfiniteWorldSystem>();
		if (!system.IsInfiniteWorld || !system.TryGetWindowState(out InfiniteWorldWindowSyncState state, refreshBoundaryCoverage: false))
		{
			return true;
		}

		SyncTruthFromCurrentLocalIfNeeded(npc, state);
		ApplyCurrentProjection(npc, state);
		return true;
	}
}

public sealed class InfiniteWorldTownNpcHomeSystem : ModSystem
{
	private delegate void SendDataOrig(int msgType, int remoteClient, int ignoreClient, NetworkText text, int number, float number2, float number3, float number4, int number5, int number6, int number7);
	private delegate void SendDataHook(SendDataOrig orig, int msgType, int remoteClient, int ignoreClient, NetworkText text, int number, float number2, float number3, float number4, int number5, int number6, int number7);
	private delegate void GetDataOrig(MessageBuffer self, int start, int length, out int messageType);
	private delegate void GetDataHook(GetDataOrig orig, MessageBuffer self, int start, int length, out int messageType);

	public override void Load()
	{
		MethodInfo sendData = typeof(NetMessage).GetMethod(nameof(NetMessage.SendData), BindingFlags.Public | BindingFlags.Static);
		if (sendData != null)
		{
			MonoModHooks.Add(sendData, new SendDataHook(SendDataDetour));
		}

		MethodInfo getData = typeof(MessageBuffer).GetMethod(nameof(MessageBuffer.GetData), BindingFlags.Public | BindingFlags.Instance);
		if (getData != null)
		{
			MonoModHooks.Add(getData, new GetDataHook(GetDataDetour));
		}
	}

	private static void SendDataDetour(SendDataOrig orig, int msgType, int remoteClient, int ignoreClient, NetworkText text, int number, float number2, float number3, float number4, int number5, int number6, int number7)
	{
		InfiniteWorldSystem system = ModContent.GetInstance<InfiniteWorldSystem>();
		if (msgType == MessageID.NPCHome && Main.netMode == NetmodeID.Server && system.IsInfiniteWorld && number >= 0 && number < Main.maxNPCs)
		{
			NPC npc = Main.npc[number];
			if (npc != null && npc.active && npc.townNPC && npc.TryGetGlobalNPC(out InfiniteWorldTownNpcHome home) && system.TryGetWindowState(out InfiniteWorldWindowSyncState state, refreshBoundaryCoverage: false))
			{
				home.EnsureInitializedFromCurrentLocal(npc, state.OriginX);
				if (home.TryGetTruth(out bool homeless, out long homeGlobalX, out int homeTileY))
				{
					short localHomeX = -1;
					short localHomeY = -1;
					byte householdStatus = 1;
					if (!homeless)
					{
						householdStatus = 2;
						if (homeGlobalX >= state.OriginX && homeGlobalX < state.OriginX + state.Width && homeTileY >= 0 && homeTileY < state.Height)
						{
							localHomeX = (short)(homeGlobalX - state.OriginX);
							localHomeY = (short)homeTileY;
						}
					}

					orig(msgType, remoteClient, ignoreClient, text, number, localHomeX, localHomeY, householdStatus, number5, number6, number7);
					if (!homeless && (localHomeX < 0 || localHomeY < 0))
					{
						InfiniteWorldNet.SendTownNpcHomeTruth(number, homeless, homeGlobalX, homeTileY, remoteClient, ignoreClient);
					}
					return;
				}
			}
		}

		orig(msgType, remoteClient, ignoreClient, text, number, number2, number3, number4, number5, number6, number7);
	}

	private static void GetDataDetour(GetDataOrig orig, MessageBuffer self, int start, int length, out int messageType)
	{
		orig(self, start, length, out messageType);

		InfiniteWorldSystem system = ModContent.GetInstance<InfiniteWorldSystem>();
		if (messageType != MessageID.NPCHome || Main.netMode != NetmodeID.MultiplayerClient || !system.IsInfiniteWorld)
		{
			return;
		}

		int npcId = System.BitConverter.ToInt16(self.readBuffer, start + 1);
		short localHomeX = System.BitConverter.ToInt16(self.readBuffer, start + 3);
		short localHomeY = System.BitConverter.ToInt16(self.readBuffer, start + 5);
		byte householdStatus = self.readBuffer[start + 7];
		if (npcId < 0 || npcId >= Main.maxNPCs)
		{
			return;
		}

		NPC npc = Main.npc[npcId];
		if (npc == null || !npc.active || !npc.townNPC || !npc.TryGetGlobalNPC(out InfiniteWorldTownNpcHome home) || !system.TryGetWindowState(out InfiniteWorldWindowSyncState state, refreshBoundaryCoverage: false))
		{
			return;
		}

		if (householdStatus == 1)
		{
			home.SetTruth(homeless: true, -1L, -1);
			home.ApplyCurrentProjection(npc, state);
			return;
		}

		if (householdStatus == 2 && localHomeX >= 0 && localHomeX < state.Width && localHomeY >= 0 && localHomeY < state.Height)
		{
			home.SetTruth(homeless: false, state.OriginX + localHomeX, localHomeY);
			home.ApplyCurrentProjection(npc, state);
			return;
		}

		if (home.TryGetTruth(out _, out _, out _))
		{
			home.ApplyCurrentProjection(npc, state);
		}
	}

	internal static void RefreshProjectedHomes()
	{
		InfiniteWorldSystem system = ModContent.GetInstance<InfiniteWorldSystem>();
		if (!system.IsInfiniteWorld || !system.TryGetWindowState(out InfiniteWorldWindowSyncState state, refreshBoundaryCoverage: false))
		{
			return;
		}

		for (int i = 0; i < Main.npc.Length; i++)
		{
			NPC npc = Main.npc[i];
			if (!npc.active || !npc.townNPC || !npc.TryGetGlobalNPC(out InfiniteWorldTownNpcHome home))
			{
				continue;
			}

			home.ApplyCurrentProjection(npc, state);
		}
	}
}
