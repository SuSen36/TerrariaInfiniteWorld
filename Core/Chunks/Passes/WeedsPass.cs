using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Weeds" (order #79).
/// Weed generation
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class WeedsPass : ChunkGenPass
{
	public WeedsPass() : base("Weeds", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Weeds" for infinite world
	}
}