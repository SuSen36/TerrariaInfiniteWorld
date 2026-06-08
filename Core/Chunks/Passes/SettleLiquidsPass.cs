using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Settle Liquids" (order #42).
/// Settle liquids first pass
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class SettleLiquidsPass : ChunkGenPass
{
	public SettleLiquidsPass() : base("Settle Liquids", 1.0f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Settle Liquids" for infinite world
	}
}