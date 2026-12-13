using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Carvers;

/// <summary>泥土层洞穴。新版在小孔之后重放区域轨迹，旧版保留洞穴阶段的分带采样。</summary>
public sealed class DirtLayerCavesPass : ChunkGenPass
{
    private const double ChunkTiles = ChunkGeometry.DefaultWidth * ChunkGeometry.DefaultHeight;
    private const int SaltCave = 8201;
    private const int SaltFlood = 8202;

    public DirtLayerCavesPass(bool earlyTerrain = false)
        : base("Dirt Layer Caves", 1.1f,
            category: earlyTerrain ? PassCategory.TerrainShape : PassCategory.CaveAndCarving,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: earlyTerrain ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        int surfaceY = (int)ctx.WorldSurfaceBase;
        int rockY = (int)ctx.RockLayerBase;
                    ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyHoleMask(ctx, RegionalCave.DirtLayer);
        
    }
}
