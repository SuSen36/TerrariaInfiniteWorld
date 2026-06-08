using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Floating Island Houses" (order #62).
/// Floating island houses
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class FloatingIslandHousesPass : ChunkGenPass
{
	public FloatingIslandHousesPass() : base("Floating Island Houses", 1.0f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Floating Island Houses" for infinite world
	}
}