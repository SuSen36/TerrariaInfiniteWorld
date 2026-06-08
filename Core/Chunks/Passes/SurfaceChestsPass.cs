using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Surface Chests" (order #53).
/// Surface chests
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class SurfaceChestsPass : ChunkGenPass
{
	public SurfaceChestsPass() : base("Surface Chests", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Surface Chests" for infinite world
	}
}