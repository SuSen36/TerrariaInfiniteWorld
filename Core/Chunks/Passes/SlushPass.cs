using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Slush" (order #25).
/// Slush generation
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class SlushPass : ChunkGenPass
{
	public SlushPass() : base("Slush", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Slush" for infinite world
	}
}