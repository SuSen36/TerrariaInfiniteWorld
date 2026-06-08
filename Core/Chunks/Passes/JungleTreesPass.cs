using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Jungle Trees" (order #61).
/// Jungle trees
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class JungleTreesPass : ChunkGenPass
{
	public JungleTreesPass() : base("Jungle Trees", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Jungle Trees" for infinite world
	}
}