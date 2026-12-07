using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Shared;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>按候选格墙体筛选两段淤泥轨迹，旧版本保留分带生成。</summary>
public sealed class SiltPass : ChunkGenPass
{
    private const double ChunkTiles = 200.0 * 150.0;

    /// <summary>原版第一段密度：每格面积 1e-4 团。</summary>
    private const double LargeDensity = 0.0001;

    /// <summary>原版第二段密度：每格面积 5e-4 团。</summary>
    private const double SmallDensity = 0.0005;

    /// <summary>rockLayerHigh 相对 rockLayer 基准的跨度（原版 y 段下界）。</summary>
    private const int RockBand = 20;

    /// <summary>带间距下限，与 PatchScatterChunk 保持一致，避免密度上限被带间距放大。</summary>
    private const int MinBandSpacing = 8;

    /// <summary>大团水平行程上限：steps 上限 50 加半径 6，取整到 64。</summary>
    private const int LargeSearchRadius = 64;

    /// <summary>小团水平行程上限：steps 上限 5 加半径 3，取整到 16。</summary>
    private const int SmallSearchRadius = 16;

    private const int SaltLarge = 9301;
    private const int SaltSmall = 9311;

    private readonly bool _regional;

    public SiltPass() : this(false)
    {
    }

    public SiltPass(bool regional)
        : base("Silt", 0.8f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: regional ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
    {
        _regional = regional;
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (_regional) ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyBatch(ctx, ChunkGenerator.RegionalSiltVersion);
        else ApplyLegacy(ctx);
    }

    private static void ApplyLegacy(ChunkGenContext ctx)
    {
        int rockHigh = (int)ctx.RockLayerBase + RockBand;
        if (ctx.MaxTilesY <= rockHigh + 1)
        {
            return;
        }

        // 第一段：大团，密度 1e-4 → 每 chunk 3 团。
        Scatter(
            ctx, LargeDensity * ChunkTiles, LargeSearchRadius,
            minY: rockHigh, maxY: ctx.MaxTilesY,
            minStrength: 5, maxStrength: 12,
            minSteps: 15, maxSteps: 50,
            salt: SaltLarge);

        // 第二段：小团，密度 5e-4 → 每 chunk 15 团。
        Scatter(
            ctx, SmallDensity * ChunkTiles, SmallSearchRadius,
            minY: rockHigh, maxY: ctx.MaxTilesY,
            minStrength: 2, maxStrength: 5,
            minSteps: 2, maxSteps: 5,
            salt: SaltSmall);
    }

    /// <summary>
    /// 单段撒点：按全局 X 分带，每带至多一团，团参数全部由 band 哈希决定，
    /// 因此同一带在任何 chunk 上重放出同一团（写入时由 TileRunnerChunk 裁到本 chunk）。
    /// </summary>
    private static void Scatter(
        ChunkGenContext ctx,
        double patchesPerChunk,
        int searchRadius,
        int minY,
        int maxY,
        int minStrength,
        int maxStrength,
        int minSteps,
        int maxSteps,
        int salt)
    {
        if (patchesPerChunk <= 0.0 || ctx.Geometry.Width <= 0)
        {
            return;
        }

        int bandSpacing = Math.Max(MinBandSpacing, (int)Math.Round(ctx.Geometry.Width / patchesPerChunk));
        long chunkStartX = ctx.ChunkStartX;
        long chunkEndX = chunkStartX + ctx.Geometry.Width;

        // 团可能从带中心横向游走到 chunk 内，所以两侧都要多放 searchRadius。
        long firstBand = ChunkGeometry.FloorDiv(chunkStartX - searchRadius, bandSpacing);
        long lastBand = ChunkGeometry.FloorDiv(chunkEndX + searchRadius, bandSpacing);

        for (long band = firstBand; band <= lastBand; band++)
        {
            long centerX = band * bandSpacing + ctx.HashRange(band, salt, 0, bandSpacing);
            if (IsDesertColumn(ctx, centerX))
            {
                continue;
            }

            TileRunnerChunk.Run(
                ctx, centerX, ctx.HashRange(band, salt + 1, minY, maxY),
                ctx.HashRange(band, salt + 2, minStrength, maxStrength),
                ctx.HashRange(band, salt + 3, minSteps, maxSteps),
                TileID.Silt, ctx.Hash(band, salt + 4));
        }
    }

    /// <summary>
    /// 原版排除的是地下沙漠的墙（WallID.Sandstone 187 / WallID.HardenedSand 216）。
    /// 群系判定只依赖全局 X，不依赖邻 chunk 是否已生成，因此 chunk 边界不会出现半团淤泥。
    /// </summary>
    private static bool IsDesertColumn(ChunkGenContext ctx, long globalX)
    {
        return ctx.BiomeStream.GetBiomeAt(globalX, 0) == BiomeType.Desert;
    }
}
