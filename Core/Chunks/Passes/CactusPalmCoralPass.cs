using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Cactus Palm Trees and Coral" (order #91).
/// Cactus palm trees coral
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class CactusPalmCoralPass : ChunkGenPass
{
	public CactusPalmCoralPass() : base("Cactus Palm Trees and Coral", 1.0f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Cactus Palm Trees and Coral" for infinite world
	}
}