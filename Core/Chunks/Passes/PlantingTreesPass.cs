using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Planting Trees" (order #75).
/// Tree planting
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class PlantingTreesPass : ChunkGenPass
{
	public PlantingTreesPass() : base("Planting Trees", 1.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Planting Trees" for infinite world
	}
}