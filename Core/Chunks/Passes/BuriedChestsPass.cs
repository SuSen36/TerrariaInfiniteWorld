using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Buried Chests" (order #52).
/// Underground chests
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class BuriedChestsPass : ChunkGenPass
{
	public BuriedChestsPass() : base("Buried Chests", 1.0f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Buried Chests" for infinite world
	}
}