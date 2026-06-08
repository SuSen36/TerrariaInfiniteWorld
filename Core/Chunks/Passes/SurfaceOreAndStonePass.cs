using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Surface Ore and Stone" (order #67).
/// Surface ore and stone
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class SurfaceOreAndStonePass : ChunkGenPass
{
	public SurfaceOreAndStonePass() : base("Surface Ore and Stone", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Surface Ore and Stone" for infinite world
	}
}