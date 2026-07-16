using TerrariaInfiniteWorld.Core.Biomes;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// Placeholder Pass: vanilla "Spider Caves" (order #56).
/// Spider cave generation
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class SpiderCavesPass : StructurePass
{
	public SpiderCavesPass() : base("Spider Caves", StructureType.SpiderCave, 30, 1.0f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Spider Caves" for infinite world
	}
}
