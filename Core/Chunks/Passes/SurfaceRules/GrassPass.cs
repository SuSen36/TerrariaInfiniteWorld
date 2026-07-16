using TerrariaInfiniteWorld.Core.Biomes;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>
/// Placeholder Pass: vanilla "Grass" (order #9).
/// Surface grass marking
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class GrassPass : BiomePass
{
	public GrassPass() : base("Grass", BiomeType.Forest, 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Grass" for infinite world
	}
}
