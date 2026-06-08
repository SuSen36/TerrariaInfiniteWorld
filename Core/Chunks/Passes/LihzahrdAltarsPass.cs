using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Lihzahrd Altars" (order #93).
/// Lihzahrd altars
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class LihzahrdAltarsPass : ChunkGenPass
{
	public LihzahrdAltarsPass() : base("Lihzahrd Altars", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Lihzahrd Altars" for infinite world
	}
}