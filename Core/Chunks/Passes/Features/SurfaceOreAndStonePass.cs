using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Shared;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 地表矿斑与石斑。对应原版 "Surface Ore and Stone"（AddGenPasses 第 71 项，WorldGen.cs:14204）。
///
/// 原版两段：
///   矿斑：数量 = rand(5 × maxTilesX/4200, 10 × maxTilesX/4200)，
///         每个在 [beachDistance, maxTilesX - beachDistance) 内取 x（避开中央 48%-52%）、
///         y ∈ [worldSurfaceLow, worldSurface)，与已有矿斑距离 ≥200，
///         然后 OrePatch(x, y)：向下找草层，按 1/3 概率选铁、否则铜，在草层下撒矿团；
///   石斑：数量 = rand(1, 7 × maxTilesX/4200)，避中央 47%-53%、距离 ≥100，
///         然后 StonePatch(x, y)：同样先定位草层，再撒石团。
///
/// 无限世界：按 8400 宽世界折算成每 chunk 期望团数（矿 0.36、石 0.18），
/// 用 PatchScatterChunk 分带撒点；「向下找草层」用本列 SurfaceYInt 近似，
/// 矿种按 1/3 概率在铜/铁之间选择，与原版一致。
/// </summary>
public sealed partial class SurfaceOreAndStonePass : ChunkGenPass
{
    private const double ChunkTiles = ChunkGeometry.DefaultWidth * ChunkGeometry.DefaultHeight;

    /// <summary>8400 宽世界里矿斑 10..20 个、石斑 1..14 个，折算到单个 chunk 的期望值。</summary>
    private const double OrePatchesPerChunk = 15.0 / 42.0;
    private const double StonePatchesPerChunk = 7.5 / 42.0;

    private const int SaltOre = 9101;
    private const int SaltStone = 9102;
    private const int SaltOreKind = 9103;

    private readonly int _regionalVersion;

    public SurfaceOreAndStonePass() : this(0)
    {
    }

    internal SurfaceOreAndStonePass(int regionalVersion)
        : base("Surface Ore and Stone", 0.6f,
            category: PassCategory.ResourceAndObject,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: regionalVersion > 0 ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
    {
        _regionalVersion = regionalVersion;
    }

    public override void Apply(ChunkGenContext ctx)
    {
        RegionalTerrain region = ctx.Region;
        int version = _regionalVersion;
        BatchField layer;
        lock (region.GenerationLock)
        {
            layer = region.GenerationInput(ctx, version);
            if (!layer.Published)
            {
                Generate(layer);
                layer.Publish();
            }
        }
        layer.Project(ctx);
    }

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        int surfaceY = (int)ctx.WorldSurfaceBase;
        int minY = Math.Max(1, surfaceY - 20);
        if (minY >= surfaceY)
        {
            return;
        }

        PatchScatterChunk.Run(
            ctx, SaltOre, OrePatchesPerChunk, searchRadius: 24,
            minY: minY, maxY: surfaceY,
            minStrength: 3, maxStrength: 6,
            minSteps: 3, maxSteps: 8,
            typeSelector: band => ctx.Hash(band, SaltOreKind) % 3 == 0 ? TileID.Iron : TileID.Copper);

        PatchScatterChunk.Run(
            ctx, SaltStone, StonePatchesPerChunk, searchRadius: 24,
            minY: minY, maxY: surfaceY,
            minStrength: 4, maxStrength: 8,
            minSteps: 4, maxSteps: 10,
            type: TileID.Stone);
    }
}
