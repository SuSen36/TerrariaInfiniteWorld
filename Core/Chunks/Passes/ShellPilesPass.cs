using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Shell Piles" (order #45).
/// Shell piles
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class ShellPilesPass : ChunkGenPass
{
	public ShellPilesPass() : base("Shell Piles", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Shell Piles" for infinite world
	}
}