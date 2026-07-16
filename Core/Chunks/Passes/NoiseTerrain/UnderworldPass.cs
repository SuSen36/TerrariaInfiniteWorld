using TerrariaInfiniteWorld.Core.Biomes;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.NoiseTerrain;

/// <summary>
/// Placeholder Pass: vanilla "Underworld" (order #21).
/// Underworld ash lava ruins
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class UnderworldPass : BiomePass
{
	public UnderworldPass() : base("Underworld", BiomeType.Underworld, 2.0f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Underworld" for infinite world
	}
}
