using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Gems" (order #28).
/// Gem generation
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class GemsPass : ChunkGenPass
{
	public GemsPass() : base("Gems", 1.0f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Gems" for infinite world
	}
}