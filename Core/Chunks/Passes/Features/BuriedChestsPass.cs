using System;
using System.Collections.Generic;
using Terraria;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Shared;
using TerrariaInfiniteWorld.Core.Persistence;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 地下埋藏宝箱（洞穴层 + 地狱）。对应原版 "Buried Chests"（WorldGen.cs:12941-13045）。
///
/// 原版这一段其实混了四件事：洞穴宝箱、地狱宝箱、洞穴小屋、沙漠小屋。后两件是结构，
/// 属于 CaveHouseBiome.Place（12915/13036），不在本 pass 的职责里；本 pass 只做前两件：
///
///   洞穴宝箱（12965-12984）：num = CaveChestCount
///     x = genRand.Next(20, maxTilesX - 20)
///     y = genRand.Next((int)((worldSurfaceHigh + 20.0 + rockLayer) / 2.0), maxTilesY - 230)
///     地牢墙 / 墙 87 / oceanDepths 命中就换点；AddBuriedChest(x, y, 0, notNearOtherChests:false)
///
///   地狱宝箱（12986-13000）：num = UnderworldChestCount
///     y = genRand.Next(Main.UnderworldLayer, maxTilesY - 50)；地牢墙命中就换点
///
///   AddBuriedChest(32792 起) 的行为：沿该列向下找第一个实心块 k，箱子占 k-2..k-1 两行
///   （PlaceChest 的锚点是 k-1，顶行是 k-2），因此箱子正好坐在实心地面上；
///   样式在 32875-32883 决定：k >= worldSurface+25 用 1（金箱），否则 0（木箱）；
///   32834 判到 k > maxTilesY-205 时是地狱箱，样式 4。
///
/// 无限世界换算：
///   - 原版计数来自 WorldGenRange 配置（"CaveChestCount"/"UnderworldChestCount"），
///     这两段配置在提供的源码里没有；此处用工程内基准 GenDensity.BuriedChests = 180
///     （大世界总地下宝箱数），按 165 / 15 拆成洞穴与地狱两档（地狱远少于洞穴）。
///     列距 = 8400 / count：洞穴 51 列，地狱 560 列。
///   - 深度在带内均匀抽取：chunk 在带内的期望数自动等于 count×chunkArea/bandArea，
///     再乘带的世界高度占比就回到 count/336（= 面积密度口径），两种口径一致。
///   - 原版 10000 次重试换成功率；区块版每带只有一个候选，找不到落脚面这一带就不产箱。
///   - 箱子必须同时写进 ctx.Chunk.Chests：持久化只存 StoredChest（位置 + 名称 + 物品），
///     光写 tile 的话读档后箱子会变成"没有 Chest 对象的空壳"，开箱即崩/丢内容。
/// </summary>
public sealed partial class BuriedChestsPass : ChunkGenPass
{
    /// <summary>洞穴宝箱数（大世界基准，见类注释）。</summary>
    private const int CaveChestCount = 165;

    /// <summary>地狱宝箱数（大世界基准，见类注释）。</summary>
    private const int UnderworldChestCount = 15;

    /// <summary>worldSurfaceHigh 相对 WorldSurfaceBase 的偏移，与 ShiniesPass/原版同口径。</summary>
    private const int WorldSurfaceBandHalfWidth = 20;

    /// <summary>原版洞穴宝箱 y 上界 maxTilesY-230。</summary>
    private const int CaveBottomMargin = 230;

    /// <summary>原版地狱宝箱 y 上界 maxTilesY-50。</summary>
    private const int UnderworldBottomMargin = 50;

    /// <summary>原版 Main.UnderworldLayer 的近似：世界底部 200 行是地狱。</summary>
    private const int UnderworldLayerOffset = 200;

    /// <summary>原版 AddBuriedChest 从 y 一直扫到 maxTilesY-10；区块版限制在下方 80 格内。</summary>
    private const int SearchDepth = 80;

    /// <summary>箱子锚点最多横跨 2 格，重放邻带时按此半径外扩。</summary>
    private const int ChestReach = ChestPlacementChunk.ChestWidth + 1;

    /// <summary>Containers(21) 的样式：0 = 木箱（地表档），1 = 金箱（地下），4 = 地狱箱。</summary>
    private const int StyleWooden = 0;
    private const int StyleGold = 1;
    private const int StyleHell = 4;

    private const int SaltCaveColumn = 10301;
    private const int SaltCaveDepth = 10302;
    private const int SaltUnderworldColumn = 10303;
    private const int SaltUnderworldDepth = 10304;

    private static readonly int CaveSpacing = ComputeSpacing(CaveChestCount);
    private static readonly int UnderworldSpacing = ComputeSpacing(UnderworldChestCount);

    private readonly int _regionalVersion;

    public BuriedChestsPass() : this(0)
    {
    }

    internal BuriedChestsPass(int regionalVersion)
        : base("Buried Chests", 0.6f,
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
        region.ProjectStructures(ctx, version);
    }

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        int surfaceBase = (int)ctx.WorldSurfaceBase;
        int rockBase = (int)ctx.RockLayerBase;
        int maxTilesY = ctx.MaxTilesY;
        if (surfaceBase <= 0 || maxTilesY < 400 || ctx.Geometry.Width <= 0)
        {
            return;
        }

        // 原版 12973：(int)((worldSurfaceHigh + 20.0 + rockLayer) / 2.0)，worldSurfaceHigh = surface + 20。
        int caveMinY = (int)((surfaceBase + WorldSurfaceBandHalfWidth + 20.0 + rockBase) / 2.0);
        int caveMaxY = maxTilesY - CaveBottomMargin;
        if (caveMaxY > caveMinY)
        {
            ScatterCaveChests(ctx, caveMinY, caveMaxY);
        }

        // 原版 12994：y ∈ [Main.UnderworldLayer, maxTilesY - 50)。
        int hellMinY = maxTilesY - UnderworldLayerOffset;
        int hellMaxY = maxTilesY - UnderworldBottomMargin;
        if (hellMaxY > hellMinY)
        {
            ScatterUnderworldChests(ctx, hellMinY, hellMaxY);
        }

        // 两个子段都可能往同一位置放箱（洞穴带与地狱带不重叠，但边界列可能撞），
        // 统一在最后去重，避免同格出现两条 StoredChest。
        DeduplicateChests(ctx);
    }

    private static void ScatterCaveChests(ChunkGenContext ctx, int minY, int maxY)
    {
        long chunkStartX = ctx.ChunkStartX;
        long chunkEndX = chunkStartX + ctx.Geometry.Width;
        long firstBand = ChunkGeometry.FloorDiv(chunkStartX - ChestReach, CaveSpacing);
        long lastBand = ChunkGeometry.FloorDiv(chunkEndX + ChestReach, CaveSpacing);

        for (long band = firstBand; band <= lastBand; band++)
        {
            long globalX = band * CaveSpacing + ctx.HashRange(band, SaltCaveColumn, 0, CaveSpacing);
            if (!ctx.IsInChunkX(globalX) || !ctx.IsInChunkX(globalX + ChestPlacementChunk.ChestWidth - 1))
            {
                continue;
            }

            // 原版 12979 排除 oceanDepths；无限世界没有世界边缘，改为排除海洋/沙滩群系。
            BiomeType biome = ctx.BiomeStream.GetBiomeAt(globalX, 0);
            if (biome == BiomeType.Ocean || biome == BiomeType.Beach)
            {
                continue;
            }

            int startY = ctx.HashRange(band, SaltCaveDepth, minY, maxY);
            if (!ctx.IsInChunkY(startY))
            {
                continue;
            }

            int localX = ctx.LocalX(globalX);
            if (IsDungeonWall(ctx.Chunk[localX, ctx.LocalY(startY)]))
            {
                continue;
            }

            int searchTop = ctx.LocalY(startY);
            int localY = ChestPlacementChunk.FindSlot(ctx, localX, searchTop, searchTop + SearchDepth);
            if (localY == int.MinValue)
            {
                continue;
            }

            // 原版 32875：锚点行（箱子底行）低于 worldSurface+25 用金箱，否则用 0 号木箱。
            int anchorGlobalY = ctx.GlobalY(localY) + ChestPlacementChunk.ChestHeight;
            int style = anchorGlobalY >= ctx.WorldSurfaceBase + 25.0 ? StyleGold : StyleWooden;

            PlaceAndRegister(ctx, localX, localY, style);
        }
    }

    private static void ScatterUnderworldChests(ChunkGenContext ctx, int minY, int maxY)
    {
        long chunkStartX = ctx.ChunkStartX;
        long chunkEndX = chunkStartX + ctx.Geometry.Width;
        long firstBand = ChunkGeometry.FloorDiv(chunkStartX - ChestReach, UnderworldSpacing);
        long lastBand = ChunkGeometry.FloorDiv(chunkEndX + ChestReach, UnderworldSpacing);

        for (long band = firstBand; band <= lastBand; band++)
        {
            long globalX = band * UnderworldSpacing + ctx.HashRange(band, SaltUnderworldColumn, 0, UnderworldSpacing);
            if (!ctx.IsInChunkX(globalX) || !ctx.IsInChunkX(globalX + ChestPlacementChunk.ChestWidth - 1))
            {
                continue;
            }

            int startY = ctx.HashRange(band, SaltUnderworldDepth, minY, maxY);
            if (!ctx.IsInChunkY(startY))
            {
                continue;
            }

            int localX = ctx.LocalX(globalX);
            if (IsDungeonWall(ctx.Chunk[localX, ctx.LocalY(startY)]))
            {
                continue;
            }

            int searchTop = ctx.LocalY(startY);
            int localY = ChestPlacementChunk.FindSlot(ctx, localX, searchTop, searchTop + SearchDepth);
            if (localY == int.MinValue)
            {
                continue;
            }

            PlaceAndRegister(ctx, localX, localY, StyleHell);
        }
    }

    private static void PlaceAndRegister(ChunkGenContext ctx, int localX, int localY, int style)
    {
        ChestPlacementChunk.Place(ctx, localX, localY, style);
        RegisterChest(ctx, ctx.GlobalX(localX), ctx.GlobalY(localY));
    }

    /// <summary>
    /// 登记箱子的持久化记录。StoredChest 的坐标与 Chest.x/Chest.y 同口径：左上角的格
    /// （Chest.CreateChest 收的就是顶行，见 PlaceChestDirect 的 y-1）。
    /// 物品留空：原版 AddBuriedChest 放置时就填战利品，区块版把战利品留给 loot 层，
    /// 这里只保证"tile 与 Chest 对象成对存在"，否则读档会丢箱子。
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

    private static void DeduplicateChests(ChunkGenContext ctx)
    {
        List<StoredChest> chests = ctx.Chunk.Chests;
        for (int i = chests.Count - 1; i >= 1; i--)
        {
            for (int j = i - 1; j >= 0; j--)
            {
                if (chests[i].GlobalX == chests[j].GlobalX && chests[i].Y == chests[j].Y)
                {
                    chests.RemoveAt(i);
                    break;
                }
            }
        }
    }

    private static bool IsDungeonWall(TileSnapshot tile)
    {
        return tile.WallType < Main.wallDungeon.Length && Main.wallDungeon[tile.WallType];
    }

    private static int ComputeSpacing(int count)
    {
        if (count <= 0)
        {
            return GenDensity.VanillaLargeMaxTilesX;
        }

        return Math.Max(1, (int)Math.Round(GenDensity.VanillaLargeMaxTilesX / (double)count));
    }
}
