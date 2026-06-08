using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Gravitating Sand" (order #29).
/// Sand gravity settling
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class GravitatingSandPass : ChunkGenPass
{
	public GravitatingSandPass() : base("Gravitating Sand", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Gravitating Sand" for infinite world
	}
}