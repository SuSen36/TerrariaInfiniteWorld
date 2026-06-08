using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Stalac" (order #96).
/// Stalactite/stalagmite
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class StalacPass : ChunkGenPass
{
	public StalacPass() : base("Stalac", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Stalac" for infinite world
	}
}