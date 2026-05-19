using System.IO;
using Terraria.ModLoader;
using TerrariaInfiniteWorld.Systems;

namespace TerrariaInfiniteWorld;

/// <summary>
/// Terraria 无限世界模组入口。转发 Mod.Call 至特征 API，转发网络包至通信工具类。
/// </summary>
public sealed class TerrariaInfiniteWorld : Mod
{
	/// <summary>处理来自其他模组的 Mod.Call 请求。</summary>
	public override object Call(params object[] args)
	{
		return InfiniteWorldFeatureApi.HandleCall(args);
	}

	public override void HandlePacket(BinaryReader reader, int whoAmI)
	{
		InfiniteWorldNet.HandlePacket(reader, whoAmI);
	}
}
