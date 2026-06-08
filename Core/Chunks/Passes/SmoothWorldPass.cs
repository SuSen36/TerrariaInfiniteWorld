using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Smooth World" (order #46).
/// World smoothing
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class SmoothWorldPass : ChunkGenPass
{
	public SmoothWorldPass() : base("Smooth World", 1.0f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Smooth World" for infinite world
	}
}