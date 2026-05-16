using System.IO;
using Terraria.ModLoader;
using TerrariaInfiniteWorld.Systems;

namespace TerrariaInfiniteWorld;

public sealed class TerrariaInfiniteWorld : Mod
{
	public override object Call(params object[] args)
	{
		return InfiniteWorldFeatureApi.HandleCall(args);
	}

	public override void HandlePacket(BinaryReader reader, int whoAmI)
	{
		InfiniteWorldNet.HandlePacket(reader, whoAmI);
	}
}
