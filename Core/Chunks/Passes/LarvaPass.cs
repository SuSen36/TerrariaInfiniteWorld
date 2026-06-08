using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Larva" (order #89).
/// Larva placement
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class LarvaPass : ChunkGenPass
{
	public LarvaPass() : base("Larva", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Larva" for infinite world
	}
}