using System;
using Terraria;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 倒木。对应原版 "Place Fallen Log"（WorldGen.cs:14267-14394）。
///
/// 原版参数（14270-14388）：
///   num = maxTilesX / 2100 + genRand.Next(-1, 2)；大世界 4 + (-1..1) 即 3~5 棵
///   每棵最多 50000 次尝试：
///     x = genRand.Next(beachDistance + 20, maxTilesX - beachDistance - 20)
///     y = genRand.Next(10, (int)worldSurface)
///     候选格必须"无图格且无墙"（露天的天空列），然后向下扫到第一处“有图格或有墙”的地面；
///     若地面比 worldSurface-10 还深则放弃（倒木只长在地表附近）；
///     然后 ±50 盒子里不许有 189/53/地牢/血腥/腐蚀材质，±10 盒子里不许有实心块或背景墙，
///     上方不许有液体，(x-1..x+1, 地面行) 三格必须都是 2 号土，最后在地面上一行放 488 号倒木；
///     一半概率把位置记进 GenVars.logX/logY 供 Flowers 使用。
///
/// 无限世界换算：
///   - 数量折算成列距 8400/4 = 2100；原版 ±1 的随机量并进 band 抖动（同一 band 恒定，
///     不会因为重放而多出或少掉一棵）。
///   - "天空列"的判定原版靠 wall == 0：区块版同样用 WallType == 0，并且要求本列在候选点
///     之上也是空的（原版是从 y 向下扫到地面，等价于"候选点之上的列属于露天"）。
///   - 没有 GenVars.logX/logY 这条跨 pass 通道：区块版只在本 chunk 内放倒木，
///     Flowers 那边若要"在倒木旁长花"应改为按 band 重放同一条带（与原版语义等价），
///     本 pass 不再写世界级状态。
///   - 不实现：±50 盒子里的 189/53/血腥/腐蚀排除（TileID.Sets.Crimson/Corrupt 那张表
///     在区块版没有对应物，且这三个群系的可信来源是 BiomeMap，已在群系层面排除），
///     以及"最后 5000 次尝试放宽检查"的兜底（无限世界不靠重试凑数）。
///   - 488 的多格尺寸依赖 TileObjectData，本仓库读不到；按 1x1 写在锚点上。
///     若实机显示缺半边，需要补 frame 与第二格。
/// </summary>
public sealed partial class PlaceFallenLogPass : ChunkGenPass
{
    /// <summary>原版 14270：maxTilesX / 2100，大世界 4 棵。</summary>
    private const int LogCount = GenDensity.VanillaLargeMaxTilesX / 2100;

    /// <summary>488 = 倒木图格（原版 14380 PlaceTile(num5, j, 488)）。</summary>
    private const ushort FallenLogTile = 488;

    /// <summary>2 = 土（原版 14377 要求三格都是 2 号土）。</summary>
    private const ushort DirtTile = 2;

    /// <summary>原版 14282：y 从 10 行开始找地表。</summary>
    private const int SkyScanStart = 10;

    /// <summary>原版 14314：地面比 worldSurface-10 更深就放弃。</summary>
    private const int SurfaceDepthSlack = 10;

    /// <summary>原版 14359-14374：倒木上方 ±10 格必须是空的（这里用两个方向同一半径）。</summary>
    private const int ClearanceRadius = 10;

    private const int SaltColumn = 11201;
    private const int SaltJitter = 11202;

    private static readonly int BandSpacing = Spacing(LogCount);

    private readonly int _regionalVersion;

    public PlaceFallenLogPass() : this(0)
    {
    }

    internal PlaceFallenLogPass(int regionalVersion)
        : base("Place Fallen Log", 0.5f,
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
        if (surfaceBase <= SkyScanStart + SurfaceDepthSlack || ctx.Geometry.Width <= 0)
        {
            return;
        }

        int minY = SkyScanStart;
        int maxY = surfaceBase;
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

            // 倒木按 1 格宽落子，但仍要求左右邻列同在本 chunk：下面要检查 (x-1..x+1) 三格土。
            if (!ctx.IsInChunkX(globalX - 1) || !ctx.IsInChunkX(globalX + 1))
            {
                continue;
            }

            TryPlaceLog(ctx, globalX, band, minY, maxY);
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

    /// <summary>
    /// 对应原版 14299-14390 的判定序列：找露天列 → 找地表 → 排除不合适的落点 → 放倒木。
    /// 原版靠 50000 次重试换成功率；区块版每带只有一次机会，找不到就这一带没有倒木。
    /// </summary>
    private static void TryPlaceLog(ChunkGenContext ctx, long globalX, long band, int minY, int maxY)
    {
        int localX = ctx.LocalX(globalX);
        int startY = ctx.HashRange(band, SaltJitter, minY, maxY);

        // 抽中的行不在本 chunk 时既不读也不写：相邻 chunk 会各自重放同一条带，结论一致。
        if (!ctx.IsInChunkY(startY))
        {
            return;
        }

        // 原版 14299：抽中的那一格必须"无图格且无墙"，否则这列是被岩体/洞穴封住的。
        int startLocalY = ctx.LocalY(startY);
        TileSnapshot start = ctx.Chunk[localX, startLocalY];
        if (start.HasTile || start.WallType != 0)
        {
            return;
        }

        // 原版 14310：从抽中的那格继续向下，第一处"有图格或有墙"的行就是地面。
        int chunkEndYExclusive = ctx.ChunkStartY + ctx.Geometry.Height;
        int groundY = startY + 1;
        while (groundY < maxY && groundY < chunkEndYExclusive)
        {
            TileSnapshot probe = ctx.Chunk[localX, ctx.LocalY(groundY)];
            if (probe.HasTile || probe.WallType != 0)
            {
                break;
            }

            groundY++;
        }

        if (groundY >= maxY || groundY >= chunkEndYExclusive)
        {
            return;
        }

        int groundLocalY = ctx.LocalY(groundY);
        TileSnapshot ground = ctx.Chunk[localX, groundLocalY];

        // 原版 14314：地面太深（worldSurface-10 以下）不长倒木。
        if (groundY > (int)ctx.WorldSurfaceBase - SurfaceDepthSlack)
        {
            return;
        }

        // 原版 14377：地面三格必须都是土；这里同时要求左右邻列就是土，避免倒木压在异种材质上。
        if (ground.TileType != DirtTile)
        {
            return;
        }

        if (!IsDirt(ctx, localX - 1, groundLocalY) || !IsDirt(ctx, localX + 1, groundLocalY))
        {
            return;
        }

        // 原版 14377：上方不能有液体。
        if (groundLocalY > 0 && ctx.Chunk[localX, groundLocalY - 1].LiquidAmount > 0)
        {
            return;
        }

        // 原版 14359-14374：倒木上方 ±10 格不能有实心块或背景墙，否则会插进山体/洞穴。
        if (!HasClearance(ctx, localX, groundLocalY))
        {
            return;
        }

        int anchorLocalY = groundLocalY - 1;
        if (anchorLocalY < 0)
        {
            return;
        }

        TileSnapshot anchor = ctx.Chunk[localX, anchorLocalY];
        if (anchor.HasTile)
        {
            return;
        }

        anchor.HasTile = true;
        anchor.TileType = FallenLogTile;
        anchor.FrameX = 0;
        anchor.FrameY = 0;
        anchor.Slope = 0;
        anchor.HalfBlock = false;
        anchor.LiquidAmount = 0;
        anchor.LiquidType = (ushort)LiquidID.Water;
        ctx.Chunk[localX, anchorLocalY] = anchor;
    }

    private static bool IsDirt(ChunkGenContext ctx, int localX, int localY)
    {
        if (localX < 0 || localX >= ctx.Geometry.Width || localY < 0 || localY >= ctx.Geometry.Height)
        {
            return false;
        }

        TileSnapshot tile = ctx.Chunk[localX, localY];
        return tile.HasTile && tile.TileType == DirtTile;
    }

    /// <summary>原版 14361-14374：±10 盒子里不许有实心块，也不许有墙（墙说明这里是洞内而不是地表）。</summary>
    private static bool HasClearance(ChunkGenContext ctx, int localX, int groundLocalY)
    {
        int minX = Math.Max(0, localX - ClearanceRadius);
        int maxX = Math.Min(ctx.Geometry.Width - 1, localX + ClearanceRadius);
        int minY = Math.Max(0, groundLocalY - ClearanceRadius);
        int maxY = groundLocalY - 1;

        for (int x = minX; x <= maxX; x++)
        {
            for (int y = minY; y <= maxY; y++)
            {
                TileSnapshot tile = ctx.Chunk[x, y];
                if (tile.WallType != 0)
                {
                    return false;
                }

                if (tile.HasTile && Main.tileSolid[tile.TileType])
                {
                    return false;
                }
            }
        }

        return true;
    }
}
