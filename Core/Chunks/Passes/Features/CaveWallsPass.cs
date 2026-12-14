using System;
using System.Collections.Generic;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 洞穴背景墙。对应原版 "Cave Walls"（WorldGen.cs:13571-13697）。
///
/// 原版参数（13575-13696）：
///   第一段：count = maxTilesX * 0.04（大世界 336），maxTileCount = 1500
///     x ∈ [200, maxTilesX-200]，y ∈ [(worldSurface+rockLayer)/2, maxTilesY-220)
///     countTiles(jungle:false, lavaOk:true) 要求 [10, 1500)，最多重试 500 次；成功后
///     按附近材质选墙：蘑菇 > 岩*0.75 → 80；有冰 → 40/71；有岩浆 → 79；
///     否则 rand(4) 取 59/61/170/171，再 Spread.Wall(x, y, wall)。
///   第二段：count = maxTilesX * 0.02（168）
///     x ∈ [200, maxTilesX-200]，y ∈ [worldSurface, lavaLine)；候选点墙必须是 64（丛林墙），
///     且不在房屋墙/244 上，然后 Spread.Wall2(x, y, 15)。
///
/// Spread.Wall（110-197）是**无界洪水填充**：从起点 BFS，洞内空且无墙的格刷上目标墙并扩散；
/// 撞到实心/有墙的格则只在"实心但没墙"的面上补一层墙。
///
/// 无限世界换算：
///   - 数量按面积密度折算成列距：第一段 8400/336 = 25，第二段 8400/168 = 50；
///     深度在带内哈希抽取，chunk 内期望数自动等于 count×chunkArea/bandArea，
///     世界平均回到 count/336（面积密度口径）。
///   - 原版靠 countTiles(10..1500) + 500 次重试保证"落在一条洞穴里"；区块版改为
///     "候选点必须是空腔"，落在实心岩体里的候选一步就撞墙，直接放弃。
///   - 选墙规则里的 shroomCount/iceCount/lavaCount 是 countTiles 的产物，区块版用
///     群系与邻域岩浆近似：Mushroom→80、Snow→40/71、Underworld→79、其余 59/61/170/171，
///     并把"邻域确实有岩浆"作为 79 的附加条件，避免整段深带都刷成岩浆墙。
///   - 洪水填充裁到本 chunk（越界邻格视为边界），并设访问上限 <see cref="MaxVisitedCells"/>；
///     接缝两侧各自收边，因此边界上可能留一格未刷墙，但不会读到未生成的图格。
/// </summary>
public sealed partial class CaveWallsPass : ChunkGenPass
{
    /// <summary>第一段数量 = maxTilesX * 0.04（大世界 336）⇒ 列距 25。</summary>
    private const int PrimaryCount = 336;

    /// <summary>第二段数量 = maxTilesX * 0.02（大世界 168）⇒ 列距 50。</summary>
    private const int JungleCount = 168;

    /// <summary>单条带的 BFS 访问上限。</summary>
    private const int MaxVisitedCells = 1500;

    /// <summary>原版 y 上界 maxTilesY-220。</summary>
    private const int BottomMargin = 220;

    /// <summary>第二段判定的丛林墙 id（原版 13678/13687 的 wall == 64）。</summary>
    private const ushort JungleWall = 64;

    /// <summary>第二段刷的墙 id（原版 Spread.Wall2(x3, y3, 15)）。</summary>
    private const ushort JungleCaveWall = 15;

    /// <summary>原版 13687 排除的墙：房屋墙与 244。</summary>
    private const ushort ExcludedWall = 244;

    /// <summary>第二段要求候选点附近有岩浆才算"岩浆墙"，采样半径。</summary>
    private const int LavaSampleRadius = 12;

    private const int SaltColumn = 11101;
    private const int SaltDepth = 11102;
    private const int SaltWallKind = 11103;
    private const int SaltJungleColumn = 11104;
    private const int SaltJungleDepth = 11105;

    private static readonly int PrimarySpacing = Spacing(PrimaryCount);
    private static readonly int JungleSpacing = Spacing(JungleCount);

    private readonly int _regionalVersion;

    public CaveWallsPass() : this(0)
    {
    }

    internal CaveWallsPass(int regionalVersion)
        : base("Cave Walls", 1.0f,
            category: PassCategory.CaveAndCarving,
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

        // 原版 13581：(int)(worldSurface + rockLayer) / 2：强制转换只作用于和。
        int primaryMinY = (int)(surfaceBase + rockBase) / 2;
        int primaryMaxY = maxTilesY - BottomMargin;
        if (primaryMaxY > primaryMinY)
        {
            ScatterPrimaryWalls(ctx, primaryMinY, primaryMaxY);
        }

        // 原版 13676：y ∈ [worldSurface, lavaLine)。
        int jungleMinY = surfaceBase;
        int jungleMaxY = ctx.LavaLine;
        if (jungleMaxY > jungleMinY)
        {
            ScatterJungleWalls(ctx, jungleMinY, jungleMaxY);
        }
    }

    private static int Spacing(int count)
    {
        if (count <= 0)
        {
            return GenDensity.VanillaLargeMaxTilesX;
        }

        return Math.Max(1, (int)Math.Round(GenDensity.VanillaLargeMaxTilesX / (double)count));
    }

    private static void ScatterPrimaryWalls(ChunkGenContext ctx, int minY, int maxY)
    {
        long chunkStartX = ctx.ChunkStartX;
        long chunkEndX = chunkStartX + ctx.Geometry.Width;
        long firstBand = ChunkGeometry.FloorDiv(chunkStartX - PrimarySpacing, PrimarySpacing);
        long lastBand = ChunkGeometry.FloorDiv(chunkEndX + PrimarySpacing, PrimarySpacing);

        for (long band = firstBand; band <= lastBand; band++)
        {
            long globalX = band * PrimarySpacing + ctx.HashRange(band, SaltColumn, 0, PrimarySpacing);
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

            // 候选点必须在空腔里：墙是"刷在洞壁上"的，落在实心岩体里 BFS 立刻停。
            if (ctx.Chunk[localX, localY].HasTile)
            {
                continue;
            }

            ushort wall = PickWall(ctx, band, globalX, localX, localY);
            WallBfs(ctx, localX, localY, wall);
        }
    }

    /// <summary>
    /// 原版 13600-13639 的选墙规则，用群系 + 邻域岩浆替代 countTiles 的产物。
    /// </summary>
    private static ushort PickWall(ChunkGenContext ctx, long band, long globalX, int localX, int localY)
    {
        BiomeType biome = ctx.BiomeStream.GetBiomeAt(globalX, 0);
        if (biome == BiomeType.Mushroom)
        {
            return 80;
        }

        if (biome == BiomeType.Snow)
        {
            // 原版 13607-13615：iceCount > 0 时 40 或 71 二选一。
            return ctx.HashRange(band, SaltWallKind, 0, 2) == 0 ? (ushort)40 : (ushort)71;
        }

        if (biome == BiomeType.Underworld || HasLavaNearby(ctx, localX, localY))
        {
            return 79;
        }

        // 原版 13623-13638：rand(4) 映射到 59/61/170/171。
        return ctx.HashRange(band, SaltWallKind + 1, 0, 4) switch
        {
            0 => 59,
            1 => 61,
            2 => 170,
            _ => 171
        };
    }

    private static void ScatterJungleWalls(ChunkGenContext ctx, int minY, int maxY)
    {
        long chunkStartX = ctx.ChunkStartX;
        long chunkEndX = chunkStartX + ctx.Geometry.Width;
        long firstBand = ChunkGeometry.FloorDiv(chunkStartX - JungleSpacing, JungleSpacing);
        long lastBand = ChunkGeometry.FloorDiv(chunkEndX + JungleSpacing, JungleSpacing);

        for (long band = firstBand; band <= lastBand; band++)
        {
            long globalX = band * JungleSpacing + ctx.HashRange(band, SaltJungleColumn, 0, JungleSpacing);
            if (!ctx.IsInChunkX(globalX))
            {
                continue;
            }

            int startY = ctx.HashRange(band, SaltJungleDepth, minY, maxY);
            if (!ctx.IsInChunkY(startY))
            {
                continue;
            }

            int localX = ctx.LocalX(globalX);
            int localY = ctx.LocalY(startY);
            ushort wall = ctx.Chunk[localX, localY].WallType;

            // 原版 13678/13687：只从丛林墙（64）出发，且不碰房屋墙与 244。
            if (wall != JungleWall || wall == ExcludedWall)
            {
                continue;
            }

            WallBfs(ctx, localX, localY, JungleCaveWall);
        }
    }

    /// <summary>
    /// 对应 Spread.Wall 的 BFS：洞内空且无墙的格刷目标墙并扩散；
    /// 撞到"实心但没墙"的格只补一层墙，不再扩散。
    /// </summary>
    private static void WallBfs(ChunkGenContext ctx, int startLocalX, int startLocalY, ushort wall)
    {
        var queue = new Queue<(int X, int Y)>();
        var visited = new HashSet<long>();
        queue.Enqueue((startLocalX, startLocalY));

        int visitedCount = 0;
        while (queue.Count > 0 && visitedCount < MaxVisitedCells)
        {
            (int x, int y) = queue.Dequeue();
            long key = ((long)x << 32) ^ (uint)y;
            if (!visited.Add(key))
            {
                continue;
            }

            visitedCount++;
            TileSnapshot tile = ctx.Chunk[x, y];

            if (tile.HasTile || tile.WallType != 0)
            {
                // 原版 166-172：只在"实心且无墙"的面上补墙。
                if (tile.HasTile && tile.WallType == 0)
                {
                    tile.WallType = wall;
                    ctx.Chunk[x, y] = tile;
                }

                continue;
            }

            tile.WallType = wall;
            ctx.Chunk[x, y] = tile;

            Enqueue(ctx, queue, x - 1, y);
            Enqueue(ctx, queue, x + 1, y);
            Enqueue(ctx, queue, x, y - 1);
            Enqueue(ctx, queue, x, y + 1);
        }
    }

    private static bool HasLavaNearby(ChunkGenContext ctx, int localX, int localY)
    {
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
                    return true;
                }
            }
        }

        return false;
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
