using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Reset" (order #1).
/// Init world gen state ore tiers evil type
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class ResetPass : ChunkGenPass
{
	public ResetPass() : base("Reset", 1.0f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Reset" for infinite world
	}
}