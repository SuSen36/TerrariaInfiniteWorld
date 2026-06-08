using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Mushrooms" (order #84).
/// Mushroom generation
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class MushroomsPass : ChunkGenPass
{
	public MushroomsPass() : base("Mushrooms", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Mushrooms" for infinite world
	}
}