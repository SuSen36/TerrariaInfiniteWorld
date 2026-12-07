using System;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Shared;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Carvers;

/// <summary>新版在地形阶段按区域重放小孔；旧版按原洞穴阶段与分带算法续生成。</summary>
public sealed class SmallHolesPass : ChunkGenPass
{
    private const double ChunkTiles = 200.0 * 150.0;
    private const int SaltX = 8101;
    private const int SaltY = 8102;
    private const int SaltFlood = 8103;
    private const int SaltSeedA = 8104;
    private const int SaltSeedB = 8105;
    private const int SaltStrengthA = 8106;
    private const int SaltStepsA = 8107;
    private const int SaltStrengthB = 8108;
    private const int SaltStepsB = 8109;

    public SmallHolesPass(bool earlyTerrain = false)
        : base("Small Holes", 1.0f,
            category: earlyTerrain ? PassCategory.TerrainShape : PassCategory.CaveAndCarving,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: earlyTerrain ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (ctx.Chunk.GeneratorVersion >= ChunkGenerator.RegionalSmallHolesVersion)
            ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyHoleMask(ctx, RegionalCave.SmallHoles);
        else
            ApplyLegacy(ctx);
    }

    private static void ApplyLegacy(ChunkGenContext ctx)
    {
        int surfaceY = (int)ctx.WorldSurfaceBase;
        int maxY = ctx.MaxTilesY - 1;
        if (surfaceY >= maxY || ctx.Geometry.Width <= 0)
        {
            return;
        }

        double patchesPerChunk = 0.0015 * ChunkTiles;
        double spacing = ctx.Geometry.Width / patchesPerChunk;
        if (spacing < 1.0)
        {
            spacing = 1.0;
        }

        long chunkStartX = ctx.ChunkStartX;
        long chunkEndX = chunkStartX + ctx.Geometry.Width;
        long firstBand = (long)Math.Floor((chunkStartX - 32) / spacing);
        long lastBand = (long)Math.Ceiling((chunkEndX + 32) / spacing);

        int bandWidth = Math.Max(1, (int)Math.Ceiling(spacing));
        for (long band = firstBand; band <= lastBand; band++)
        {
            long centerX = band * (long)spacing + ctx.HashRange(band, SaltX, 0, bandWidth);
            int centerY = ctx.HashRange(band, SaltY, surfaceY, maxY);
            int type = ctx.Hash(band, SaltFlood) % 5 == 0 ? -2 : -1;

            int strengthA = ctx.HashRange(band, SaltStrengthA, 2, 5);
            int stepsA = ctx.HashRange(band, SaltStepsA, 2, 20);
            int strengthB = ctx.HashRange(band, SaltStrengthB, 8, 15);
            int stepsB = ctx.HashRange(band, SaltStepsB, 7, 30);

            TileRunnerChunk.Run(ctx, centerX, centerY, strengthA, stepsA, type, ctx.Hash(band, SaltSeedA));
            TileRunnerChunk.Run(ctx, centerX, centerY, strengthB, stepsB, type, ctx.Hash(band, SaltSeedB));
        }
    }
}
