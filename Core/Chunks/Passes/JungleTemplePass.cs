using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// 结构 Pass: vanilla "Jungle Temple" (order #39)。
/// 丛林神庙结构。
/// </summary>
public sealed class JungleTemplePass : StructurePass
{
	public JungleTemplePass() : base("Jungle Temple", StructureType.JungleTemple, priority: 90, 1.5)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Jungle Temple" for infinite world
	}
}