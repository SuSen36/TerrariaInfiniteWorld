using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Glowing Mushrooms and Jungle Plants" (order #80).
/// Glowing mushrooms + jungle plants
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class GlowingMushroomsPass : ChunkGenPass
{
	public GlowingMushroomsPass() : base("Glowing Mushrooms and Jungle Plants", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Glowing Mushrooms and Jungle Plants" for infinite world
	}
}