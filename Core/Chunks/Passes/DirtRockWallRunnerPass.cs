using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Dirt Rock Wall Runner" (order #34).
/// Dirt/rock wall runners
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class DirtRockWallRunnerPass : ChunkGenPass
{
	public DirtRockWallRunnerPass() : base("Dirt Rock Wall Runner", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Dirt Rock Wall Runner" for infinite world
	}
}