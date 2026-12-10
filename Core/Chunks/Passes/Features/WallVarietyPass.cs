using System;
using System.Collections.Generic;
using Terraria;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>洞壁使用区域输入和微光位置重放漫填与墙帧。</summary>
/// <remarks>
/// 以下为旧生成版本的实现记录。
/// 腔壁变色团。对应原版 "Wall Variety"（AddGenPasses，WorldGen.cs:12737-12808）。
///
/// 原版流程：整图撒 300 * (面积 / 5040000) 个落点，每点：
///   1. 落点 (X,Y) 从 RandomWorldPoint((int)worldSurface, 2, 190, 2) 抽取，
///      即 X ∈ [2, maxTilesX-2)、Y ∈ [worldSurface, maxTilesY-190)；
///   2. 落点必须是 JungleGrass(60)，或 Stone(1) 且正上方无背景墙，否则这一抽作废；
///   3. 落点上方必须没图格；从落点上方 FloodFill(1000) 走非实心格收集形状；
///      形状格数必须 &gt; 50，且形状不得接触 147/161/396/397/70/191；
///   4. 通过则把墙铺在 OuterOutline(useDiagonals, useInterior) 上：
///      形状自身的格 + 形状外一圈（八方向）的格，遇到已有 87 LihzahrdBrickUnsafe 跳过。
///   墙号：60 → 204..207 JungleUnsafe；Stone 且 y &lt; rockLayer → 196..199 DirtUnsafe；
///        y &gt;= lavaLine → 208..211 LavaUnsafe；其余 → 212..215 RocksUnsafe（remix 世界另行换序）。
///
/// 旧版本路径：
///   - 原版数量与整图面积成正比（300 / 5040000 = 每 30000 格 1.79 团）。这里折算成
///     「每 chunk 期望团数」再按全局 X 分带：bandSpacing = chunk 宽 / 1.79，
///     每带一团、团的一切参数（含落点 X）只由 band 决定，任何 chunk 都能独立重放；
///   - 落点必须落在本 chunk：FloodFill 的形状与「上方是否空」都只在本 chunk 内可读，
///     跨 chunk 归邻居算会得到两套形状，接缝处拼不起来；
///   - FloodFill 裁到本 chunk（容量仍按原版 1000）：形状跑到 chunk 边界就被截断，
///     截断后格数若仍 &gt; 50 会照常铺墙，边界处这一段是断口——这是不跨 chunk 读腔体连通性的代价；
///   - 原版用 60 判断丛林分支；这里仍看落点图格本身（落点归本 chunk，读得到），
///     不用群系近似，避免丛林边缘的腔体被误铺成非丛林墙；
///   - 原版把两段 IsTouching 串联（A 含 60、B 不含），串联语义是 A&amp;&amp;B，等价于 B：
///     60 只在同时接触 B 时才有意义，所以判定集取 B；
///   - 微光池排除已实现：区域批次从 ShimmerVersion 的 batch 取站点坐标，按 shimmerRadius=150 跳过
///     落点在池内的 wall 团（见 RegionalTerrain.WallVariety 的 GenerateWallVariety 参数）。
/// </remarks>
public sealed class WallVarietyPass : ChunkGenPass
{
    /// <summary>chunk 覆盖的格数（200×150），用于把整图密度折算成每 chunk 团数。</summary>
    private const double ChunkTiles = 200.0 * 150.0;

    /// <summary>原版密度：每 5040000 格 300 团。</summary>
    private const double PatchCountPerArea = 300.0 / 5040000.0;

    /// <summary>原版 RandomWorldPoint 在底部留的 190 格。</summary>
    private const int BottomReserve = 190;

    /// <summary>带间距下限，与 PatchScatterChunk / TileRunnerChunk 的调用方保持一致。</summary>
    private const int MinBandSpacing = 8;

    /// <summary>原版 ShapeFloodFill(1000)：形状容量上限。</summary>
    private const int FloodCapacity = 1000;

    /// <summary>原版 `shapeData.Count &gt; 50`。</summary>
    private const int MinShapeCells = 51;

    /// <summary>四组墙各 4 个变体，对应原版 196/204/208/212 + genRand.Next(4)。</summary>
    private const int VariantCount = 4;

    /// <summary>原版 SkipWalls(87)：蜥蜴砖墙不参与变色。</summary>
    private const ushort SkipWall = WallID.LihzahrdBrickUnsafe;

    private const int SaltX = 14701;
    private const int SaltY = 14702;
    private const int SaltVariant = 14703;
    private const int SaltRemixOrder = 14704;

    private static readonly int[] NeighborOffsetX = { -1, 1, 0, 0, -1, 1, -1, 1 };
    private static readonly int[] NeighborOffsetY = { 0, 0, -1, 1, -1, -1, 1, 1 };

    private readonly int _regionalVersion;

    public WallVarietyPass() : this(0)
    {
    }

    public WallVarietyPass(int regionalVersion)
        : base("Wall Variety", 1.0f,
            category: regionalVersion > 0 ? PassCategory.TerrainShape : PassCategory.SurfaceDecoration,
            readScope: regionalVersion > 0 ? PassReadScope.GlobalLogicalWorld : PassReadScope.TargetChunkOnly,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: regionalVersion > 0 ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
    {
        _regionalVersion = regionalVersion;
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (_regionalVersion > 0) ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyBatch(ctx, _regionalVersion);
        else ApplyLegacy(ctx);
    }

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;
        if (width <= 0 || height <= 0 || ctx.MaxTilesY <= BottomReserve + 1)
        {
            return;
        }

        int minY = (int)ctx.WorldSurfaceBase;
        int maxY = ctx.MaxTilesY - BottomReserve;
        if (maxY <= minY + 1)
        {
            return;
        }

        int bandSpacing = Math.Max(MinBandSpacing, (int)Math.Round(width / (PatchCountPerArea * ChunkTiles)));

        long chunkStartX = ctx.ChunkStartX;
        long chunkEndX = chunkStartX + width;
        long firstBand = ChunkGeometry.FloorDiv(chunkStartX, bandSpacing);
        long lastBand = ChunkGeometry.FloorDiv(chunkEndX - 1, bandSpacing);

        byte[] inShape = new byte[width * height];
        bool[] queued = new bool[width * height];
        List<int> shape = new List<int>(FloodCapacity);
        Queue<int> frontier = new Queue<int>(FloodCapacity);

        for (long band = firstBand; band <= lastBand; band++)
        {
            long targetX = band * bandSpacing + ctx.HashRange(band, SaltX, 0, bandSpacing);
            if (!ctx.IsInChunkX(targetX))
            {
                // 落点归本带起始格所属的那个 chunk 处理，其他 chunk 不重放同一个团。
                continue;
            }

            int targetY = ctx.HashRange(band, SaltY, minY, maxY);
            int localX = ctx.LocalX(targetX);
            int localY = ctx.LocalY(targetY);
            if (localY <= 0 || localY >= height)
            {
                continue;
            }

            TileSnapshot tile = ctx.Chunk[localX, localY];
            TileSnapshot above = ctx.Chunk[localX, localY - 1];
            ushort wall = ResolveWall(ctx, band, tile, above, targetY);
            if (wall == 0 || !tile.HasTile || above.HasTile)
            {
                continue;
            }

            if (!FillShape(ctx, localX, localY - 1, inShape, queued, shape, frontier))
            {
                ClearMask(inShape, shape);
                continue;
            }

            if (shape.Count >= MinShapeCells)
            {
                ApplyWalls(ctx, shape, inShape, wall);
            }

            ClearMask(inShape, shape);
        }
    }

    /// <summary>
    /// 按落点图格与原版深度规则决定这一团用哪一组墙；返回 0 表示这一抽作废（不是丛林草也不是石头）。
    /// 变体号在原版是团级一次抽取（num4 = base + genRand.Next(4)），这里同样团级决定。
    /// </summary>
    private static ushort ResolveWall(
        ChunkGenContext ctx,
        long band,
        TileSnapshot tile,
        TileSnapshot above,
        int targetY)
    {
        if (!tile.HasTile)
        {
            return 0;
        }

        int variant = ctx.HashRange(band, SaltVariant, 0, VariantCount);

        if (tile.TileType == TileID.JungleGrass)
        {
            return (ushort)(WallID.JungleUnsafe1 + variant);
        }

        if (tile.TileType != TileID.Stone || above.WallType != 0)
        {
            return 0;
        }

        int rockLayer = (int)ctx.RockLayerBase;
        if (!WorldGen.remixWorldGen)
        {
            if (targetY < rockLayer)
            {
                return (ushort)(WallID.DirtUnsafe1 + variant);
            }

            if (targetY >= ctx.LavaLine)
            {
                return (ushort)(WallID.LavaUnsafe1 + variant);
            }

            return (ushort)(WallID.RocksUnsafe1 + variant);
        }

        // remix 世界：岩层判据整体下移，岩浆层与岩石层按 1/2 概率互换。
        if (targetY > rockLayer)
        {
            return (ushort)(WallID.DirtUnsafe1 + variant);
        }

        if (targetY <= ctx.LavaLine || (ctx.Hash(band, SaltRemixOrder) & 1) != 0)
        {
            return (ushort)(WallID.RocksUnsafe1 + variant);
        }

        return (ushort)(WallID.LavaUnsafe1 + variant);
    }

    /// <summary>
    /// 原版 ShapeFloodFill(1000) + IsNotSolid + 两条 IsTouching 的组合：
    /// 从落点上方走非实心格收集形状；形状只要接触 147/161/396/397/70/191 就整团作废。
    /// 返回 false 表示形状作废或为空。
    /// </summary>
    private static bool FillShape(
        ChunkGenContext ctx,
        int startX,
        int startY,
        byte[] inShape,
        bool[] queued,
        List<int> shape,
        Queue<int> frontier)
    {
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;
        bool invalid = false;

        int startIndex = startY * width + startX;
        queued[startIndex] = true;
        frontier.Enqueue(startIndex);

        while (frontier.Count > 0 && shape.Count < FloodCapacity)
        {
            int index = frontier.Dequeue();
            int x = index % width;
            int y = index / width;

            inShape[index] = 1;
            shape.Add(index);

            if (TouchesBlocker(ctx, x, y))
            {
                invalid = true;
            }

            for (int i = 0; i < NeighborOffsetX.Length; i++)
            {
                int nx = x + NeighborOffsetX[i];
                int ny = y + NeighborOffsetY[i];
                if (nx < 0 || nx >= width || ny < 0 || ny >= height)
                {
                    continue;
                }

                int nIndex = ny * width + nx;
                if (queued[nIndex] || inShape[nIndex] != 0)
                {
                    continue;
                }

                if (IsSolid(ctx.Chunk[nx, ny]))
                {
                    continue;
                }

                queued[nIndex] = true;
                frontier.Enqueue(nIndex);
            }
        }

        frontier.Clear();
        for (int i = 0; i < queued.Length; i++)
        {
            queued[i] = false;
        }

        if (shape.Count == 0 || invalid)
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// 原版 Actions.PlaceWall 的落点：OuterOutline(useDiagonals, useInterior) =
    /// 形状自身每一格 + 形状外一圈（八方向）的格；已有 87 的格跳过。
    /// </summary>
    private static void ApplyWalls(ChunkGenContext ctx, List<int> shape, byte[] inShape, ushort wall)
    {
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;

        for (int i = 0; i < shape.Count; i++)
        {
            int index = shape[i];
            int x = index % width;
            int y = index / width;
            PlaceWall(ctx, x, y, wall);

            for (int d = 0; d < NeighborOffsetX.Length; d++)
            {
                int nx = x + NeighborOffsetX[d];
                int ny = y + NeighborOffsetY[d];
                if (nx < 0 || nx >= width || ny < 0 || ny >= height)
                {
                    continue;
                }

                if (inShape[ny * width + nx] != 0)
                {
                    continue;
                }

                PlaceWall(ctx, nx, ny, wall);
            }
        }
    }

    private static void PlaceWall(ChunkGenContext ctx, int localX, int localY, ushort wall)
    {
        TileSnapshot tile = ctx.Chunk[localX, localY];
        if (tile.WallType == SkipWall || tile.WallType == wall)
        {
            return;
        }

        tile.WallType = wall;
        tile.WallColor = 0;
        ctx.Chunk[localX, localY] = tile;
    }

    /// <summary>形状接触这些图格就整团作废（原版第二条 IsTouching）：雪、冰、沙岩、硬化沙、蘑菇草、生命木。</summary>
    private static bool TouchesBlocker(ChunkGenContext ctx, int localX, int localY)
    {
        if (IsBlocker(ctx.Chunk[localX, localY].TileType))
        {
            return true;
        }

        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;
        for (int d = 0; d < NeighborOffsetX.Length; d++)
        {
            int nx = localX + NeighborOffsetX[d];
            int ny = localY + NeighborOffsetY[d];
            if (nx < 0 || nx >= width || ny < 0 || ny >= height)
            {
                continue;
            }

            if (IsBlocker(ctx.Chunk[nx, ny].TileType))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsBlocker(ushort tileType)
    {
        return tileType == TileID.SnowBlock
            || tileType == TileID.IceBlock
            || tileType == TileID.Sandstone
            || tileType == TileID.HardenedSand
            || tileType == TileID.MushroomGrass
            || tileType == TileID.LivingWood;
    }

    /// <summary>原版 Modifiers.IsNotSolid 的补集：激活且 tileSolid 才算实心。</summary>
    private static bool IsSolid(TileSnapshot tile)
    {
        if (!tile.HasTile)
        {
            return false;
        }

        ushort type = tile.TileType;
        return type < Main.tileSolid.Length && Main.tileSolid[type];
    }

    private static void ClearMask(byte[] inShape, List<int> shape)
    {
        for (int i = 0; i < shape.Count; i++)
        {
            inShape[shape[i]] = 0;
        }

        shape.Clear();
    }
}
