using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Remove Broken Traps" (order #97).
/// Remove broken traps
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class RemoveBrokenTrapsPass : ChunkGenPass
{
	public RemoveBrokenTrapsPass() : base("Remove Broken Traps", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Remove Broken Traps" for infinite world
	}
}