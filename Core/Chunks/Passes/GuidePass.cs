using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Guide" (order #73).
/// Guide NPC spawn
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class GuidePass : ChunkGenPass
{
	public GuidePass() : base("Guide", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Guide" for infinite world
	}
}