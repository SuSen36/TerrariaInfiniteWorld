using System;
using System.Collections.Generic;
using Terraria;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 蜘蛛洞穴。对应原版 "Spider Caves"（WorldGen.cs:13240-13291）。
///
/// 原版参数（13244-13284）：
///   num2 = (int)(maxTilesX * 0.005)；大世界 8400 ⇒ 42 个巢
///   x = genRand.Next(200, maxTilesX - 200)
///   y = genRand.Next((int)(worldSurface + rockLayer) / 2, maxTilesY - 230)
///   countTiles(x, y) 要求附近实心格数落在 [500, 3500)（maxTileCount = 3500），最多重试
///   maxTilesX/2 次；成功后 Spread.Spider(x, y)。
///
/// Spread.Spider（588-734）是**无界洪水填充**：从起点 BFS，遇到「实心或已有墙」就停，
/// 否则把该格墙刷成 62（蜘蛛墙）并继续向四邻扩散；空格里再按概率撒蛛网/罐/小堆。
/// 也就是说它会把与起点连通的**整条洞穴系统**都变成蜘蛛洞，这是原版蜘蛛洞格外大的原因。
///
/// 区块版：
///   - 数量按面积密度折算成列距 8400/42 = 200；深度在带内哈希抽取，chunk 内期望数
///     自动等于 42×chunkArea/bandArea，再乘带的世界高度占比就回到 42/336（面积口径）。
///   - 洪水填充裁到本 chunk：越界邻格视为"实心/已有墙"（与相邻 chunk 在接缝处各自收边，
///     不会互相读未生成数据），并设访问上限 <see cref="MaxVisitedCells"/> 防止
///     单条带吃满一整块预算。
///   - countTiles 的 500..3500 实心格约束无法在无限世界重试达成，改成"候选点必须落在
///     洞内（非实心）"：BFS 只有在洞穴里才有意义，落在实心岩体里的候选直接放弃。
///   - 蛛网（51）按 1/<see cref="WebChance"/> 撒在"下方有实地"的洞里，复现原版
///     PlaceTile(..., 187 ...) 那一档的视觉效果；巢内宝箱/罐/小堆属于 loot 与装饰层，
///     不在本 pass 写（原版 682/686/697/702 行）。
/// </summary>
public sealed partial class SpiderCavesPass : StructurePass
{
    /// <summary>原版 13245：maxTilesX * 0.005，大世界 42 个。</summary>
    private const int SpiderCaveCount = 42;

    /// <summary>原版 Spread.Spider 的 b：蜘蛛墙的墙 id。</summary>
    private const ushort SpiderWall = 62;

    /// <summary>51 = 蛛网。</summary>
    private const ushort CobwebTile = 51;

    /// <summary>单条带的 BFS 访问上限：原版填满整条洞，区块版必须给每 chunk 定预算。</summary>
    private const int MaxVisitedCells = 2500;

    /// <summary>洞里每 N 个可站立格撒一层蛛网，对应原版 1/3 概率的两级判定。</summary>
    private const int WebChance = 3;

    /// <summary>原版 y 上界 maxTilesY-230。</summary>
    private const int BottomMargin = 230;

    private const int SaltColumn = 10801;
    private const int SaltDepth = 10802;
    private const int SaltWeb = 10803;

    private static readonly int BandSpacing = ComputeBandSpacing();

    private readonly int _regionalVersion;

    public SpiderCavesPass() : this(0)
    {
    }

    internal SpiderCavesPass(int regionalVersion)
        : base("Spider Caves", StructureType.Custom, 30, 1.0f,
        writeScope: regionalVersion > 0 ? PassWriteScope.TargetChunkOnly : PassWriteScope.CrossChunkDirectWrite)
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
        int maxY = ctx.MaxTilesY - BottomMargin;
        if (surfaceBase <= 0 || ctx.Geometry.Width <= 0)
        {
            return;
        }

        // 原版 13260：(int)(worldSurface + rockLayer) / 2：强制转换只作用于和。
        int minY = (int)(surfaceBase + rockBase) / 2;
        if (maxY <= minY)
        {
            return;
        }

        long chunkStartX = ctx.ChunkStartX;
        long chunkEndX = chunkStartX + ctx.Geometry.Width;
        long firstBand = ChunkGeometry.FloorDiv(chunkStartX - BandSpacing, BandSpacing);
        long lastBand = ChunkGeometry.FloorDiv(chunkEndX + BandSpacing, BandSpacing);

        for (long band = firstBand; band <= lastBand; band++)
        {
            long globalX = band * BandSpacing + ctx.HashRange(band, SaltColumn, 0, BandSpacing);
            if (!ctx.IsInChunkX(globalX))
            {
                continue;
            }

            int startY = ctx.HashRange(band, SaltDepth, minY, maxY);
            if (!ctx.IsInChunkY(startY))
            {
                continue;
            }

            int localX = ctx.LocalX(globalX);
            int localY = ctx.LocalY(startY);

            // 候选点落在实心岩体里时，BFS 一步就撞墙，整条带等于白跑；直接放弃比"挖进去"更保守。
            if (ctx.Chunk[localX, localY].HasTile)
            {
                continue;
            }

            PaintNest(ctx, globalX, startY, band);
        }
    }

    private static int ComputeBandSpacing()
    {
        return Math.Max(1, (int)Math.Round(GenDensity.VanillaLargeMaxTilesX / (double)SpiderCaveCount));
    }

    /// <summary>
    /// 对应 Spread.Spider 的 BFS：洞内的格子刷蜘蛛墙（可附带蛛网），实心/有墙的格子只补墙。
    /// 越界（出本 chunk）的邻格不入队，因此填充不会读到未生成的图格。
    /// </summary>
    private static void PaintNest(ChunkGenContext ctx, long startX, int startY, long band)
    {
        var queue = new Queue<(int X, int Y)>();
        var visited = new HashSet<long>();
        queue.Enqueue((ctx.LocalX(startX), ctx.LocalY(startY)));

        int visitedCount = 0;
        int webCounter = 0;

        while (queue.Count > 0 && visitedCount < MaxVisitedCells)
        {
            (int x, int y) = queue.Dequeue();
            long key = Key(x, y);
            if (!visited.Add(key))
            {
                continue;
            }

            visitedCount++;
            TileSnapshot tile = ctx.Chunk[x, y];

            if (tile.HasTile || tile.WallType != 0)
            {
                // 原版 666-669：贴着洞穴的实心面只在没有墙时补一层蜘蛛墙。
                if (tile.HasTile && tile.WallType == 0)
                {
                    tile.WallType = SpiderWall;
                    ctx.Chunk[x, y] = tile;
                }

                continue;
            }

            tile.WallType = SpiderWall;

            // 原版 678-688：下方有实地才撒装饰。区块版只留蛛网，罐/宝箱归 loot 层。
            bool standing = IsSolid(ctx, x, y + 1);
            if (standing)
            {
                webCounter++;
                if (webCounter % WebChance == 0 && ctx.HashRange(band, SaltWeb + webCounter, 0, 2) == 0)
                {
                    tile.HasTile = true;
                    tile.TileType = CobwebTile;
                    tile.FrameX = 0;
                    tile.FrameY = 0;
                    tile.Slope = 0;
                    tile.HalfBlock = false;
                }
            }

            ctx.Chunk[x, y] = tile;

            Enqueue(ctx, queue, x - 1, y);
            Enqueue(ctx, queue, x + 1, y);
            Enqueue(ctx, queue, x, y - 1);
            Enqueue(ctx, queue, x, y + 1);
        }
    }

    /// <summary>越界不入队：邻 chunk 的地形由那边的同一条带重放出来，接缝两侧结论一致。</summary>
    private static void Enqueue(ChunkGenContext ctx, Queue<(int X, int Y)> queue, int x, int y)
    {
        if (x < 0 || x >= ctx.Geometry.Width || y < 0 || y >= ctx.Geometry.Height)
        {
            return;
        }

        queue.Enqueue((x, y));
    }

    private static long Key(int x, int y) => ((long)x << 32) ^ (uint)y;

    private static bool IsSolid(ChunkGenContext ctx, int localX, int localY)
    {
        if (localX < 0 || localX >= ctx.Geometry.Width || localY < 0 || localY >= ctx.Geometry.Height)
        {
            return false;
        }

        TileSnapshot tile = ctx.Chunk[localX, localY];
        return tile.HasTile && Main.tileSolid[tile.TileType];
    }
}
