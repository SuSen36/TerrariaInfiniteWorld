using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Dirt To Mud" (order #17).
/// Dirt to mud in jungle
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class DirtToMudPass : ChunkGenPass
{
	public DirtToMudPass() : base("Dirt To Mud", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Dirt To Mud" for infinite world
	}
}