using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Flowers" (order #83).
/// Flower generation
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class FlowersPass : ChunkGenPass
{
	public FlowersPass() : base("Flowers", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Flowers" for infinite world
	}
}