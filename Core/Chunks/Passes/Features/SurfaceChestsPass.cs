using System;
using System.Collections.Generic;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Shared;
using TerrariaInfiniteWorld.Core.Persistence;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 地表浅层宝箱。对应原版 "Surface Chests"（WorldGen.cs:13046-13113）。
///
/// 原版参数（13049-13109）：
///   count = (int)(maxTilesX * 0.005)；大世界 8400 ⇒ 42 个
///   x = genRand.Next(200, maxTilesX - 200)
///   y = genRand.Next((int)GenVars.worldSurfaceLow, (int)Main.worldSurface)
///   oceanDepths 命中就换点；候选格必须是"空 + 墙 2/59/244"，若候选格是实心则在
///   ±50 格、步长 2 的盒子里蓄水池式挑一个 (k < worldSurface && 空 && 墙 244) 的点，
///   然后 AddBuriedChest(x, y, 0, notNearOtherChests: true)；最多重试 2000 次。
///
/// 无限世界换算：
///   - 0.005/列的列密度换算成列距 8400/42 = 200：一个 200 宽的地表 chunk 平均正好 1 只，
///     与原版"每 200 列一只"一致；面积口径 0.005×200 列 = 1/chunk，两者相同（地表带很窄，
///     不存在竖直覆盖率的折扣）。
///   - y 落在 [worldSurfaceLow, worldSurface) = [WorldSurfaceBase-20, WorldSurfaceBase)，
///     与 ShiniesPass 的 worldSurfaceLow/High 口径一致。
///   - 原版靠 2000 次重试换成功率；区块版每带一个候选，找不到落脚面这一带就不产箱。
///   - 沙漠/丛林/海洋/沙滩交给各自的专属 pass（沙漠是 Containers2 的沙岩箱，样式 10，
///     不能用 0 号木箱顶替），这里跳过，避免箱种写错。
///   - 箱子必须同时写进 ctx.Chunk.Chests，否则读档后只有 tile 没有 Chest 对象。
/// </summary>
public sealed partial class SurfaceChestsPass : ChunkGenPass
{
    /// <summary>原版 13049 的列密度 0.005，换算成大世界总数 42。</summary>
    private const double VanillaDensityPerColumn = 0.005;

    /// <summary>worldSurfaceLow 相对 WorldSurfaceBase 的偏移（与 ShiniesPass 同口径）。</summary>
    private const int WorldSurfaceLowOffset = 20;

    /// <summary>原版从候选点向下找落脚面可以一直扫；区块版限制在下方 24 格内。</summary>
    private const int SearchDepth = 24;

    /// <summary>箱子锚点最多横跨 2 格，重放邻带时按此半径外扩。</summary>
    private const int ChestReach = ChestPlacementChunk.ChestWidth + 1;

    /// <summary>原版 13099 传的 Style 是 0（木箱），地表带的锚点行必然高于 worldSurface+25。</summary>
    private const int SurfaceChestStyle = 0;

    /// <summary>原版 notNearOtherChests 的近似半径：同 chunk 内 10 格内不再叠第二只。</summary>
    private const int NearOtherChestsRadius = 10;

    private const int SaltColumn = 10401;
    private const int SaltDepth = 10402;

    private static readonly int BandSpacing = ComputeBandSpacing();

    private readonly int _regionalVersion;

    public SurfaceChestsPass() : this(0)
    {
    }

    internal SurfaceChestsPass(int regionalVersion)
        : base("Surface Chests", 0.6f,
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
                GenerateSurfaceChests(layer);
                layer.Publish();
            }
        }
        layer.Project(ctx);
        region.ProjectStructures(ctx, version);
    }

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        int surfaceBase = (int)ctx.WorldSurfaceBase;
        int minY = surfaceBase - WorldSurfaceLowOffset;
        int maxY = surfaceBase;
        if (maxY <= minY || ctx.Geometry.Width <= 0)
        {
            return;
        }

        long chunkStartX = ctx.ChunkStartX;
        long chunkEndX = chunkStartX + ctx.Geometry.Width;
        long firstBand = ChunkGeometry.FloorDiv(chunkStartX - ChestReach, BandSpacing);
        long lastBand = ChunkGeometry.FloorDiv(chunkEndX + ChestReach, BandSpacing);

        for (long band = firstBand; band <= lastBand; band++)
        {
            long globalX = band * BandSpacing + ctx.HashRange(band, SaltColumn, 0, BandSpacing);
            if (!ctx.IsInChunkX(globalX) || !ctx.IsInChunkX(globalX + ChestPlacementChunk.ChestWidth - 1))
            {
                continue;
            }

            BiomeType biome = ctx.BiomeStream.GetBiomeAt(globalX, 0);
            if (biome == BiomeType.Ocean || biome == BiomeType.Beach
                || biome == BiomeType.Desert || biome == BiomeType.Jungle)
            {
                continue;
            }

            int startY = ctx.HashRange(band, SaltDepth, minY, maxY);
            if (!ctx.IsInChunkY(startY))
            {
                continue;
            }

            int localX = ctx.LocalX(globalX);
            int searchTop = ctx.LocalY(startY);
            int localY = ChestPlacementChunk.FindSlot(ctx, localX, searchTop, searchTop + SearchDepth);
            if (localY == int.MinValue)
            {
                continue;
            }

            if (HasNearbyChest(ctx, localX, localY))
            {
                continue;
            }

            ChestPlacementChunk.Place(ctx, localX, localY, SurfaceChestStyle);
            RegisterChest(ctx, ctx.GlobalX(localX), ctx.GlobalY(localY));
        }
    }

    private static int ComputeBandSpacing()
    {
        int count = (int)(GenDensity.VanillaLargeMaxTilesX * VanillaDensityPerColumn);
        if (count <= 0)
        {
            return GenDensity.VanillaLargeMaxTilesX;
        }

        return Math.Max(1, (int)Math.Round(GenDensity.VanillaLargeMaxTilesX / (double)count));
    }

    /// <summary>
    /// 登记箱子的持久化记录（坐标口径 = Chest.x/Chest.y = 左上角），物品留给 loot 层。
    /// </summary>
    private static void RegisterChest(ChunkGenContext ctx, long globalX, int globalY)
    {
        List<StoredChest> chests = ctx.Chunk.Chests;
        for (int i = 0; i < chests.Count; i++)
        {
            if (chests[i].GlobalX == globalX && chests[i].Y == globalY)
            {
                return;
            }
        }

        chests.Add(new StoredChest
        {
            GlobalX = globalX,
            Y = globalY,
            Name = string.Empty
        });
    }

    /// <summary>
    /// notNearOtherChests 的区块版近似：原版扫的是世界坐标下的一个盒子，
    /// 区块版只看得见本 chunk 的箱子记录，够挡住"同一处地表叠两只"这种明显情况。
    /// </summary>
    private static bool HasNearbyChest(ChunkGenContext ctx, int localX, int localY)
    {
        long globalX = ctx.GlobalX(localX);
        int globalY = ctx.GlobalY(localY);
        List<StoredChest> chests = ctx.Chunk.Chests;
        for (int i = 0; i < chests.Count; i++)
        {
            StoredChest chest = chests[i];
            if (Math.Abs(chest.GlobalX - globalX) <= NearOtherChestsRadius
                && Math.Abs(chest.Y - globalY) <= NearOtherChestsRadius)
            {
                return true;
            }
        }

        return false;
    }
}
