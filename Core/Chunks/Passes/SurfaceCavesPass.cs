using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Surface Caves" (order #6).
/// Surface caves TileRunner + Caverer
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class SurfaceCavesPass : ChunkGenPass
{
	public SurfaceCavesPass() : base("Surface Caves", 1.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Surface Caves" for infinite world
	}
}