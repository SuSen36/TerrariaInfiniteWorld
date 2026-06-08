using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Quick Cleanup" (order #63).
/// Quick cleanup remove floating sand/dirt
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class QuickCleanupPass : ChunkGenPass
{
	public QuickCleanupPass() : base("Quick Cleanup", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Quick Cleanup" for infinite world
	}
}