using TerrariaInfiniteWorld.Core.Biomes;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;

/// <summary>
/// Placeholder Pass: vanilla "Hellforge" (order #65).
/// Hellforge placement
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class HellforgePass : StructurePass
{
	public HellforgePass() : base("Hellforge", StructureType.Hellforge, 85, 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Hellforge" for infinite world
	}
}
