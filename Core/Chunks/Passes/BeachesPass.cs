using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Beaches" (order #27).
/// Beach decoration sand shells seaweed
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class BeachesPass : ChunkGenPass
{
	public BeachesPass() : base("Beaches", 1.0f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Beaches" for infinite world
	}
}