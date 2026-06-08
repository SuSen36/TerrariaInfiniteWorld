using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Oasis" (order #44).
/// Oasis generation
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class OasisPass : ChunkGenPass
{
	public OasisPass() : base("Oasis", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Oasis" for infinite world
	}
}