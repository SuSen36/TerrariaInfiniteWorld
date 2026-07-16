using TerrariaInfiniteWorld.Core.Biomes;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Biomes;

/// <summary>
/// Placeholder Pass: vanilla "Mushroom Patches" (order #14).
/// Mushroom patches
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class MushroomPatchesPass : BiomePass
{
	public MushroomPatchesPass() : base("Mushroom Patches", BiomeType.Mushroom, 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Mushroom Patches" for infinite world
	}
}
