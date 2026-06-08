using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Remove Water From Sand" (order #43).
/// Remove water from sand
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class RemoveWaterFromSandPass : ChunkGenPass
{
	public RemoveWaterFromSandPass() : base("Remove Water From Sand", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Remove Water From Sand" for infinite world
	}
}