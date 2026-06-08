using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Moss Grass" (order #87).
/// Moss grass
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class MossGrassPass : ChunkGenPass
{
	public MossGrassPass() : base("Moss Grass", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Moss Grass" for infinite world
	}
}