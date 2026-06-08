using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Life Crystals" (order #50).
/// Life crystal placement
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class LifeCrystalsPass : ChunkGenPass
{
	public LifeCrystalsPass() : base("Life Crystals", 1.0f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Life Crystals" for infinite world
	}
}