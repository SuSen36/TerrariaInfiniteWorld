using System;
using Terraria;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>生命水晶在区域内按尝试顺序检查两格支撑并放置四格对象。</summary>
/// <remarks>
/// 以下为旧生成版本的实现记录。
/// 生命水晶。对应原版 "Life Crystals"（WorldGen.cs:12809-12857）。
///
/// 原版参数（12820-12845）：
///   num = maxTilesX * maxTilesY * 2E-05；大世界 8400x1200 ⇒ 201.6 个
///   x   = genRand.Next(offLimitBorderTiles, maxTilesX - offLimitBorderTiles)
///   y   = genRand.Next((int)(worldSurface * 2.0 + rockLayer) / 3, maxTilesY - 300)
///   放不下就整列作废，外层最多重试 10000 次（12849）
///   放置体是 AddLifeCrystal（25112 起）：沿该列向下找第一个实心块 k，
///   要求 (x-1,k) 与 (x,k) 都实心、k-2..k-1 两行 2x2 全空且无岩浆/微光、无地牢墙，
///   然后写 2x2 的 TileID.Heart（12），frameX/frameY = dx*18 / dy*18。
///
/// 无限世界换算：
///   - 密度是"面积密度"常量 2E-05/格，按 density×30000 = 每 chunk 0.6 个折算；
///     那个口径是**全世界平均**（201.6 / 336 个 chunk）。本 pass 的竖直带
///     [(worldSurface*2+rockLayer)/3, maxTilesY-300) 只覆盖约 38% 的世界高度，
///     所以带内密度要除以 0.38：201.6 个水晶摊在 8400 列上 ⇒ 列距 8400/201.6 ≈ 42，
///     一个 200x150 的 chunk 落在带内的期望数就是 201.6×30000/(8400×460) ≈ 1.56，
///     再乘 0.38 回到 0.6/chunk，两种口径一致。
///   - 原版靠 genRand 的顺序重试凑满总数；无限世界没有重试终点，改为每带恰好一个候选：
///     候选列只由 band 号决定，任何 chunk 重放同一 band 得到同一列。
///   - 2x2 物件要 4 格都落在本 chunk 才能独立判定"空位/实心"，因此跨 chunk 边界的
///     候选列直接放弃（两侧 chunk 都不写，不会出现半截水晶，也不会重复）。
/// </remarks>
public sealed class LifeCrystalsPass : ChunkGenPass
{
    /// <summary>原版 12820 的面积密度：每格期望水晶数。</summary>
    private const double VanillaDensityPerTile = 2e-05;

    /// <summary>水晶物件宽高，原版 AddLifeCrystal 写 2x2。</summary>
    private const int CrystalWidth = 2;
    private const int CrystalHeight = 2;

    /// <summary>物件最多横跨 chunk 边界 1 格，重放邻带时按此半径外扩。</summary>
    private const int CrystalReach = CrystalWidth + CrystalHeight;

    /// <summary>原版 y 上界 maxTilesY-300：避开地狱与岩浆带。</summary>
    private const int UnderworldMargin = 300;

    private const int SaltColumn = 9951;
    private const int SaltDepth = 9952;

    /// <summary>
    /// 列距 = 大型世界宽度 / 大世界水晶总数。201.6 个 ⇒ 42 列一个候选。
    /// 用常量算而不是硬写 42，是为了让 2E-05 这个原版密度和世界尺寸的关系留在代码里。
    /// </summary>
    private static readonly int BandSpacing = ComputeBandSpacing();

    private readonly int _regionalVersion;

    public LifeCrystalsPass() : this(0)
    {
    }

    public LifeCrystalsPass(int regionalVersion)
        : base("Life Crystals", 1.0f,
            category: regionalVersion > 0 ? PassCategory.TerrainShape : PassCategory.ResourceAndObject,
            readScope: PassReadScope.GlobalLogicalWorld,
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
        int maxTilesY = ctx.MaxTilesY;

        // 原版 12837 的表达式 (int)(worldSurface*2 + rockLayer) / 3：强制转换只作用于和。
        int minY = (int)(ctx.WorldSurfaceBase * 2.0 + ctx.RockLayerBase) / 3;
        int maxY = maxTilesY - UnderworldMargin;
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
        long firstBand = ChunkGeometry.FloorDiv(chunkStartX - CrystalReach, BandSpacing);
        long lastBand = ChunkGeometry.FloorDiv(chunkEndX + CrystalReach, BandSpacing);

        for (long band = firstBand; band <= lastBand; band++)
        {
            long columnX = band * BandSpacing + ctx.HashRange(band, SaltColumn, 0, BandSpacing);

            // 2 宽物件要求本列与左邻列同在本 chunk，否则空位/实心性无法独立判定。
            if (!ctx.IsInChunkX(columnX) || !ctx.IsInChunkX(columnX - 1))
            {
                continue;
            }

            int startY = ctx.HashRange(band, SaltDepth, minY, maxY);
            TryPlaceCrystal(ctx, columnX, startY);
        }
    }

    private static int ComputeBandSpacing()
    {
        double count = VanillaDensityPerTile * GenDensity.VanillaLargeMaxTilesX * GenDensity.VanillaLargeMaxTilesY;
        if (count <= 0.0)
        {
            return 1;
        }

        return Math.Max(1, (int)Math.Round(GenDensity.VanillaLargeMaxTilesX / count));
    }

    /// <summary>
    /// 对应原版 AddLifeCrystal 的向下扫描：从起点沿该列找第一个实心块作为落脚面。
    /// 原版可以扫到 maxTilesY；区块版只信本 chunk 内的 tile 事实，扫出 chunk 即放弃，
    /// 这样相邻 chunk 对同一条带得出的结论必然相同。
    /// </summary>
    private static void TryPlaceCrystal(ChunkGenContext ctx, long globalX, int startY)
    {
        int localX = ctx.LocalX(globalX);

        for (int globalY = startY; globalY < ctx.MaxTilesY; globalY++)
        {
            if (!ctx.IsInChunkY(globalY))
            {
                return;
            }

            TileSnapshot probe = ctx.Chunk[localX, ctx.LocalY(globalY)];
            if (!probe.HasTile || !IsSolid(probe.TileType))
            {
                continue;
            }

            TryWriteCrystal(ctx, globalX, globalY);
            return;
        }
    }

    /// <summary>
    /// 落脚面为 (globalX-1..globalX, baseY)，水晶占 baseY-2..baseY-1 两行。
    /// 逐条复刻 AddLifeCrystal 的否决条件，全部满足才写 2x2。
    /// </summary>
    private static void TryWriteCrystal(ChunkGenContext ctx, long globalX, int baseY)
    {
        int topY = baseY - CrystalHeight;
        if (!ctx.IsInChunk(globalX - 1, topY) || !ctx.IsInChunk(globalX, baseY))
        {
            return;
        }

        int leftX = ctx.LocalX(globalX - 1);
        int rightX = ctx.LocalX(globalX);
        int topLocalY = ctx.LocalY(topY);
        int bottomLocalY = ctx.LocalY(baseY - 1);
        int baseLocalY = ctx.LocalY(baseY);

        // 岩浆/微光：原版只查水晶顶行，接触即放弃（否则水晶里会被灌液体）。
        if (HasLavaOrShimmer(ctx.Chunk[leftX, topLocalY]) || HasLavaOrShimmer(ctx.Chunk[rightX, topLocalY]))
        {
            return;
        }

        // 对应原版 EmptyTileCheck(x-1, x, topY, baseY-1)：2x2 必须全空且无液体。
        if (!IsEmpty(ctx.Chunk[leftX, topLocalY]) || !IsEmpty(ctx.Chunk[rightX, topLocalY])
            || !IsEmpty(ctx.Chunk[leftX, bottomLocalY]) || !IsEmpty(ctx.Chunk[rightX, bottomLocalY]))
        {
            return;
        }

        // 地牢墙：原版拒绝长在地牢里的水晶。
        if (IsDungeonWall(ctx.Chunk[leftX, bottomLocalY]) || IsDungeonWall(ctx.Chunk[rightX, bottomLocalY]))
        {
            return;
        }

        // 落脚面两列都必须是实心块，否则水晶会挂在半空。
        TileSnapshot baseLeft = ctx.Chunk[leftX, baseLocalY];
        TileSnapshot baseRight = ctx.Chunk[rightX, baseLocalY];
        if (!baseLeft.HasTile || !IsSolid(baseLeft.TileType) || !baseRight.HasTile || !IsSolid(baseRight.TileType))
        {
            return;
        }

        // 原版在落脚面上清 slope/halfBrick，否则 2x2 水晶与斜坡错位。
        ClearBlockShape(ref baseLeft);
        ClearBlockShape(ref baseRight);
        ctx.Chunk[leftX, baseLocalY] = baseLeft;
        ctx.Chunk[rightX, baseLocalY] = baseRight;

        WriteCrystalTile(ctx, leftX, topLocalY, 0, 0);
        WriteCrystalTile(ctx, rightX, topLocalY, 1, 0);
        WriteCrystalTile(ctx, leftX, bottomLocalY, 0, 1);
        WriteCrystalTile(ctx, rightX, bottomLocalY, 1, 1);
    }

    private static void WriteCrystalTile(ChunkGenContext ctx, int localX, int localY, int dx, int dy)
    {
        TileSnapshot tile = ctx.Chunk[localX, localY];
        tile.HasTile = true;
        tile.TileType = TileID.Heart;
        tile.FrameX = (short)(dx * 18);
        tile.FrameY = (short)(dy * 18);
        tile.Slope = 0;
        tile.HalfBlock = false;
        tile.LiquidAmount = 0;
        tile.LiquidKind = LiquidKind.None;
        ctx.Chunk[localX, localY] = tile;
    }

    private static bool IsSolid(ushort tileType)
    {
        return tileType < Main.tileSolid.Length && Main.tileSolid[tileType];
    }

    private static bool IsDungeonWall(TileSnapshot tile)
    {
        return tile.WallType < Main.wallDungeon.Length && Main.wallDungeon[tile.WallType];
    }

    private static bool IsEmpty(TileSnapshot tile)
    {
        return !tile.HasTile && tile.LiquidAmount == 0;
    }

    private static bool HasLavaOrShimmer(TileSnapshot tile)
    {
        return tile.LiquidAmount > 0 && (tile.LiquidKind == LiquidKind.Lava || tile.LiquidKind == LiquidKind.Shimmer);
    }

    private static void ClearBlockShape(ref TileSnapshot tile)
    {
        if (tile.Slope == 0 && !tile.HalfBlock)
        {
            return;
        }

        tile.Slope = 0;
        tile.HalfBlock = false;
    }
}
