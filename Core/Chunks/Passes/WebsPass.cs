using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Webs" (order #20).
/// Cobweb generation
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class WebsPass : ChunkGenPass
{
	public WebsPass() : base("Webs", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Webs" for infinite world
	}
}