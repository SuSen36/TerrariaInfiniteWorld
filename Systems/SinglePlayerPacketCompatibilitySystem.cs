using System;
using System.Reflection;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace TerrariaInfiniteWorld.Systems;

public sealed class SinglePlayerPacketCompatibilitySystem : ModSystem
{
	private const byte ModPacketMessageId = 250;

	private static ConstructorInfo? _modPacketConstructor;

	private delegate ModPacket GetPacketOrig(Mod self, int capacity);
	private delegate ModPacket GetPacketHook(GetPacketOrig orig, Mod self, int capacity);
	private delegate void SendPacketOrig(ModPacket self, int toClient, int ignoreClient);
	private delegate void SendPacketHook(SendPacketOrig orig, ModPacket self, int toClient, int ignoreClient);

	public override void Load()
	{
		MethodInfo? getPacket = typeof(Mod).GetMethod(nameof(Mod.GetPacket), BindingFlags.Public | BindingFlags.Instance);
		MethodInfo? sendPacket = typeof(ModPacket).GetMethod(nameof(ModPacket.Send), BindingFlags.Public | BindingFlags.Instance);
		_modPacketConstructor = typeof(ModPacket).GetConstructor(BindingFlags.NonPublic | BindingFlags.Instance, null, new[] { typeof(byte), typeof(int) }, null);
		if (getPacket == null || sendPacket == null || _modPacketConstructor == null)
		{
			Mod.Logger.Warn("Could not hook tModLoader packet APIs; singleplayer packet compatibility is disabled.");
			return;
		}

		MonoModHooks.Add(getPacket, new GetPacketHook(GetPacketDetour));
		MonoModHooks.Add(sendPacket, new SendPacketHook(SendPacketDetour));
	}

	private static ModPacket GetPacketDetour(GetPacketOrig orig, Mod self, int capacity)
	{
		if (Main.netMode != NetmodeID.SinglePlayer)
		{
			return orig(self, capacity);
		}

		return CreateSinglePlayerPacket(capacity);
	}

	private static void SendPacketDetour(SendPacketOrig orig, ModPacket self, int toClient, int ignoreClient)
	{
		if (Main.netMode == NetmodeID.SinglePlayer)
		{
			return;
		}

		orig(self, toClient, ignoreClient);
	}

	private static ModPacket CreateSinglePlayerPacket(int capacity)
	{
		return (ModPacket)_modPacketConstructor!.Invoke(new object[] { ModPacketMessageId, capacity + 5 });
	}
}
