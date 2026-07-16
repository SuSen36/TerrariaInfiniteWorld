namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>
/// Placeholder Pass: vanilla "Grass Wall" (order #72).
/// Grass wall
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class GrassWallPass : ChunkGenPass
{
	public GrassWallPass() : base("Grass Wall", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Grass Wall" for infinite world
	}
}
