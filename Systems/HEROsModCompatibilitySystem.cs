using System;
using System.Reflection;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace TerrariaInfiniteWorld.Systems;

public sealed class HEROsModCompatibilitySystem : ModSystem
{
	private delegate void SendDataToServerOrig();
	private delegate void SendDataToServerHook(SendDataToServerOrig orig);

	public override void PostSetupContent()
	{
		if (!ModLoader.TryGetMod("HEROsMod", out Mod herosMod))
		{
			return;
		}

		Type? networkType = herosMod.Code.GetType("HEROsMod.HEROsModNetwork.Network");
		MethodInfo? sendDataToServer = networkType?.GetMethod("SendDataToServer", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
		if (sendDataToServer == null)
		{
			Mod.Logger.Warn("Could not hook HEROsMod Network.SendDataToServer; singleplayer packet guard is disabled.");
			return;
		}

		MonoModHooks.Add(sendDataToServer, new SendDataToServerHook(SendDataToServerDetour));
	}

	private static void SendDataToServerDetour(SendDataToServerOrig orig)
	{
		if (Main.netMode == NetmodeID.SinglePlayer)
		{
			return;
		}

		orig();
	}
}
