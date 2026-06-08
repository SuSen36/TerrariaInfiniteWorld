using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Create Ocean Caves" (order #30).
/// Ocean cave generation
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class OceanCavesPass : ChunkGenPass
{
	public OceanCavesPass() : base("Create Ocean Caves", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Create Ocean Caves" for infinite world
	}
}