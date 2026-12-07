using System;
using Terraria;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Shared;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 第28项矿脉。v36重放区域内的原版矿带与随机游走。
/// </summary>
public sealed class ShiniesPass : ChunkGenPass
{
    private const double ChunkTiles = 200.0 * 150.0;

    /// <summary>旧版地表带与岩层带相对基准的跨度。</summary>
    private const int BandHalfWidth = 20;

    private const int SaltVariantCopper = 9101;
    private const int SaltVariantIron = 9102;
    private const int SaltVariantSilver = 9103;
    private const int SaltVariantGold = 9104;

    private const int SaltCopperLow = 9111;
    private const int SaltCopperMid = 9112;
    private const int SaltCopperDeep = 9113;
    private const int SaltIronLow = 9114;
    private const int SaltIronMid = 9115;
    private const int SaltIronDeep = 9116;
    private const int SaltSilverMid = 9117;
    private const int SaltSilverDeep = 9118;
    private const int SaltSilverTop = 9119;
    private const int SaltGoldDeep = 9120;
    private const int SaltGoldTop = 9121;
    private const int SaltEvil = 9122;
    private const int SaltEvilAlt = 9123;

    private readonly bool _regional;

    public ShiniesPass(bool regional = false)
        : base("Shinies", 1.4f,
            category: regional ? PassCategory.TerrainShape : PassCategory.ResourceAndObject,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: regional ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
    {
        _regional = regional;
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (_regional) ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyBatch(ctx, ChunkGenerator.RegionalShiniesVersion);
        else ApplyLegacy(ctx);
    }

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        int maxY = ctx.MaxTilesY - 1;
        int surfaceBase = (int)ctx.WorldSurfaceBase;
        int rockBase = (int)ctx.RockLayerBase;
        if (maxY <= 4)
        {
            return;
        }

        int surfaceLow = Math.Max(1, surfaceBase - BandHalfWidth);
        int surfaceHigh = Math.Min(maxY, surfaceBase + BandHalfWidth);
        int rockLow = Math.Max(surfaceHigh + 1, rockBase - BandHalfWidth);
        int rockHigh = Math.Min(maxY, rockBase + BandHalfWidth);

        ushort copper = ctx.Hash(0, SaltVariantCopper) % 2 == 0 ? TileID.Copper : TileID.Tin;
        ushort iron = ctx.Hash(0, SaltVariantIron) % 2 == 0 ? TileID.Iron : TileID.Lead;
        ushort silver = ctx.Hash(0, SaltVariantSilver) % 2 == 0 ? TileID.Silver : TileID.Tungsten;
        ushort gold = ctx.Hash(0, SaltVariantGold) % 2 == 0 ? TileID.Gold : TileID.Platinum;

        // 铜
        Scatter(ctx, SaltCopperLow, 6e-05, surfaceLow, surfaceHigh, 3, 6, 2, 6, copper);
        Scatter(ctx, SaltCopperMid, 8e-05, surfaceHigh, rockHigh, 3, 7, 3, 7, copper);
        Scatter(ctx, SaltCopperDeep, 0.0002, rockLow, maxY, 4, 9, 4, 8, copper);

        // 铁
        Scatter(ctx, SaltIronLow, 3e-05, surfaceLow, surfaceHigh, 3, 7, 2, 5, iron);
        Scatter(ctx, SaltIronMid, 8e-05, surfaceHigh, rockHigh, 3, 6, 3, 6, iron);
        Scatter(ctx, SaltIronDeep, 0.0002, rockLow, maxY, 4, 9, 4, 8, iron);

        // 银
        Scatter(ctx, SaltSilverMid, 2.6e-05, surfaceHigh, rockHigh, 3, 6, 3, 6, silver);
        Scatter(ctx, SaltSilverDeep, 0.00015, rockLow, maxY, 4, 9, 4, 8, silver);
        Scatter(ctx, SaltSilverTop, 0.00017, 1, surfaceLow, 4, 9, 4, 8, silver);

        // 金
        Scatter(ctx, SaltGoldDeep, 0.00012, rockLow, maxY, 4, 8, 4, 8, gold);
        Scatter(ctx, SaltGoldTop, 0.00012, 1, Math.Max(1, surfaceLow - 20), 4, 8, 4, 8, gold);

        // 邪恶矿：猩红世界 204，腐蚀世界 22；drunk 世界两者各半。
        int deepFrom = Math.Min(rockBase, maxY);
        if (WorldGen.drunkWorldGen)
        {
            Scatter(ctx, SaltEvil, 2.25e-05 / 2.0, deepFrom, maxY, 3, 6, 4, 8, TileID.Crimtane);
            Scatter(ctx, SaltEvilAlt, 2.25e-05 / 2.0, deepFrom, maxY, 3, 6, 4, 8, TileID.Demonite);
        }
        else
        {
            ushort evil = WorldGen.crimson ? TileID.Crimtane : TileID.Demonite;
            Scatter(ctx, SaltEvil, 2.25e-05, deepFrom, maxY, 3, 6, 4, 8, evil);
        }
    }

    private static void Scatter(
        ChunkGenContext ctx,
        int salt,
        double density,
        int minY,
        int maxY,
        int minStrength,
        int maxStrength,
        int minSteps,
        int maxSteps,
        ushort type)
    {
        if (maxY <= minY)
        {
            return;
        }

        PatchScatterChunk.Run(
            ctx, salt, density * ChunkTiles, searchRadius: 16,
            minY: minY, maxY: maxY,
            minStrength: minStrength, maxStrength: maxStrength,
            minSteps: minSteps, maxSteps: maxSteps,
            type: type);
    }
}
