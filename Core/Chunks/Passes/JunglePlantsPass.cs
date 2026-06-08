using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Jungle Plants" (order #81).
/// Jungle plants
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class JunglePlantsPass : ChunkGenPass
{
	public JunglePlantsPass() : base("Jungle Plants", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Jungle Plants" for infinite world
	}
}