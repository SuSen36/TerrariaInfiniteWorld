using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Wavy Caves" (order #7).
/// Wavy caves (DontStarve only)
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class WavyCavesPass : ChunkGenPass
{
	public WavyCavesPass() : base("Wavy Caves", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Wavy Caves" for infinite world
	}
}