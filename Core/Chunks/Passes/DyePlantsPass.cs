using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Dye Plants" (order #77).
/// Dye plant generation
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class DyePlantsPass : ChunkGenPass
{
	public DyePlantsPass() : base("Dye Plants", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Dye Plants" for infinite world
	}
}