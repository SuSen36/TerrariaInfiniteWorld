using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Spawn Point" (order #71).
/// Spawn point
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class SpawnPointPass : ChunkGenPass
{
	public SpawnPointPass() : base("Spawn Point", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Spawn Point" for infinite world
	}
}