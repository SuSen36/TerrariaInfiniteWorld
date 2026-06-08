using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Silt" (order #18).
/// Silt/slush generation
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class SiltPass : ChunkGenPass
{
	public SiltPass() : base("Silt", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Silt" for infinite world
	}
}