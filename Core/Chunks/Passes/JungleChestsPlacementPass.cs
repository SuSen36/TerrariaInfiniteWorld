using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Jungle Chests Placement" (order #54).
/// Jungle chest placement
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class JungleChestsPlacementPass : ChunkGenPass
{
	public JungleChestsPlacementPass() : base("Jungle Chests Placement", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Jungle Chests Placement" for infinite world
	}
}