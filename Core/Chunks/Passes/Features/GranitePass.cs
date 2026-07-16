using TerrariaInfiniteWorld.Core.Biomes;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// Placeholder Pass: vanilla "Granite" (order #16).
/// Granite biome
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class GranitePass : BiomePass
{
	public GranitePass() : base("Granite", BiomeType.Granite, 1.0f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Granite" for infinite world
	}
}
