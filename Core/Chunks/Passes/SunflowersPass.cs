using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Sunflowers" (order #74).
/// Sunflower placement
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class SunflowersPass : ChunkGenPass
{
	public SunflowersPass() : base("Sunflowers", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Sunflowers" for infinite world
	}
}