using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Place Fallen Log" (order #68).
/// Fallen log placement
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class PlaceFallenLogPass : ChunkGenPass
{
	public PlaceFallenLogPass() : base("Place Fallen Log", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Place Fallen Log" for infinite world
	}
}