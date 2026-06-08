using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Moss" (order #58).
/// Moss generation
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class MossPass : ChunkGenPass
{
	public MossPass() : base("Moss", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Moss" for infinite world
	}
}