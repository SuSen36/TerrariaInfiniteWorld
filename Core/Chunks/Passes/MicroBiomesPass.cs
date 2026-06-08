using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Micro Biomes" (order #94).
/// Micro biome generation
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class MicroBiomesPass : ChunkGenPass
{
	public MicroBiomesPass() : base("Micro Biomes", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Micro Biomes" for infinite world
	}
}