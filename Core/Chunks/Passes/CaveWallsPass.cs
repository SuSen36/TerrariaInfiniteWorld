using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Cave Walls" (order #60).
/// Cave wall generation
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class CaveWallsPass : ChunkGenPass
{
	public CaveWallsPass() : base("Cave Walls", 1.0f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Cave Walls" for infinite world
	}
}