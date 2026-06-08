using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Spreading Grass" (order #66).
/// Spreading grass
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class SpreadingGrassPass : ChunkGenPass
{
	public SpreadingGrassPass() : base("Spreading Grass", 1.0f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Spreading Grass" for infinite world
	}
}