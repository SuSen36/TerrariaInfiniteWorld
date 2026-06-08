using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Wood Tree Walls" (order #36).
/// Wood tree walls
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class WoodTreeWallsPass : ChunkGenPass
{
	public WoodTreeWallsPass() : base("Wood Tree Walls", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Wood Tree Walls" for infinite world
	}
}