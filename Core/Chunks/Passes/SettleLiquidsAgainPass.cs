using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Settle Liquids Again" (order #90).
/// Settle liquids second pass
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class SettleLiquidsAgainPass : ChunkGenPass
{
	public SettleLiquidsAgainPass() : base("Settle Liquids Again", 1.0f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Settle Liquids Again" for infinite world
	}
}