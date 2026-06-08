using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Vines" (order #82).
/// Vine generation
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class VinesPass : ChunkGenPass
{
	public VinesPass() : base("Vines", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Vines" for infinite world
	}
}