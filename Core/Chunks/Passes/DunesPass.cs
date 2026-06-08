using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Dunes" (order #3).
/// Desert dunes + pyramid markers
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class DunesPass : ChunkGenPass
{
	public DunesPass() : base("Dunes", 1.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Dunes" for infinite world
	}
}