using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Water Chests" (order #55).
/// Water chests
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class WaterChestsPass : ChunkGenPass
{
	public WaterChestsPass() : base("Water Chests", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Water Chests" for infinite world
	}
}