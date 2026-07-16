using TerrariaInfiniteWorld.Core.Biomes;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// Placeholder Pass: vanilla "Traps" (order #69).
/// Traps darts boulders
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class TrapsPass : StructurePass
{
	public TrapsPass() : base("Traps", StructureType.TrapDart, 15, 1.0f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Traps" for infinite world
	}
}
