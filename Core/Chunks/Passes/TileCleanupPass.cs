using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Tile Cleanup" (order #92).
/// Tile cleanup
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class TileCleanupPass : ChunkGenPass
{
	public TileCleanupPass() : base("Tile Cleanup", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Tile Cleanup" for infinite world
	}
}