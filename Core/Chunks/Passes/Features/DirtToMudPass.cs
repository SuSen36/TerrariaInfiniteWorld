using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Shared;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>按母本轨迹生成泥团，旧版本保留分带生成。</summary>
public sealed class DirtToMudPass : ChunkGenPass
{
    /// <summary>原版 chunk 面积（200 x 150），用于把面积密度折算成每 chunk 团数。</summary>
    private const double ChunkTiles = 200.0 * 150.0;

    /// <summary>rockLayerLow 相对 rockLayer 基准的跨度；原版取各列岩层顶的最浅值，此处按 ±20 近似。</summary>
    private const int RockBand = 20;

    /// <summary>单团最大水平影响半径：steps 上限 40 加 strength 上限 6 的一半。</summary>
    private const int BandReach = 48;

    private const int SaltCenterJitter = 9201;
    private const int SaltDepth = 9202;
    private const int SaltStrength = 9203;
    private const int SaltSteps = 9204;
    private const int SaltRunnerSeed = 9205;

    private readonly bool _regional;

    public DirtToMudPass() : this(false)
    {
    }

    public DirtToMudPass(bool regional)
        : base("Dirt To Mud", 0.9f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: regional ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
    {
        _regional = regional;
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (_regional) ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyBatch(ctx, ChunkGenerator.RegionalDirtToMudVersion);
        else ApplyLegacy(ctx);
    }

    private static void ApplyLegacy(ChunkGenContext ctx)
    {
        int minY = Math.Max(1, (int)ctx.RockLayerBase - RockBand);

        // HashRange 上界不含，传 MaxTilesY 等价于原版 Next(rockLayerLow, maxTilesY)。
        int maxY = ctx.MaxTilesY;
        if (maxY <= minY)
        {
            return;
        }

        double patchesPerChunk = 0.001 * ChunkTiles;
        if (patchesPerChunk <= 0.0 || ctx.Geometry.Width <= 0)
        {
            return;
        }

        int bandSpacing = Math.Max(8, (int)Math.Round(ctx.Geometry.Width / patchesPerChunk));
        long chunkEndX = ctx.ChunkStartX + ctx.Geometry.Width;
        long firstBand = ChunkGeometry.FloorDiv(ctx.ChunkStartX - BandReach, bandSpacing);
        long lastBand = ChunkGeometry.FloorDiv(chunkEndX + BandReach, bandSpacing);

        for (long band = firstBand; band <= lastBand; band++)
        {
            long centerX = band * bandSpacing + ctx.HashRange(band, SaltCenterJitter, 0, bandSpacing);

            // 原版 Dirt To Mud（WorldGen.cs:9661）没有任何群系判断：全世界地下都把部分泥土换成泥，
            // 丛林化交给后续的 Jungle / Mud Caves To Grass。这里保持同样的全群系行为。
            int centerY = ctx.HashRange(band, SaltDepth, minY, maxY);
            int strength = ctx.HashRange(band, SaltStrength, 2, 6);
            int steps = ctx.HashRange(band, SaltSteps, 2, 40);

            TileRunnerChunk.Run(ctx, centerX, centerY, strength, steps, TileID.Mud,
                ctx.Hash(band, SaltRunnerSeed), addTile: false, overRide: true);
        }
    }
}
