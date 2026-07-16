namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Cleanup;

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
