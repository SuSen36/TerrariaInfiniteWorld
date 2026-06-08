using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Lakes" (order #23).
/// Surface/underground lakes
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class LakesPass : ChunkGenPass
{
	public LakesPass() : base("Lakes", 1.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Lakes" for infinite world
	}
}