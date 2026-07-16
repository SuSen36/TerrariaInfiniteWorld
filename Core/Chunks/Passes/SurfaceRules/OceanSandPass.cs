namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>
/// Placeholder Pass: vanilla "Ocean Sand" (order #4).
/// Ocean beach sand fill
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class OceanSandPass : ChunkGenPass
{
	public OceanSandPass() : base("Ocean Sand", 1.0f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Ocean Sand" for infinite world
	}
}
