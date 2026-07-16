using TerrariaInfiniteWorld.Core.Biomes;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;

/// <summary>
/// Placeholder Pass: vanilla "Hives" (order #40).
/// Bee hive generation
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class HivesPass : StructurePass
{
	public HivesPass() : base("Hives", StructureType.Hives, 40, 1.0f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Hives" for infinite world
	}
}
