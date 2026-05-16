using System;
using Terraria.ModLoader;
using TerrariaInfiniteWorld.Core.WorldFeatures;

namespace TerrariaInfiniteWorld.Systems;

internal static class InfiniteWorldFeatureApi
{
	public static object HandleCall(object[] args)
	{
		if (args.Length == 0 || args[0] is not string command)
		{
			throw new ArgumentException("Expected a TerrariaInfiniteWorld feature API command string.", nameof(args));
		}

		InfiniteWorldSystem system = ModContent.GetInstance<InfiniteWorldSystem>();
		return command switch
		{
			"RegisterGlobalWorldFeature" => Register(system, args),
			"RemoveGlobalWorldFeature" => Remove(system, args),
			"GetGlobalWorldFeatures" => system.GetGlobalWorldFeatures(),
			_ => throw new ArgumentException($"Unknown TerrariaInfiniteWorld feature API command '{command}'.", nameof(args))
		};
	}

	private static bool Register(InfiniteWorldSystem system, object[] args)
	{
		if (args.Length < 2 || args[1] is not GlobalWorldFeature feature)
		{
			throw new ArgumentException("RegisterGlobalWorldFeature expects a GlobalWorldFeature argument.", nameof(args));
		}

		return system.RegisterGlobalWorldFeature(feature);
	}

	private static bool Remove(InfiniteWorldSystem system, object[] args)
	{
		if (args.Length < 2 || args[1] is not string id)
		{
			throw new ArgumentException("RemoveGlobalWorldFeature expects a feature id string.", nameof(args));
		}

		return system.RemoveGlobalWorldFeature(id);
	}
}
