using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Carvers;

/// <summary>饥荒种子专属的波形洞穴，在地表洞穴之后写入本区块。</summary>
public sealed class WavyCavesPass : ChunkGenPass
{
    public WavyCavesPass() : base("Wavy Caves", 0.5f, category: PassCategory.TerrainShape,
        readScope: PassReadScope.GlobalLogicalWorld, writeScope: PassWriteScope.TargetChunkOnly,
        randomMode: PassRandomMode.CoordinateSeeded)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (ctx.TerrainProfile.Regions!.DontStarve)
        {
            RegionalTerrain region = ctx.TerrainProfile.RegionAt(ctx.ChunkStartX);
            if (ctx.Chunk.GeneratorVersion >= ChunkGenerator.FramedWavyCavesVersion) region.ApplyWaveEffects(ctx);
            else region.ApplyWavyCaves(ctx);
        }
    }
}
