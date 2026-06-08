using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Final Cleanup" (order #98).
/// Final cleanup
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class FinalCleanupPass : ChunkGenPass
{
	public FinalCleanupPass() : base("Final Cleanup", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Final Cleanup" for infinite world
	}
}