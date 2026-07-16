using TerrariaInfiniteWorld.Core.Biomes;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// Placeholder Pass: vanilla "Altars" (order #37).
/// Demon/Crimson altars
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class AltarsPass : StructurePass
{
	public AltarsPass() : base("Altars", StructureType.AltarDemon, 45, 1.0f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Altars" for infinite world
	}
}
