using TerrariaInfiniteWorld.Core.Biomes;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Full Desert" (order #12).
/// Full desert inc underground desert
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class FullDesertPass : BiomePass
{
	public FullDesertPass() : base("Full Desert", BiomeType.Desert, 2.0f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Full Desert" for infinite world
	}
}