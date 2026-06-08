using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Mountain Caves" (order #26).
/// Mountain caves
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class MountainCavesPass : ChunkGenPass
{
	public MountainCavesPass() : base("Mountain Caves", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Mountain Caves" for infinite world
	}
}