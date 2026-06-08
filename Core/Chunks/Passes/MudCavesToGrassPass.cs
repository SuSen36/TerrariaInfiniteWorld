using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Mud Caves To Grass" (order #11).
/// Jungle cave mud to grass
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class MudCavesToGrassPass : ChunkGenPass
{
	public MudCavesToGrassPass() : base("Mud Caves To Grass", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Mud Caves To Grass" for infinite world
	}
}