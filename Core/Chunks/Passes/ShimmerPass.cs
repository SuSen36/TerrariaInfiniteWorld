using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Shimmer" (order #31).
/// Shimmer pool generation
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class ShimmerPass : ChunkGenPass
{
	public ShimmerPass() : base("Shimmer", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Shimmer" for infinite world
	}
}