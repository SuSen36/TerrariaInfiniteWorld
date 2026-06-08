using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Webs And Honey" (order #78).
/// Webs and honey
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class WebsAndHoneyPass : ChunkGenPass
{
	public WebsAndHoneyPass() : base("Webs And Honey", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Webs And Honey" for infinite world
	}
}