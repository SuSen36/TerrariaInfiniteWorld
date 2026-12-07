using System;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Shared;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Carvers;

/// <summary>泥土层洞穴。新版在小孔之后重放区域轨迹，旧版保留洞穴阶段的分带采样。</summary>
public sealed class DirtLayerCavesPass : ChunkGenPass
{
    private const double ChunkTiles = 200.0 * 150.0;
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
        if (ctx.Chunk.GeneratorVersion >= ChunkGenerator.RegionalDirtLayerCavesVersion)
        {
            ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyHoleMask(ctx, RegionalCave.DirtLayer);
        }
        else if (rockY > surfaceY)
        {
            PatchScatterChunk.Run(
                ctx, SaltCave, 3e-05 * ChunkTiles, searchRadius: 8,
                minY: surfaceY, maxY: rockY,
                minStrength: 5, maxStrength: 15,
                minSteps: 30, maxSteps: 200,
                typeSelector: band => ctx.Hash(band, SaltFlood) % 6 == 0 ? -2 : -1);
        }
    }
}
