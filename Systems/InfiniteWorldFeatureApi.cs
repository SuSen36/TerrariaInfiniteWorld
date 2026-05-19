using System;
using Terraria.ModLoader;
using TerrariaInfiniteWorld.Core.Segments;
using TerrariaInfiniteWorld.Core.WorldFeatures;

namespace TerrariaInfiniteWorld.Systems;

/// <summary>
/// Mod.Call API 入口。供外部模组通过字符串命令注册/移除世界特征或设置邪恶提供者。
/// </summary>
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
			"SetEvilProvider" => SetEvil(system, args),
			"GetEvilProvider" => system.GetEvilProvider()!,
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

	private static bool SetEvil(InfiniteWorldSystem system, object[] args)
	{
		if (args.Length < 2 || args[1] is not IVanillaSegmentEvilProvider provider)
		{
			throw new ArgumentException("SetEvilProvider expects an IVanillaSegmentEvilProvider argument.", nameof(args));
		}

		return system.SetEvilProvider(provider);
	}
}
