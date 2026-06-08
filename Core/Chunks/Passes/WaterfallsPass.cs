using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Waterfalls" (order #47).
/// Waterfall generation
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class WaterfallsPass : ChunkGenPass
{
	public WaterfallsPass() : base("Waterfalls", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Waterfalls" for infinite world
	}
}