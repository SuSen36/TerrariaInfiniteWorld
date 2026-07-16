using TerrariaInfiniteWorld.Core.Biomes;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;

/// <summary>
/// Placeholder Pass: vanilla "Living Trees" (order #35).
/// Living tree generation
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class LivingTreesPass : StructurePass
{
	public LivingTreesPass() : base("Living Trees", StructureType.LivingTree, 50, 1.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Living Trees" for infinite world
	}
}
