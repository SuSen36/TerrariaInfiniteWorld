using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Shinies" (order #19).
/// Main ore gen copper iron silver gold
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class ShiniesPass : ChunkGenPass
{
	public ShiniesPass() : base("Shinies", 2.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Shinies" for infinite world
	}
}