using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Jungle Chests" (order #41).
/// Jungle chests
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class JungleChestsPass : ChunkGenPass
{
	public JungleChestsPass() : base("Jungle Chests", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Jungle Chests" for infinite world
	}
}