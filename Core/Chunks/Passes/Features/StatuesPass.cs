using TerrariaInfiniteWorld.Core.Biomes;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// Placeholder Pass: vanilla "Statues" (order #51).
/// Statue placement
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class StatuesPass : StructurePass
{
	public StatuesPass() : base("Statues", StructureType.Statue, 10, 1.0f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Statues" for infinite world
	}
}
