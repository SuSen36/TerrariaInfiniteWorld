using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Pots" (order #64).
/// Pot placement
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class PotsPass : ChunkGenPass
{
	public PotsPass() : base("Pots", 1.0f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Pots" for infinite world
	}
}