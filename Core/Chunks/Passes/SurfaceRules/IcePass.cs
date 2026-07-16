namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>
/// Placeholder Pass: vanilla "Ice" (order #48).
/// Ice decoration
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class IcePass : ChunkGenPass
{
	public IcePass() : base("Ice", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Ice" for infinite world
	}
}
