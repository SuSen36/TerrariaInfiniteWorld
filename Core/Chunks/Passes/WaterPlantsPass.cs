using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Water Plants" (order #95).
/// Water plant generation
/// TODO: Implement chunk-local deterministic generation logic.
/// </summary>
public sealed class WaterPlantsPass : ChunkGenPass
{
	public WaterPlantsPass() : base("Water Plants", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// TODO: Implement vanilla "Water Plants" for infinite world
	}
}