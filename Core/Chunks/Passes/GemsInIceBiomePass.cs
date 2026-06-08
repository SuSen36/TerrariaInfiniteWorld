using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Gems In Ice Biome" (order #85).
/// Gems in ice biome
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class GemsInIceBiomePass : ChunkGenPass
{
	public GemsInIceBiomePass() : base("Gems In Ice Biome", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Gems In Ice Biome" for infinite world
	}
}