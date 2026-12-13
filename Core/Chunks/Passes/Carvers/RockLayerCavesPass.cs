using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Carvers;

/// <summary>岩层洞穴。新版在泥土层洞穴后重放区域轨迹，旧版从洞穴阶段续生成。</summary>
public sealed class RockLayerCavesPass : ChunkGenPass
{
    private const double ChunkTiles = ChunkGeometry.DefaultWidth * ChunkGeometry.DefaultHeight;
    private const int SaltCave = 8301;
    private const int SaltFlood = 8302;

    public RockLayerCavesPass(bool earlyTerrain = false)
        : base("Rock Layer Caves", 1.2f,
            category: earlyTerrain ? PassCategory.TerrainShape : PassCategory.CaveAndCarving,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: earlyTerrain ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        int rockY = (int)ctx.RockLayerBase;
        int maxY = ctx.MaxTilesY - 1;
                    ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyHoleMask(ctx, RegionalCave.RockLayer);
        
    }
}
