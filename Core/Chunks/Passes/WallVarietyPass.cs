using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Wall Variety" (order #49).
/// Wall variants dirt/stone replace
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class WallVarietyPass : ChunkGenPass
{
	public WallVarietyPass() : base("Wall Variety", 1.0f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Wall Variety" for infinite world
	}
}