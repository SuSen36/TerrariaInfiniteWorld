using TerrariaInfiniteWorld.Core.Biomes;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// Placeholder Pass: vanilla "Marble" (order #15).
/// Marble biome
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class MarblePass : BiomePass
{
	public MarblePass() : base("Marble", BiomeType.Marble, 1.0f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Marble" for infinite world
	}
}
