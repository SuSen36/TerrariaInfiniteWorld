using System;
using System.Collections.Generic;
using Terraria;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 苔藓。对应原版 "Moss"（WorldGen.cs:13337-13563）。
///
/// 原版这一段是六件独立的事，参数逐字：
///   1. randMoss（6590-6607）：world 级摇三种苔藓色 mossType[0..2]（0..4 互不相同），
///      neonMossType 从 {539,536,534,625} 里取一个。
///   2. setMoss（6732-6738）：按 x 落在世界宽度的 1/3、2/3 分界选 mossType 下标，
///      mossWall = 54 + mossType[i]，mossTile = 179 + mossType[i]。
///   3. 霓虹苔藓（13349-13435）：num = maxTilesX/2100（大世界 4）块，y ∈ [rockLayer+40, lavaLine-40)，
///      附近 ±50 内出现 70/60/367/368/161/147/396/397/地牢砖就换点；成功后 neonMossBiome
///      （6609-6730）做半径 60..80 ×(maxTilesX/4200) 的游走团，把露头石头刷成霓虹苔。
///   4. 苔藓斑块（13437-13464）：maxTilesX*0.01（84）个，y ∈ [mid(surface,rock), waterLine)，
///      setMoss + Spread.Moss（364-459 的无界 BFS：洞内刷苔藓墙，实心面把 1 号石刷成 mossTile）。
///   5. 逐列点苔（13465-13521）：三档。
///      a. maxTilesX 次（每列一次），y ∈ [mid, lavaLine)，type == 1 → 直接改成 mossTile；
///      b. maxTilesX*0.05（420）次，同带，要求 type == 1 且四邻有空位；
///      c. maxTilesX*0.065（546）次，y ∈ [waterLine, UnderworldLayer)，四邻有空位且 ±25 内
///         岩浆格 > 20 → 改成 381（岩浆苔）。
///   6. 邻格扩散（13522-13561）：全图扫描，凡是 Main.tileMoss 的格，把四邻的 1 号石也刷成同种苔。
///
/// 无限世界换算：
///   - 世界宽度不存在，setMoss 的 1/3、2/3 分界改为**周期化**（周期 = 大型世界宽度 8400），
///     这样三种苔藓色仍沿 X 方向各占三分之一，跨 chunk 恒定。
///   - 数量/密度换算成列距（8400/count 或 1/density）：斑块 100 列、霓虹 2100 列、
///     逐列点苔每列一次、露头苔 20 列、岩浆苔 15 列；深度在带内哈希抽取，
///     chunk 内期望数自动等于 count×chunkArea/bandArea，世界平均回到 count/336。
///   - 原版的 countTiles 门槛（10..2500 且无岩浆无冰）无法重试达成，改为"候选点必须在洞内"。
///   - 斑块的 Spread.Moss 是无界 BFS，区块版裁到本 chunk 并设访问上限
///     <see cref="MaxPatchCells"/>；接缝两侧各自收边，不会互相读未生成的图格。
///   - 以下"不实现"仅限 `ApplyLegacy` 简化路径：tenthAnniversary 的 justNeon 分支、
///     remix/drunk/getGood 的换点规则；当前区域版本在 RegionalTerrain.LateMoss.cs:62-78 已实现。
///     shimmer 距离保护两条路径均不实现（无限世界没有 shimmerPosition 全局点）。
/// </summary>
public sealed partial class MossPass : ChunkGenPass
{
    /// <summary>大型世界宽度：setMoss 的三分之一分界按它周期化。</summary>
    private const int MossPeriod = GenDensity.VanillaLargeMaxTilesX;

    /// <summary>苔藓色带宽度 = 8400 / 3。</summary>
    private const int MossBandWidth = MossPeriod / 3;

    /// <summary>普通苔藓图格基址（原版 setMoss：179 + mossType）。</summary>
    private const int MossTileBase = 179;

    /// <summary>普通苔藓墙基址（原版 setMoss：54 + mossType）。</summary>
    private const int MossWallBase = 54;

    /// <summary>1 = 石头；苔藓只长在石头上（原版 13469/13480/13496 的 type == 1）。</summary>
    private const ushort StoneTile = 1;

    /// <summary>381 = 岩浆苔。</summary>
    private const ushort LavaMossTile = 381;

    /// <summary>原版 neonMossBiome 的四色候选（6592）。</summary>
    private static readonly ushort[] NeonMossTiles = { 539, 536, 534, 625 };

    /// <summary>斑块 BFS 的访问上限：原版会铺满整条洞，区块版必须给每 chunk 定预算。</summary>
    private const int MaxPatchCells = 600;

    /// <summary>斑块数量 = maxTilesX * 0.01（大世界 84）⇒ 列距 100。</summary>
    private const int PatchCount = 84;

    /// <summary>霓虹苔藓块数 = maxTilesX / 2100（大世界 4）⇒ 列距 2100。</summary>
    private const int NeonPlotCount = GenDensity.VanillaLargeMaxTilesX / 2100;

    /// <summary>露头苔次数 = maxTilesX * 0.05（大世界 420）⇒ 列距 20。</summary>
    private const int ExposedMossCount = 420;

    /// <summary>岩浆苔次数 = maxTilesX * 0.065（大世界 546）⇒ 列距 15。</summary>
    private const int LavaMossCount = 546;

    /// <summary>岩浆苔的岩浆浓度阈值（原版 13498-13510：±25 内岩浆格 > 20）。</summary>
    private const int LavaMossThreshold = 20;

    /// <summary>岩浆浓度采样半径（原版 num18 = 25）。</summary>
    private const int LavaSampleRadius = 25;

    /// <summary>原版 Main.UnderworldLayer 的近似：世界底部 200 行是地狱。</summary>
    private const int UnderworldLayerOffset = 200;

    /// <summary>霓虹团半径基数（原版 6652-6653：rad 60..80，再乘 maxTilesX/4200）。</summary>
    private const int NeonRadiusMin = 60;
    private const int NeonRadiusMax = 80;

    /// <summary>霓虹团步数（原版 6653：30..40 步，每步半径 ×0.98）。</summary>
    private const int NeonStepsMin = 30;
    private const int NeonStepsMax = 40;

    private const int SaltMossColor = 11001;
    private const int SaltNeonColor = 11002;
    private const int SaltPatchColumn = 11003;
    private const int SaltPatchDepth = 11004;
    private const int SaltNeonColumn = 11005;
    private const int SaltNeonDepth = 11006;
    private const int SaltNeonWalk = 11007;
    private const int SaltPointColumn = 11008;
    private const int SaltPointDepth = 11009;
    private const int SaltExposedColumn = 11010;
    private const int SaltExposedDepth = 11011;
    private const int SaltLavaColumn = 11012;
    private const int SaltLavaDepth = 11013;

    private static readonly int PatchSpacing = Spacing(PatchCount);
    private static readonly int NeonSpacing = Spacing(NeonPlotCount);
    private static readonly int ExposedSpacing = Spacing(ExposedMossCount);
    private static readonly int LavaSpacing = Spacing(LavaMossCount);

    private readonly int _regionalVersion;

    public MossPass() : this(0)
    {
    }

    internal MossPass(int regionalVersion)
        : base("Moss", 0.5f,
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
        int surfaceBase = (int)ctx.WorldSurfaceBase;
        int rockBase = (int)ctx.RockLayerBase;
        int maxTilesY = ctx.MaxTilesY;
        if (surfaceBase <= 0 || maxTilesY < 400 || ctx.Geometry.Width <= 0)
        {
            return;
        }

        // 原版 13388：y ∈ [rockLayer + 40, lavaLine - 40)。
        int deepBandMin = rockBase + 40;
        int deepBandMax = ctx.LavaLine - 40;

        // 原版 13443/13468/13479：y ∈ [mid(surface,rock), lavaLine)。
        int midBandMin = (int)(surfaceBase + rockBase) / 2;
        int midBandMax = ctx.LavaLine;

        // 原版 13495：y ∈ [waterLine, UnderworldLayer)。
        int lavaBandMin = ctx.WaterLine;
        int lavaBandMax = maxTilesY - UnderworldLayerOffset;

        ScatterNeonPlots(ctx, deepBandMin, deepBandMax);
        ScatterMossPatches(ctx, midBandMin, midBandMax);
        ScatterPointMoss(ctx, midBandMin, midBandMax);
        ScatterExposedMoss(ctx, midBandMin, midBandMax);
        ScatterLavaMoss(ctx, lavaBandMin, lavaBandMax);
        SpreadToNeighbours(ctx);
    }

    private static int Spacing(int count)
    {
        if (count <= 0)
        {
            return GenDensity.VanillaLargeMaxTilesX;
        }

        return Math.Max(1, (int)Math.Round(GenDensity.VanillaLargeMaxTilesX / (double)count));
    }

    /// <summary>
    /// 三种苔藓色：原版 randMoss 用 while 保证互不相同；这里用同一种"撞了就顺移"的语义，
    /// 但种子来自世界种子，因此同一种子下三种色序恒定。
    /// </summary>
    private static int[] MossColors(ChunkGenContext ctx)
    {
        var colors = new int[3];
        colors[0] = ctx.Hash(0, SaltMossColor) % 5;
        colors[1] = ctx.Hash(1, SaltMossColor) % 5;
        while (colors[1] == colors[0])
        {
            colors[1] = (colors[1] + 1) % 5;
        }

        colors[2] = ctx.Hash(2, SaltMossColor) % 5;
        while (colors[2] == colors[0] || colors[2] == colors[1])
        {
            colors[2] = (colors[2] + 1) % 5;
        }

        return colors;
    }

    /// <summary>对应 setMoss：按 X 落在周期内哪三分之一决定苔藓色，再换成 (tile, wall)。</summary>
    private static void ResolveMoss(ChunkGenContext ctx, int[] colors, long globalX, out ushort mossTile, out ushort mossWall)
    {
        int phase = (int)(((globalX % MossPeriod) + MossPeriod) % MossPeriod);
        int third = Math.Min(2, phase / MossBandWidth);
        mossTile = (ushort)(MossTileBase + colors[third]);
        mossWall = (ushort)(MossWallBase + colors[third]);
    }

    /// <summary>
    /// 霓虹苔藓块：原版 neonMossBiome 是"半径 60..80×2、30..40 步、每步 ×0.98"的游走团。
    /// 区块版只保留几何与判定（露头石头），团的起点/方向由 band 哈希决定，跨 chunk 可重放。
    /// </summary>
    private static void ScatterNeonPlots(ChunkGenContext ctx, int minY, int maxY)
    {
        if (maxY <= minY)
        {
            return;
        }

        ushort neonTile = NeonMossTiles[ctx.Hash(0, SaltNeonColor) % NeonMossTiles.Length];
        long chunkStartX = ctx.ChunkStartX;
        long chunkEndX = chunkStartX + ctx.Geometry.Width;
        long firstBand = ChunkGeometry.FloorDiv(chunkStartX - 120, NeonSpacing);
        long lastBand = ChunkGeometry.FloorDiv(chunkEndX + 120, NeonSpacing);

        for (long band = firstBand; band <= lastBand; band++)
        {
            long globalX = band * NeonSpacing + ctx.HashRange(band, SaltNeonColumn, 0, NeonSpacing);
            int startY = ctx.HashRange(band, SaltNeonDepth, minY, maxY);

            // 团可以横向游走 ~120 格，所以两端都要外扩；只有起点在带内时才有意义。
            if (!ctx.IsInChunkX(globalX))
            {
                continue;
            }

            double radius = ctx.HashRange(band, SaltNeonDepth + 1, NeonRadiusMin, NeonRadiusMax)
                * (GenDensity.VanillaLargeMaxTilesX / 4200.0);
            int steps = ctx.HashRange(band, SaltNeonDepth + 2, NeonStepsMin, NeonStepsMax);

            double posX = globalX;
            double posY = startY;
            double dirX = ctx.HashRange(band, SaltNeonWalk, -10, 11) * 0.1;
            double dirY = ctx.HashRange(band, SaltNeonWalk + 1, -10, 11) * 0.1;

            for (int step = 0; step < steps; step++)
            {
                radius *= 0.98;
                PaintNeonDisc(ctx, posX, posY, radius, neonTile);

                posX += dirX;
                posY += dirY;

                // 原版 6725-6728：方向每步受 ±2 扰动并 clamp 到 ±10。
                dirX += ctx.HashRange(band, SaltNeonWalk + 2 + step * 2, -2, 3);
                dirY += ctx.HashRange(band, SaltNeonWalk + 3 + step * 2, -2, 3);
                dirX = Math.Clamp(dirX, -10.0, 10.0);
                dirY = Math.Clamp(dirY, -10.0, 10.0);
            }
        }
    }

    /// <summary>把圆内"露头石头"刷成霓虹苔：对应原版 6718 的 Length &lt; num8*0.8 与四邻有空位。</summary>
    private static void PaintNeonDisc(ChunkGenContext ctx, double centerX, double centerY, double radius, ushort neonTile)
    {
        double limit = radius * 0.8;
        int minX = (int)Math.Floor(centerX - limit);
        int maxX = (int)Math.Ceiling(centerX + limit);
        int minY = (int)Math.Floor(centerY - limit);
        int maxY = (int)Math.Ceiling(centerY + limit);

        for (int globalX = minX; globalX <= maxX; globalX++)
        {
            if (!ctx.IsInChunkX(globalX))
            {
                continue;
            }

            for (int globalY = minY; globalY <= maxY; globalY++)
            {
                if (!ctx.IsInChunkY(globalY))
                {
                    continue;
                }

                double dx = globalX - centerX;
                double dy = globalY - centerY;
                if (dx * dx + dy * dy >= limit * limit)
                {
                    continue;
                }

                int localX = ctx.LocalX(globalX);
                int localY = ctx.LocalY(globalY);
                TileSnapshot tile = ctx.Chunk[localX, localY];
                if (!tile.HasTile || tile.TileType != StoneTile)
                {
                    continue;
                }

                if (!HasExposedNeighbour(ctx, localX, localY))
                {
                    continue;
                }

                tile.TileType = neonTile;
                ctx.Chunk[localX, localY] = tile;
            }
        }
    }

    /// <summary>
    /// 苔藓斑块：原版 setMoss + Spread.Moss 的无界 BFS（洞内刷苔藓墙，实心面把石头刷成苔藓）。
    /// 裁到本 chunk 并限访问数，越界邻格视为边界。
    /// </summary>
    private static void ScatterMossPatches(ChunkGenContext ctx, int minY, int maxY)
    {
        if (maxY <= minY)
        {
            return;
        }

        int[] colors = MossColors(ctx);
        long chunkStartX = ctx.ChunkStartX;
        long chunkEndX = chunkStartX + ctx.Geometry.Width;
        long firstBand = ChunkGeometry.FloorDiv(chunkStartX - PatchSpacing, PatchSpacing);
        long lastBand = ChunkGeometry.FloorDiv(chunkEndX + PatchSpacing, PatchSpacing);

        for (long band = firstBand; band <= lastBand; band++)
        {
            long globalX = band * PatchSpacing + ctx.HashRange(band, SaltPatchColumn, 0, PatchSpacing);
            if (!ctx.IsInChunkX(globalX))
            {
                continue;
            }

            int startY = ctx.HashRange(band, SaltPatchDepth, minY, maxY);
            if (!ctx.IsInChunkY(startY))
            {
                continue;
            }

            int localX = ctx.LocalX(globalX);
            int localY = ctx.LocalY(startY);
            if (ctx.Chunk[localX, localY].HasTile)
            {
                continue;
            }

            PatchBfs(ctx, localX, localY, colors);
        }
    }

    private static void PatchBfs(ChunkGenContext ctx, int startLocalX, int startLocalY, int[] colors)
    {
        var queue = new Queue<(int X, int Y)>();
        var visited = new HashSet<long>();
        queue.Enqueue((startLocalX, startLocalY));

        int visitedCount = 0;
        while (queue.Count > 0 && visitedCount < MaxPatchCells)
        {
            (int x, int y) = queue.Dequeue();
            long key = ((long)x << 32) ^ (uint)y;
            if (!visited.Add(key))
            {
                continue;
            }

            visitedCount++;
            TileSnapshot tile = ctx.Chunk[x, y];
            long globalX = ctx.GlobalX(x);
            ResolveMoss(ctx, colors, globalX, out ushort mossTile, out ushort mossWall);

            if (tile.HasTile || tile.WallType != 0)
            {
                // 原版 423-433：贴着洞的实心面只在没墙时补苔藓墙，石头则刷成苔藓。
                if (tile.HasTile)
                {
                    if (tile.WallType == 0)
                    {
                        tile.WallType = mossWall;
                    }

                    if (tile.TileType == StoneTile)
                    {
                        tile.TileType = mossTile;
                    }

                    ctx.Chunk[x, y] = tile;
                }

                continue;
            }

            tile.WallType = mossWall;
            ctx.Chunk[x, y] = tile;

            Enqueue(ctx, queue, x - 1, y);
            Enqueue(ctx, queue, x + 1, y);
            Enqueue(ctx, queue, x, y - 1);
            Enqueue(ctx, queue, x, y + 1);
        }
    }

    /// <summary>
    /// 逐列点苔（原版 13465-13474，每列一次）：随机点正好落在石头上就整格刷成苔藓，不看是否露头。
    /// 这是原版苔藓总量的主体，因此列距 = 1。
    /// </summary>
    private static void ScatterPointMoss(ChunkGenContext ctx, int minY, int maxY)
    {
        if (maxY <= minY)
        {
            return;
        }

        int[] colors = MossColors(ctx);
        long chunkStartX = ctx.ChunkStartX;
        long chunkEndX = chunkStartX + ctx.Geometry.Width;

        for (long globalX = chunkStartX; globalX < chunkEndX; globalX++)
        {
            long band = globalX;
            int startY = ctx.HashRange(band, SaltPointDepth, minY, maxY);
            if (!ctx.IsInChunkY(startY))
            {
                continue;
            }

            int localX = ctx.LocalX(globalX);
            int localY = ctx.LocalY(startY);
            TileSnapshot tile = ctx.Chunk[localX, localY];
            if (!tile.HasTile || tile.TileType != StoneTile)
            {
                continue;
            }

            ResolveMoss(ctx, colors, globalX, out ushort mossTile, out _);
            tile.TileType = mossTile;
            ctx.Chunk[localX, localY] = tile;
        }
    }

    /// <summary>露头苔（原版 13475-13486）：石头且至少一邻是空的才刷，避免整片岩体内部变苔。</summary>
    private static void ScatterExposedMoss(ChunkGenContext ctx, int minY, int maxY)
    {
        if (maxY <= minY)
        {
            return;
        }

        int[] colors = MossColors(ctx);
        long chunkStartX = ctx.ChunkStartX;
        long chunkEndX = chunkStartX + ctx.Geometry.Width;
        long firstBand = ChunkGeometry.FloorDiv(chunkStartX - 1, ExposedSpacing);
        long lastBand = ChunkGeometry.FloorDiv(chunkEndX + 1, ExposedSpacing);

        for (long band = firstBand; band <= lastBand; band++)
        {
            long globalX = band * ExposedSpacing + ctx.HashRange(band, SaltExposedColumn, 0, ExposedSpacing);
            if (!ctx.IsInChunkX(globalX))
            {
                continue;
            }

            int startY = ctx.HashRange(band, SaltExposedDepth, minY, maxY);
            if (!ctx.IsInChunkY(startY))
            {
                continue;
            }

            int localX = ctx.LocalX(globalX);
            int localY = ctx.LocalY(startY);
            TileSnapshot tile = ctx.Chunk[localX, localY];
            if (!tile.HasTile || tile.TileType != StoneTile || !HasExposedNeighbour(ctx, localX, localY))
            {
                continue;
            }

            ResolveMoss(ctx, colors, globalX, out ushort mossTile, out _);
            tile.TileType = mossTile;
            ctx.Chunk[localX, localY] = tile;
        }
    }

    /// <summary>
    /// 岩浆苔（原版 13487-13521）：石头、露头、且 ±25 内岩浆格超过 20 个才刷成 381。
    /// 采样窗口裁到本 chunk：跨 chunk 的岩浆统计由各 chunk 自己近似，宁少不多。
    /// </summary>
    private static void ScatterLavaMoss(ChunkGenContext ctx, int minY, int maxY)
    {
        if (maxY <= minY)
        {
            return;
        }

        long chunkStartX = ctx.ChunkStartX;
        long chunkEndX = chunkStartX + ctx.Geometry.Width;
        long firstBand = ChunkGeometry.FloorDiv(chunkStartX - 1, LavaSpacing);
        long lastBand = ChunkGeometry.FloorDiv(chunkEndX + 1, LavaSpacing);

        for (long band = firstBand; band <= lastBand; band++)
        {
            long globalX = band * LavaSpacing + ctx.HashRange(band, SaltLavaColumn, 0, LavaSpacing);
            if (!ctx.IsInChunkX(globalX))
            {
                continue;
            }

            int startY = ctx.HashRange(band, SaltLavaDepth, minY, maxY);
            if (!ctx.IsInChunkY(startY))
            {
                continue;
            }

            int localX = ctx.LocalX(globalX);
            int localY = ctx.LocalY(startY);
            TileSnapshot tile = ctx.Chunk[localX, localY];
            if (!tile.HasTile || tile.TileType != StoneTile || !HasExposedNeighbour(ctx, localX, localY))
            {
                continue;
            }

            if (CountLavaAround(ctx, localX, localY) <= LavaMossThreshold)
            {
                continue;
            }

            tile.TileType = LavaMossTile;
            ctx.Chunk[localX, localY] = tile;
        }
    }

    private static int CountLavaAround(ChunkGenContext ctx, int localX, int localY)
    {
        int count = 0;
        int minX = Math.Max(0, localX - LavaSampleRadius);
        int maxX = Math.Min(ctx.Geometry.Width - 1, localX + LavaSampleRadius);
        int minY = Math.Max(0, localY - LavaSampleRadius);
        int maxY = Math.Min(ctx.Geometry.Height - 1, localY + LavaSampleRadius);

        for (int x = minX; x <= maxX; x++)
        {
            for (int y = minY; y <= maxY; y++)
            {
                TileSnapshot tile = ctx.Chunk[x, y];
                if (tile.LiquidAmount > 0 && tile.LiquidType == LiquidID.Lava)
                {
                    count++;
                    if (count > LavaMossThreshold)
                    {
                        return count;
                    }
                }
            }
        }

        return count;
    }

    /// <summary>
    /// 邻格扩散（原版 13522-13561）：凡是苔藓图格，把四邻的石头刷成同种苔藓。
    /// 只扫本 chunk 且单遍扫描，因此不会沿着一整片岩体无限传染。
    /// </summary>
    private static void SpreadToNeighbours(ChunkGenContext ctx)
    {
        for (int x = 0; x < ctx.Geometry.Width; x++)
        {
            for (int y = 0; y < ctx.Geometry.Height; y++)
            {
                TileSnapshot tile = ctx.Chunk[x, y];
                if (!tile.HasTile || !Main.tileMoss[tile.TileType])
                {
                    continue;
                }

                ushort mossTile = tile.TileType;
                TrySpread(ctx, x - 1, y, mossTile);
                TrySpread(ctx, x + 1, y, mossTile);
                TrySpread(ctx, x, y - 1, mossTile);
                TrySpread(ctx, x, y + 1, mossTile);
            }
        }
    }

    private static void TrySpread(ChunkGenContext ctx, int x, int y, ushort mossTile)
    {
        if (x < 0 || x >= ctx.Geometry.Width || y < 0 || y >= ctx.Geometry.Height)
        {
            return;
        }

        TileSnapshot tile = ctx.Chunk[x, y];
        if (!tile.HasTile || tile.TileType != StoneTile)
        {
            return;
        }

        tile.TileType = mossTile;
        ctx.Chunk[x, y] = tile;
    }

    private static bool HasExposedNeighbour(ChunkGenContext ctx, int localX, int localY)
    {
        return IsOpen(ctx, localX - 1, localY) || IsOpen(ctx, localX + 1, localY)
            || IsOpen(ctx, localX, localY - 1) || IsOpen(ctx, localX, localY + 1);
    }

    /// <summary>越界按"不空"处理：接缝处不会因为邻居 chunk 未生成而误判为露头。</summary>
    private static bool IsOpen(ChunkGenContext ctx, int localX, int localY)
    {
        if (localX < 0 || localX >= ctx.Geometry.Width || localY < 0 || localY >= ctx.Geometry.Height)
        {
            return false;
        }

        return !ctx.Chunk[localX, localY].HasTile;
    }

    private static void Enqueue(ChunkGenContext ctx, Queue<(int X, int Y)> queue, int x, int y)
    {
        if (x < 0 || x >= ctx.Geometry.Width || y < 0 || y >= ctx.Geometry.Height)
        {
            return;
        }

        queue.Enqueue((x, y));
    }
}
