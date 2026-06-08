using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Piles" (order #70).
/// Bone/relic/stone piles
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class PilesPass : ChunkGenPass
{
	public PilesPass() : base("Piles", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Piles" for infinite world
	}
}