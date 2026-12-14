using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 沙漠仙人掌与海洋棕榈。对应原版 "Cactus, Palm Trees, & Coral"（AddGenPasses 第 96 项，WorldGen.cs:16353）。
///
/// 原版分两大块：
///   1. 绿洲：在 GenVars.oasisPosition 周围放棕榈、海燕麦、绿洲植物（530）；
///   2. 三段循环：左海洋段 [5, 380)、内陆沙漠段 [400, maxTilesX-400)、右海洋段 [maxTilesX-380, maxTilesX-5)，
///      每段按 3..13 次的预算撒仙人掌（沙漠）与棕榈/珊瑚（海洋）。
///
/// 当前区域版本经 RegionalTerrain.CactusPalmTreesAndCoral.cs 的 GenerateCoastalPlants 实现全部三项：
/// 绿洲矩形来自 _region.OasisPositions，水深度来自 HasCoastalWater，与母本同序抽取。
/// 以下预算折算是 `ApplyLegacy` 简化路径：`ApplyLegacy` 不接绿洲，也未实现
/// 海燕麦（PlantSeaOat/GrowSeaOat）、珊瑚（GrowCoral）、绿洲植物（PlaceOasisPlant）；
/// 海洋与沙漠边界改由群系判定，段内预算按「每 chunk 期望次数」折算：
///   沙漠 3..13 次/8400 列 ≈ 0.06/列 → 每 chunk 12 次；
///   海洋 3..13 次/8400 列 同样折算。
/// </summary>
public sealed partial class CactusPalmCoralPass : ChunkGenPass
{
    private const ushort CactusTile = TileID.Cactus;
    private const ushort PalmTreeTile = TileID.Trees;

    private const int AttemptsPerChunk = 12;

    private const int SaltX = 10001;
    private const int SaltKind = 10002;
    private const int SaltHeight = 10003;

    private readonly int _regionalVersion;

    public CactusPalmCoralPass() : this(0)
    {
    }

    internal CactusPalmCoralPass(int regionalVersion)
        : base("Cactus, Palm Trees, & Coral", 0.6f,
            category: PassCategory.SurfaceDecoration,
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
                GenerateCoastalPlants(layer);
                layer.Publish();
            }
        }
        layer.Project(ctx);
    }

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;
        if (width < 8 || height < 20)
        {
            return;
        }

        for (int i = 0; i < AttemptsPerChunk; i++)
        {
            long key = ctx.ChunkStartX * 131L + i;
            int localX = ctx.HashRange(key, SaltX, 1, width - 1);
            long globalX = ctx.ChunkStartX + localX;

            BiomeType biome = ctx.BiomeStream.GetBiomeAt(globalX, 0);
            if (biome == BiomeType.Desert)
            {
                TryGrowCactus(ctx, localX, key);
            }
            else if (biome == BiomeType.Ocean || biome == BiomeType.Beach)
            {
                TryGrowPalm(ctx, localX, key);
            }
        }
    }

    /// <summary>沙漠：在沙层地表上长一株 1..4 格高的仙人掌。</summary>
    private static void TryGrowCactus(ChunkGenContext ctx, int localX, long key)
    {
        int groundY = FindGround(ctx, localX);
        if (groundY <= 0)
        {
            return;
        }

        TileSnapshot ground = ctx.Chunk[localX, groundY];
        if (!ground.HasTile || ground.TileType != TileID.Sand)
        {
            return;
        }

        int height = ctx.HashRange(key, SaltHeight, 1, 5);
        for (int i = 1; i <= height; i++)
        {
            int y = groundY - i;
            if (y < 0 || y >= ctx.Geometry.Height)
            {
                return;
            }

            TileSnapshot cell = ctx.Chunk[localX, y];
            if (cell.HasTile)
            {
                return;
            }

            cell.HasTile = true;
            cell.TileType = CactusTile;
            cell.FrameX = 0;
            cell.FrameY = (short)((height - i) * 18);
            ctx.Chunk[localX, y] = cell;
        }
    }

    /// <summary>海洋/沙滩：在沙层地表上长一棵棕榈（用 Trees 的棕榈样式帧）。</summary>
    private static void TryGrowPalm(ChunkGenContext ctx, int localX, long key)
    {
        int groundY = FindGround(ctx, localX);
        if (groundY <= 0)
        {
            return;
        }

        TileSnapshot ground = ctx.Chunk[localX, groundY];
        if (!ground.HasTile || ground.TileType != TileID.Sand)
        {
            return;
        }

        int trunkHeight = ctx.HashRange(key, SaltHeight, 4, 12);
        int topY = groundY - trunkHeight;
        if (topY < 1)
        {
            return;
        }

        for (int y = topY; y < groundY; y++)
        {
            TileSnapshot cell = ctx.Chunk[localX, y];
            if (cell.HasTile)
            {
                return;
            }

            cell.HasTile = true;
            cell.TileType = PalmTreeTile;
            cell.FrameX = 0;
            cell.FrameY = 0;
            ctx.Chunk[localX, y] = cell;
        }
    }

    /// <summary>在 chunk 内找该列第一个实心格；找不到返回 -1。</summary>
    private static int FindGround(ChunkGenContext ctx, int localX)
    {
        int startY = Math.Max(0, (int)ctx.WorldSurfaceBase - ctx.ChunkStartY - 20);
        for (int y = startY; y < ctx.Geometry.Height; y++)
        {
            if (ctx.Chunk[localX, y].HasTile)
            {
                return y;
            }
        }

        return -1;
    }
}
