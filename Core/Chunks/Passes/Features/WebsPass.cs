using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Shared;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 第29项蛛网。v37按区域重放洞顶、贴壁选址与填充。
/// </summary>
public sealed class WebsPass : ChunkGenPass
{
    private const double ChunkTiles = 200.0 * 150.0;

    /// <summary>旧版用基准地表高度估算抽样带。</summary>
    private const int SurfaceBand = 20;

    /// <summary>旧版单团最大水平影响范围，用于筛选候选分带。</summary>
    private const int BandReach = 16;

    private const int SaltCenterJitter = 9401;
    private const int SaltDepth = 9402;
    private const int SaltStrength = 9403;
    private const int SaltSteps = 9404;
    private const int SaltDirection = 9405;
    private const int SaltRunnerSeed = 9406;

    private readonly bool _regional;

    public WebsPass(bool regional = false)
        : base("Webs", 0.5f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: regional ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
    {
        _regional = regional;
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (_regional) ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyBatch(ctx, ChunkGenerator.RegionalWebsVersion);
        else ApplyLegacy(ctx);
    }

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        int surfaceY = (int)ctx.WorldSurfaceBase;

        // 起点取表面基准再下探一个带：原版从 worldSurfaceHigh 起抽，但命中判定允许浅到
        // worldSurface，两者相差就是这个表面带的宽度，取带的下沿才能同时覆盖。
        int minY = Math.Max(1, surfaceY - SurfaceBand);

        // HashRange 上界不含，传 maxTilesY - 20 等价于原版 Next(..., Main.maxTilesY - 20)。
        int maxY = ctx.MaxTilesY - 20;
        if (maxY <= minY || ctx.Geometry.Width <= 0)
        {
            return;
        }

        double patchesPerChunk = 0.0006 * ChunkTiles;
        int bandSpacing = Math.Max(8, (int)Math.Round(ctx.Geometry.Width / patchesPerChunk));
        long chunkEndX = ctx.ChunkStartX + ctx.Geometry.Width;
        long firstBand = ChunkGeometry.FloorDiv(ctx.ChunkStartX - BandReach, bandSpacing);
        long lastBand = ChunkGeometry.FloorDiv(chunkEndX + BandReach, bandSpacing);

        for (long band = firstBand; band <= lastBand; band++)
        {
            long centerX = band * bandSpacing + ctx.HashRange(band, SaltCenterJitter, 0, bandSpacing);
            int centerY = ctx.HashRange(band, SaltDepth, minY, maxY);
            int strength = ctx.HashRange(band, SaltStrength, 4, 11);
            int steps = ctx.HashRange(band, SaltSteps, 2, 4);

            // 原版方向是 Next(2) == 0 取 -1、否则 +1，等概率左右；最低位同分布。
            double speedX = (ctx.Hash(band, SaltDirection) & 1) == 0 ? -1.0 : 1.0;

            // speedY 固定 -1：原版就是让它斜向上贴顶板长，而不是随机漂移。
            const double speedY = -1.0;

            TileRunnerChunk.Run(ctx, centerX, centerY, strength, steps, TileID.Cobweb,
                ctx.Hash(band, SaltRunnerSeed),
                addTile: true, overRide: false, speedX: speedX, speedY: speedY);
        }
    }
}
