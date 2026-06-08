using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Wet Jungle" (order #38).
/// Jungle water fill
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class WetJunglePass : ChunkGenPass
{
	public WetJunglePass() : base("Wet Jungle", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Wet Jungle" for infinite world
	}
}