using System;
using System.Collections.Generic;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 宝石洞。对应原版 "Gem Caves"（WorldGen.cs:13292-13336）。
///
/// 原版参数（13298-13332）：
///   num = maxTilesX * 0.003；大世界 8400 ⇒ 25.2 个
///   x = genRand.Next(200, maxTilesX - 200)
///   y = genRand.Next((int)rockLayer + 30, maxTilesY - 230)
///   countTiles(x, y) 要求 [50, 300) 且 lavaCount/iceCount 为 0、rockCount > 0，最多重试 1000 次；
///   成功后 gemCave(x, y)。
///
/// gemCave（6545-6561）先摇宝石掩码：必有一种宝石，另外 6 次 1/6 各自点亮；
/// 然后 Spread.Gem（461-800）做**无界洪水填充**：
///   洞内空且无墙的格 → 墙刷成 48 + randGem()，半概率再放一颗 178 号「宝石簇」
///   （样式 = randGem()）；撞到实心/有墙的格 → 若该格（及上下左右）可成矿（Gemmable）
///   就按 randGemTile() 改写：1/20 出宝石（67/66/63/65/64/68），否则写成 1 号石头。
///
/// 区块版：
///   - 25 个宝石洞摊在 8400 列上 ⇒ 列距 336；深度在带内哈希抽取，chunk 内期望数
///     自动等于 25×chunkArea/bandArea，世界平均回到 25/336（面积密度口径）。
///   - 洪水填充裁到本 chunk（越界邻格视为边界），并设 <see cref="MaxVisitedCells"/> 上限：
///     原版会把整条连通洞穴都刷成宝石洞，chunk 版必须给每条带固定预算。
///   - countTiles 的岩层/无岩浆无冰约束无法重试达成，改为"候选点必须在洞内"：
///     落在实心岩体里的候选一步就撞墙，直接放弃。
///   - lavaCount/iceCount 过滤掉的只是"洞里有岩浆/冰块"的情形；区块版按群系近似排除
///     海洋与沙漠（那边有专属宝石 pass 与沙岩洞）。
/// </summary>
public sealed partial class GemCavesPass : StructurePass
{
    /// <summary>原版 13298：maxTilesX * 0.003，大世界 25 个。</summary>
    private const int GemCaveCount = 25;

    /// <summary>单条带的 BFS 访问上限，防止一条连通洞穴吃满整个 chunk 的预算。</summary>
    private const int MaxVisitedCells = 1800;

    /// <summary>单条带最多装饰多少个空腔格：原版 maxTileCount = 300（13297），留一倍余量。</summary>
    private const int MaxCaveCells = 600;

    /// <summary>原版 y 上界 maxTilesY-230。</summary>
    private const int BottomMargin = 230;

    /// <summary>原版 y 下界相对 rockLayer 的偏移。</summary>
    private const int RockLayerOffset = 30;

    /// <summary>178 = 宝石簇（贴图按样式 = 宝石序号切）。</summary>
    private const ushort GemClusterTile = 178;

    /// <summary>宝石墙基址：原版 559 行 tile.wall = 48 + randGem()。</summary>
    private const int GemWallBase = 48;

    /// <summary>矿化后 1/20 才出真宝石，其余写成石头（原版 randGemTile，6573-6588）。</summary>
    private const int GemTileOneIn = 20;

    /// <summary>原版 Spread.Gem 的"可成矿"白名单（Gemmable，824-831）。</summary>
    private static readonly ushort[] GemmableTiles = { 0, 1, 40, 59, 60, 70, 147, 161 };

    /// <summary>原版 randGemTile 的 0..5 到图格 id 的映射（6579-6587）。</summary>
    private static readonly ushort[] GemTiles = { 67, 66, 63, 65, 64, 68 };

    private const int SaltColumn = 10901;
    private const int SaltDepth = 10902;
    private const int SaltMask = 10903;
    private const int SaltPick = 10904;
    private const int SaltWallGem = 10905;
    private const int SaltClusterStyle = 10906;
    private const int SaltTileGem = 10907;
    private const int SaltMineralize = 10908;

    private static readonly int BandSpacing = ComputeBandSpacing();

    private readonly int _regionalVersion;

    public GemCavesPass() : this(0)
    {
    }

    internal GemCavesPass(int regionalVersion)
        : base("Gem Caves", StructureType.Custom, 20, 1.0f,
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
    }

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        int maxY = ctx.MaxTilesY - BottomMargin;
        int minY = (int)ctx.RockLayerBase + RockLayerOffset;
        if (minY < 1)
        {
            minY = 1;
        }

        if (maxY <= minY || ctx.Geometry.Width <= 0)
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

            // 海洋/沙滩/沙漠已有专属结构（沙岩洞用 467 号箱），不在这里再挖宝石洞。
            BiomeType biome = ctx.BiomeStream.GetBiomeAt(globalX, 0);
            if (biome == BiomeType.Ocean || biome == BiomeType.Beach || biome == BiomeType.Desert)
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
            if (ctx.Chunk[localX, localY].HasTile)
            {
                continue;
            }

            bool[] gemMask = BuildGemMask(ctx, band);
            PaintGemCave(ctx, localX, localY, band, gemMask);
        }
    }

    private static int ComputeBandSpacing()
    {
        return Math.Max(1, (int)Math.Round(GenDensity.VanillaLargeMaxTilesX / (double)GemCaveCount));
    }

    /// <summary>
    /// 对应 gemCave 的掩码摇法：先必亮一种，再对 6 种各掷 1/6。
    /// 用 band 派生的哈希代替 genRand，使同一条带在任何 chunk 上得到同一套宝石。
    /// </summary>
    private static bool[] BuildGemMask(ChunkGenContext ctx, long band)
    {
        var mask = new bool[GemTiles.Length];
        mask[ctx.HashRange(band, SaltMask, 0, GemTiles.Length)] = true;

        for (int i = 0; i < mask.Length; i++)
        {
            if (ctx.HashRange(band, SaltMask + 1 + i, 0, 6) == 0)
            {
                mask[i] = true;
            }
        }

        return mask;
    }

    /// <summary>掩码里随机取一种点亮的宝石；掩码全灭时退回第 0 种（BuildGemMask 保证至少一种）。</summary>
    private static int PickGem(ChunkGenContext ctx, long band, bool[] gemMask, int salt)
    {
        int pick = ctx.HashRange(band, salt, 0, GemTiles.Length);
        if (gemMask[pick])
        {
            return pick;
        }

        for (int i = 0; i < gemMask.Length; i++)
        {
            if (gemMask[i])
            {
                return i;
            }
        }

        return 0;
    }

    /// <summary>
    /// 对应 Spread.Gem 的 BFS：洞内空腔刷宝石墙（半概率加一颗宝石簇），
    /// 撞到实心面则把可成矿的格同上下左右一起矿化。
    /// </summary>
    private static void PaintGemCave(ChunkGenContext ctx, int startLocalX, int startLocalY, long band, bool[] gemMask)
    {
        var queue = new Queue<(int X, int Y)>();
        var visited = new HashSet<long>();
        queue.Enqueue((startLocalX, startLocalY));

        int visitedCount = 0;
        int caveCells = 0;

        while (queue.Count > 0 && visitedCount < MaxVisitedCells && caveCells < MaxCaveCells)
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
                if (tile.HasTile && IsGemmable(tile.TileType))
                {
                    tile.TileType = RollGemTile(ctx, band, gemMask);
                    ctx.Chunk[x, y] = tile;
                    MineralizeNeighbours(ctx, x, y, band, gemMask);
                }

                continue;
            }

            caveCells++;

            // 原版 558：洞内先铺宝石墙；559-562 半概率再放宝石簇。
            tile.WallType = (ushort)(GemWallBase + PickGem(ctx, band, gemMask, SaltWallGem));
            if (ctx.HashRange(band, SaltClusterStyle + caveCells, 0, 2) == 0)
            {
                int style = PickGem(ctx, band, gemMask, SaltClusterStyle);
                tile.HasTile = true;
                tile.TileType = GemClusterTile;
                tile.FrameX = (short)(style * 18);
                tile.FrameY = 0;
                tile.Slope = 0;
                tile.HalfBlock = false;
                tile.LiquidAmount = 0;
                tile.LiquidType = (ushort)LiquidID.Water;
            }

            ctx.Chunk[x, y] = tile;

            Enqueue(ctx, queue, x - 1, y);
            Enqueue(ctx, queue, x + 1, y);
            Enqueue(ctx, queue, x, y - 1);
            Enqueue(ctx, queue, x, y + 1);
        }
    }

    /// <summary>原版 534-552：实心面矿化时，把上下左右同样"可成矿"的格也一起矿化。</summary>
    private static void MineralizeNeighbours(ChunkGenContext ctx, int x, int y, long band, bool[] gemMask)
    {
        TryMineralize(ctx, x - 1, y, band, gemMask);
        TryMineralize(ctx, x + 1, y, band, gemMask);
        TryMineralize(ctx, x, y - 1, band, gemMask);
        TryMineralize(ctx, x, y + 1, band, gemMask);
    }

    private static void TryMineralize(ChunkGenContext ctx, int x, int y, long band, bool[] gemMask)
    {
        if (x < 0 || x >= ctx.Geometry.Width || y < 0 || y >= ctx.Geometry.Height)
        {
            return;
        }

        TileSnapshot tile = ctx.Chunk[x, y];
        if (!tile.HasTile || !IsGemmable(tile.TileType))
        {
            return;
        }

        tile.TileType = RollGemTile(ctx, band, gemMask);
        ctx.Chunk[x, y] = tile;
    }

    /// <summary>原版 randGemTile：1/20 出宝石，否则写成 1 号石头。</summary>
    private static ushort RollGemTile(ChunkGenContext ctx, long band, bool[] gemMask)
    {
        int roll = ctx.HashRange(band, SaltTileGem, 0, GemTileOneIn);
        if (roll != 0)
        {
            return 1;
        }

        return GemTiles[PickGem(ctx, band, gemMask, SaltTileGem + 1)];
    }

    private static bool IsGemmable(ushort tileType)
    {
        for (int i = 0; i < GemmableTiles.Length; i++)
        {
            if (GemmableTiles[i] == tileType)
            {
                return true;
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
