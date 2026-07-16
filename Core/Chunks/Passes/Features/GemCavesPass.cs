using TerrariaInfiniteWorld.Core.Biomes;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// Placeholder Pass: vanilla "Gem Caves" (order #57).
/// Gem cave generation
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class GemCavesPass : StructurePass
{
	public GemCavesPass() : base("Gem Caves", StructureType.GemCave, 20, 1.0f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Gem Caves" for infinite world
	}
}
