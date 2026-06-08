using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Random Gems" (order #86).
/// Random gem generation
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class RandomGemsPass : ChunkGenPass
{
	public RandomGemsPass() : base("Random Gems", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Random Gems" for infinite world
	}
}