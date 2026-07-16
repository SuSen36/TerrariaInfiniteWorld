using TerrariaInfiniteWorld.Core.Biomes;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;

/// <summary>
/// Placeholder Pass: vanilla "Temple" (order #59).
/// Temple brick wall sealing
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class TemplePass : StructurePass
{
	public TemplePass() : base("Temple", StructureType.JungleTemple, 95, 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Temple" for infinite world
	}
}
