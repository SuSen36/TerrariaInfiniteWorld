namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>
/// Placeholder Pass: vanilla "Muds Walls In Jungle" (order #88).
/// Mud walls in jungle
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class MudWallsInJunglePass : ChunkGenPass
{
	public MudWallsInJunglePass() : base("Muds Walls In Jungle", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Muds Walls In Jungle" for infinite world
	}
}
