using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Floating Islands" (order #13).
/// Floating island generation
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class FloatingIslandsPass : ChunkGenPass
{
	public FloatingIslandsPass() : base("Floating Islands", 1.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Floating Islands" for infinite world
	}
}