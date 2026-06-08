using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Clean Up Dirt" (order #32).
/// Clean up isolated dirt blocks
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class CleanUpDirtPass : ChunkGenPass
{
	public CleanUpDirtPass() : base("Clean Up Dirt", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Clean Up Dirt" for infinite world
	}
}