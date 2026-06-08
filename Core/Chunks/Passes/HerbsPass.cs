using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Herbs" (order #76).
/// Herb generation
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class HerbsPass : ChunkGenPass
{
	public HerbsPass() : base("Herbs", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Herbs" for infinite world
	}
}