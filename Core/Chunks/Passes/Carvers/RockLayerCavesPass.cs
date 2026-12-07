using TerrariaInfiniteWorld.Core.World;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Shared;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Carvers;

/// <summary>岩层洞穴。新版在泥土层洞穴后重放区域轨迹，旧版从洞穴阶段续生成。</summary>
public sealed class RockLayerCavesPass : ChunkGenPass
{
    private const double ChunkTiles = 200.0 * 150.0;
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
        if (ctx.Chunk.GeneratorVersion >= ChunkGenerator.RegionalRockLayerCavesVersion)
        {
            ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyHoleMask(ctx, RegionalCave.RockLayer);
        }
        else if (rockY < maxY)
        {
            PatchScatterChunk.Run(
                ctx, SaltCave, 0.00013 * ChunkTiles, searchRadius: 12,
                minY: rockY, maxY: maxY,
                minStrength: 6, maxStrength: 20,
                minSteps: 50, maxSteps: 300,
                typeSelector: band => ctx.Hash(band, SaltFlood) % 10 == 0 ? -2 : -1);
        }
    }
}
