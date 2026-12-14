using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;

/// <summary>
/// 微光湖。对应原版 "Shimmer"（AddGenPasses 第 31 项，WorldGen.cs:11455-11506）。
///
/// 原版分两半：
///   1. 选点（11460-11505）：中心 Y 的合法区间是
///      [ (worldSurface + rockLayer) / 2 + 50 , ((maxTilesY - 250) * 2 + rockLayer) / 3 ]，
///      上界再被 maxTilesY - 460 压住，且不得低于下界 + 50；
///      中心 X 落在远离地牢的那一侧（89%..末端-200 或 200..11%）；
///      然后 while (!ShimmerMakeBiome(x, y)) 换点重试，直到落点通过校验。
///   2. 造型（ShimmerMakeBiome，27990-28194）：半径 R = 105..125，两种外形变体
///      （dip/squash = 0.55/2.0 或 0.6/1.3），逐格做三次椭圆判定 ——
///      泥土壳层（竖向 1.4 上方 / 1.2 下方）、挖空腔（竖向 squash）、
///      微光液体（竖向 2.0，竖向半轴 = R * 0.3）；中心行液面 127、其余 255；
///      再挖两条侧向开口隧道（28196-28239，高 = opening-1），
///      0 号变体额外挂一排泥土石笋（28098-28154），最后撒 500 次宝石树。
///
/// 无限世界的换算与取舍：
///   - 原版全图只放 1 个以太区，这里改成固定间距：每 4200 列一个（= 原版小世界宽度，
///     即原版最密的情形）。间距内位置由 band 哈希决定，任何 chunk 都能独立重放。
///   - 原版 while 重试靠全图扫描（出界、撞上 25 / 203 号 tile 就换点）。区块版无法
///     预读邻域，取消重试：落点由 band 唯一确定，代价是极小概率与地牢等结构重叠；
///     原版的 200x200 保护区（11505 AddProtectedStructure）在管线里也没有等价登记点。
///   - 原版 num13 / num14（穹顶线、门洞线）是跨格携带的状态量，逐格重抽会让穹顶边缘
///     逐格跳变；这里改成以 globalX 为键逐列抽，保持同一列内连续。
///   - 逐格随机全部改用 (band, globalX, globalY, draw) 四元哈希，所以可以只遍历与当前
///     chunk 相交的那部分框：裁掉框外格子不会改变框内任何一格的判定结果。
///   - 原版 500 次宝石树（583-589 号）不在本 pass 复现：树干/树冠需要完整的 TileFrame
///     生长链，留给树木装饰 pass。
/// </summary>
public sealed partial class ShimmerPass : ChunkGenPass
{
    /// <summary>原版最小世界宽度。原版每世界固定 1 个以太区，按最密情形折算成固定间距。</summary>
    private const int ShimmerSpacingX = 4200;

    /// <summary>原版中心 Y 下界的额外深度量（11460 的 num = 50）。</summary>
    private const int CenterYOffset = 50;

    /// <summary>原版上界压到 maxTilesY - 330 - 100 - 30，即离地狱顶部留 460 格。</summary>
    private const int BottomReserve = 460;

    /// <summary>原版半径上界 125，用于确定需要重放哪些 band。</summary>
    private const int MaxRadius = 125;

    /// <summary>侧向开口隧道最多再走 100 列（28238 的 Math.Abs(num - X) &lt;= 100）。</summary>
    private const int OpeningReach = 100;

    /// <summary>石笋桥的段数/内层循环上限，只用于兜底防死循环。</summary>
    private const int MaxArchSegments = 64;
    private const int MaxArchIterations = 64;

    // band 级随机位：决定中心点与外形常数，整条 band 只抽一次。
    private const int SaltCenterX = 9801;
    private const int SaltCenterY = 9802;
    private const int SaltVariant = 9803;
    private const int SaltDip = 9804;
    private const int SaltSquash = 9805;
    private const int SaltCup = 9806;
    private const int SaltRadius = 9807;
    private const int SaltOpening = 9808;

    // 格级随机位：同一 (band, x, y) 下按用途分开，避免互相污染。
    private const int DrawCeilingReroll = 0;
    private const int DrawCeilingOffset = 1;
    private const int DrawDoorReroll = 2;
    private const int DrawDoorOffset = 3;
    private const int DrawShell = 10;
    private const int DrawShellInsetLeft = 12;
    private const int DrawShellInsetRight = 13;
    private const int DrawCarve = 20;
    private const int DrawCarveJitter = 22;
    private const int DrawLiquid = 30;
    private const int DrawLiquidJitter = 32;
    private const int DrawLiquidHole = 33;
    private const int DrawOpeningDriftCheck = 40;
    private const int DrawOpeningDrift = 41;
    private const int DrawArchEdgeLeft = 50;
    private const int DrawArchEdgeRight = 51;
    private const int DrawArchStep = 52;
    private const int DrawArchReach = 53;
    private const int DrawArchBudget = 54;
    private const int DrawArchShrink = 55;
    private const int DrawArchDrift = 56;
    private const int DrawArchTip = 57;
    private const int DrawArchTipHang = 58;
    private const int DrawStalactiteSmall = 60;
    private const int DrawStalactiteVariation = 61;

    private const int SaltTile = 9900;

    private readonly int _regionalVersion;

    public ShimmerPass() : this(0)
    {
    }

    public ShimmerPass(int regionalVersion)
        : base("Shimmer", 0.5f,
            category: regionalVersion > 0 ? PassCategory.TerrainShape : PassCategory.StructureAndMacro,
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
        if (ctx.Geometry.Width <= 0 || ctx.MaxTilesY <= BottomReserve)
        {
            return;
        }

        // 原版中心 Y 区间（11461-11470）。worldSurface / rockLayer 用 *Base 近似，
        // 因为这里需要的是全世界统一的一条基准，而不是某一列的地表。
        int minCenterY = (int)(ctx.WorldSurfaceBase + ctx.RockLayerBase) / 2 + CenterYOffset;
        int maxCenterY = (int)((double)((ctx.MaxTilesY - 250) * 2) + ctx.RockLayerBase) / 3;
        if (maxCenterY > ctx.MaxTilesY - BottomReserve)
        {
            maxCenterY = ctx.MaxTilesY - BottomReserve;
        }
        if (maxCenterY <= minCenterY)
        {
            maxCenterY = minCenterY + 50;
        }
        if (minCenterY < 1)
        {
            minCenterY = 1;
        }
        if (maxCenterY > ctx.MaxTilesY - 1)
        {
            maxCenterY = ctx.MaxTilesY - 1;
        }
        if (maxCenterY <= minCenterY)
        {
            return;
        }

        long chunkStartX = ctx.ChunkStartX;
        long chunkEndX = chunkStartX + ctx.Geometry.Width;
        // 池子本体 ±MaxRadius，两条开口隧道还要再往外走 OpeningReach。
        long reach = MaxRadius + OpeningReach;

        long firstBand = ChunkGeometry.FloorDiv(chunkStartX - reach, ShimmerSpacingX);
        long lastBand = ChunkGeometry.FloorDiv(chunkEndX + reach, ShimmerSpacingX);

        for (long band = firstBand; band <= lastBand; band++)
        {
            Site site = BuildSite(ctx, band, minCenterY, maxCenterY);
            CarvePool(ctx, site);
            CarveOpening(ctx, site, -1);
            CarveOpening(ctx, site, 1);
            BuildArch(ctx, site);
        }
    }

    /// <summary>
    /// 抽一个 band 的中心点与外形常数。原版这些值来自 genRand，这里全部由 band 派生，
    /// 因此同一个 band 在任何 chunk 上重放都得到同一个以太区。
    /// </summary>
    private static Site BuildSite(ChunkGenContext ctx, long band, int minCenterY, int maxCenterY)
    {
        // 28000 的两套常数：0 号变体更扁更尖，1 号更圆；两者各自再乘 ±5% 扰动（28101-28103）。
        int variant = ctx.Hash(band, SaltVariant) % 2;
        double dip = variant == 0 ? 0.55 : 0.6;
        double squash = variant == 0 ? 2.0 : 1.3;
        double cup = 0.3;
        dip *= 1.05 - Unit(ctx, band, SaltDip) * 0.1;
        squash *= 1.05 - Unit(ctx, band, SaltSquash) * 0.1;
        cup *= 1.0 - Unit(ctx, band, SaltCup) * 0.1;

        int radius = ctx.HashRange(band, SaltRadius, 105, 125);
        long centerX = band * ShimmerSpacingX + ctx.HashRange(band, SaltCenterX, 0, ShimmerSpacingX);
        int centerY = ctx.HashRange(band, SaltCenterY, minCenterY, maxCenterY);

        // num6 = R * cup（液体竖向半轴）、num7 = R * dip（挖空腔竖向半轴）、num8 = 9..12。
        return new Site(
            band, centerX, centerY, variant, dip, squash, cup, radius,
            (int)(radius * cup),
            (int)(radius * dip),
            ctx.HashRange(band, SaltOpening, 9, 13));
    }

    /// <summary>
    /// 池子本体（ShimmerMakeBiome 28012-28097 的三次椭圆判定）。
    /// 只遍历与当前 chunk 相交的部分：逐格随机以全局坐标为键，裁掉框外格子不影响框内结果。
    /// </summary>
    private static void CarvePool(ChunkGenContext ctx, Site site)
    {
        int radius = site.Radius;
        long boxMinX = site.CenterX - radius;
        long boxMaxX = site.CenterX + radius;
        int boxMinY = site.CenterY - radius;
        int boxMaxY = site.CenterY + radius;

        long fromX = Math.Max(boxMinX, ctx.ChunkStartX);
        long toX = Math.Min(boxMaxX, ctx.ChunkStartX + ctx.Geometry.Width - 1);
        int fromY = Math.Max(boxMinY, ctx.ChunkStartY);
        int toY = Math.Min(boxMaxY, ctx.ChunkStartY + ctx.Geometry.Height - 1);
        if (fromX > toX || fromY > toY)
        {
            return;
        }

        for (long gx = fromX; gx <= toX; gx++)
        {
            int ceilingLine = site.CenterY;
            if (Rand(ctx, site.Band, gx, 0, DrawCeilingReroll, 4) == 0)
            {
                ceilingLine = site.CenterY - Rand(ctx, site.Band, gx, 0, DrawCeilingOffset, 2);
            }

            int doorLine = site.CenterY - site.Opening;
            if (Rand(ctx, site.Band, gx, 0, DrawDoorReroll, 4) == 0)
            {
                doorLine = site.CenterY - site.Opening + Rand(ctx, site.Band, gx, 0, DrawDoorOffset, 2);
            }

            for (int gy = fromY; gy <= toY; gy++)
            {
                int localX = ctx.LocalX(gx);
                int localY = ctx.LocalY(gy);
                TileSnapshot tile = ctx.Chunk[localX, localY];

                // 池子范围内无条件清掉旧液体（28040）：以太区不允许夹水。
                tile.LiquidAmount = 0;
                tile.LiquidType = (ushort)LiquidID.Water;

                // 第一层：泥土壳层。椭圆内整片先按泥土占地，可见与否由内侧留边决定，
                // 靠 active() 而不是 type 来区分「空气」与「壁」（28050-28065）。
                double shellFactor = gy <= site.CenterY ? 1.4 : 1.2;
                int distance = EllipseDistance(
                    ctx, site.Band, gx, gy, site.CenterX, site.CenterY, shellFactor, DrawShell);
                if (distance < radius)
                {
                    tile.TileColor = 0;
                    tile.WallColor = 0;
                    tile.Slope = 0;
                    tile.HalfBlock = false;
                    tile.TileType = TileID.Dirt;

                    int leftInset = 5 + Rand(ctx, site.Band, gx, gy, DrawShellInsetLeft, 2);
                    int rightInset = 5 + Rand(ctx, site.Band, gx, gy, DrawShellInsetRight, 2);
                    if (gx > boxMinX + leftInset && gx < boxMaxX - rightInset)
                    {
                        tile.HasTile = true;
                        tile.FrameX = 0;
                        tile.FrameY = 0;
                    }

                    if (distance < radius * 0.9)
                    {
                        tile.WallType = 0;
                    }
                }

                // 第二层：中间腔体。竖向压缩 squash 让腔体比壳层更扁（28066-28074）。
                distance = EllipseDistance(
                    ctx, site.Band, gx, gy, site.CenterX, site.CenterY, site.SquashFactor, DrawCarve);
                if (gy > doorLine && gy < ceilingLine)
                {
                    tile.HasTile = false;
                }
                double carveLimit = (int)(site.CarveSemi *
                    (1.0 + Rand01(ctx, site.Band, gx, gy, DrawCarveJitter) * 0.02));
                if (gy < ceilingLine && distance < carveLimit)
                {
                    tile.HasTile = false;
                }

                // 第三层：微光液体（28075-28095）。竖向系数固定 2.0，
                // 于是液体是一个比腔体更扁的椭圆，只出现在中心行及以上。
                distance = EllipseDistance(
                    ctx, site.Band, gx, gy, site.CenterX, site.CenterY, 2.0, DrawLiquid);
                double liquidLimit = (int)(site.LiquidSemi *
                    (1.0 + Rand01(ctx, site.Band, gx, gy, DrawLiquidJitter) * 0.025));
                if (gy >= site.CenterY - 1 && distance < liquidLimit)
                {
                    // 正好落在半轴内侧一格时只挖一半，池底才不会整片空洞（28080）。
                    if (gy <= site.CenterY + 2
                        || distance != site.LiquidSemi - 1
                        || Rand(ctx, site.Band, gx, gy, DrawLiquidHole, 2) != 0)
                    {
                        tile.HasTile = false;
                    }

                    if (gy >= site.CenterY)
                    {
                        tile.LiquidType = (ushort)LiquidID.Shimmer;
                        tile.LiquidAmount = gy == site.CenterY ? (byte)127 : byte.MaxValue;
                    }
                }

                ctx.Chunk[localX, localY] = tile;
            }
        }
    }

    /// <summary>
    /// 侧向开口隧道（ShimmerMakeBiomeOpening，28196-28239）。
    /// 原版从池壁往外挖，直到某一列前方不再有实心块（挖进了天然洞穴）或走满 100 列。
    /// </summary>
    private static void CarveOpening(ChunkGenContext ctx, Site site, int direction)
    {
        long x = site.CenterX + direction * site.Radius;
        int y = site.CenterY;
        int size = site.Opening - 1;

        for (int step = 0; step < OpeningReach; step++)
        {
            x += direction;
            bool hitAir = true;
            for (int i = y - size + 1; i < y - 1; i++)
            {
                if (IsSolid(ctx, x, i))
                {
                    hitAir = false;
                }
                if (IsSolid(ctx, x + direction, i))
                {
                    hitAir = false;
                }
                if (IsSolid(ctx, x + direction * 2, i))
                {
                    hitAir = false;
                }
                ClearTile(ctx, x, i);
            }

            // 隧道后方那一列也要打通，否则开口会被池壁的壳层挡住（28221-28224）。
            for (int j = y - size; j < y; j++)
            {
                ClearTile(ctx, x - direction, j);
            }

            if (IsSolid(ctx, x - direction, y - size - 1))
            {
                ClearWall(ctx, x - direction, y - size - 1);
            }
            if (IsSolid(ctx, x - direction, y))
            {
                ClearWall(ctx, x - direction, y);
            }

            // 隧道随行进随机上下摆动一格（28233-28236）。
            if (Rand(ctx, site.Band, x, step, DrawOpeningDriftCheck, 2) == 0)
            {
                y += RandRange(ctx, site.Band, x, step, DrawOpeningDrift, -1, 2);
            }

            if (hitAir || Math.Abs(x - site.CenterX) > OpeningReach + site.Radius)
            {
                break;
            }
        }
    }

    /// <summary>
    /// 0 号变体的泥土石笋桥（28098-28154）。只在液体椭圆上方一排位置撒段，
    /// 每段都是从穹顶垂下的石笋，段与段之间按 9..13 列步进。
    /// </summary>
    private static void BuildArch(ChunkGenContext ctx, Site site)
    {
        if (site.Variant != 0)
        {
            return;
        }

        long leftEdge = (long)((double)site.CenterX - site.Radius * site.CupFactor)
            - RandRange(ctx, site.Band, 0, 0, DrawArchEdgeLeft, -15, 1) - 5;
        long rightEdge = (long)((double)site.CenterX + site.Radius * site.CupFactor)
            + RandRange(ctx, site.Band, 0, 0, DrawArchEdgeRight, 0, 16);

        long m = leftEdge;
        int segment = 0;
        while (m < rightEdge && segment < MaxArchSegments)
        {
            m = BuildArchSegment(ctx, site, m, segment);
            m += RandRange(ctx, site.Band, m, segment, DrawArchStep, 9, 14);
            segment++;
        }
    }

    /// <summary>
    /// 单段石笋：先向上找穹顶，再从上往下逐层收缩成锥形；返回值是段内漂移后的 m，
    /// 因为原版在内层也会对 m 做 ±1 的扰动（28127）。
    /// </summary>
    private static long BuildArchSegment(ChunkGenContext ctx, Site site, long m, int segment)
    {
        // 原版 while (!active) num17-- 会一直扫到实心块。chunk 外读不到时按「未实心」继续上探，
        // 探到框顶仍没有实心就放弃这一节；每节的随机都以 (m, segment) 为键，
        // 所以放弃某一节不会让其他节错位。
        int topY = site.CenterY - 3;
        int scanLimit = site.CenterY - site.Radius;
        while (!IsSolid(ctx, m, topY))
        {
            topY--;
            if (topY < scanLimit)
            {
                return m;
            }
        }
        topY -= 4;

        int reach = RandRange(ctx, site.Band, m, segment, DrawArchReach, 5, 10);
        int budget = RandRange(ctx, site.Band, m, segment, DrawArchBudget, 15, 21);
        int grow = 0;
        int iteration = 0;
        long n = m - reach;

        while (true)
        {
            for (n = m - reach; n < m + reach; n++)
            {
                WriteActiveDirt(ctx, n, topY);
            }

            grow++;
            int slot = segment * 64 + iteration;
            if (Rand(ctx, site.Band, m, slot, DrawArchShrink, 3) < grow)
            {
                grow = 0;
                reach--;
                m += RandRange(ctx, site.Band, m, slot, DrawArchDrift, -1, 2);
            }
            if (budget <= 0)
            {
                reach--;
            }
            budget--;
            topY++;
            iteration++;

            if (reach <= 0 || iteration >= MaxArchIterations)
            {
                break;
            }
        }

        n -= RandRange(ctx, site.Band, m, segment, DrawArchTip, 1, 3);
        WriteActiveDirt(ctx, n, topY - 2);
        WriteActiveDirt(ctx, n, topY - 1);
        WriteActiveDirt(ctx, n, topY);
        if (Rand(ctx, site.Band, m, segment, DrawArchTipHang, 2) == 0)
        {
            WriteActiveDirt(ctx, n, topY + 1);
            PlaceTight(ctx, site.Band, n, topY + 2);
        }
        else
        {
            PlaceTight(ctx, site.Band, n, topY + 1);
        }

        return m;
    }

    /// <summary>
    /// 原版 PlaceTight → PlaceUncheckedStalactite：穹顶是实心、本格与下一格为空且没有微光时，
    /// 挂一根 165 号石笋。以太区穹顶恒为 1 号泥土，所以只保留泥土那一支的 frame 表
    /// （54 + variation * 18），其余穹顶类型的查表在这里用不到。
    /// </summary>
    private static void PlaceTight(ChunkGenContext ctx, long band, long gx, int gy)
    {
        if (!IsSolid(ctx, gx, gy - 1))
        {
            return;
        }
        if (!TryGetTile(ctx, gx, gy, out TileSnapshot self) || self.HasTile)
        {
            return;
        }
        if (self.LiquidType == LiquidID.Shimmer)
        {
            return;
        }
        if (TryGetTile(ctx, gx, gy + 1, out TileSnapshot below) && below.HasTile)
        {
            return;
        }

        bool preferSmall = Rand(ctx, band, gx, gy, DrawStalactiteSmall, 2) == 0;
        int variation = Rand(ctx, band, gx, gy, DrawStalactiteVariation, 3);
        int frameX = 54 + variation * 18;
        if (preferSmall)
        {
            WriteStalactite(ctx, gx, gy, frameX, 72);
        }
        else
        {
            WriteStalactite(ctx, gx, gy, frameX, 0);
            WriteStalactite(ctx, gx, gy + 1, frameX, 18);
        }
    }

    /// <summary>
    /// 椭圆距离：与原版逐格表达式同形 —— 横竖各自乘 ±2% 抖动，竖向额外乘外形系数，
    /// 最后截断成 int 再比较阈值。
    /// </summary>
    private static int EllipseDistance(
        ChunkGenContext ctx, long band, long gx, int gy,
        long centerX, int centerY, double verticalFactor, int drawBase)
    {
        double dx = Math.Abs(gx - centerX)
            * (1.0 + Rand01(ctx, band, gx, gy, drawBase) * 0.02);
        double dy = Math.Abs(gy - centerY) * verticalFactor
            * (1.0 + Rand01(ctx, band, gx, gy, drawBase + 1) * 0.02);
        return (int)Math.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>
    /// WorldGen.SolidTile 的近似。生成阶段还没有斜坡/半砖的语义，用 HasTile 足够；
    /// chunk 外读不到时按「实心」处理，这样开口隧道的走向不与邻块的生成顺序相关。
    /// </summary>
    private static bool IsSolid(ChunkGenContext ctx, long gx, int gy)
    {
        if (!TryGetTile(ctx, gx, gy, out TileSnapshot tile))
        {
            return true;
        }
        return tile.HasTile && tile.Slope == 0 && !tile.HalfBlock;
    }

    private static bool TryGetTile(ChunkGenContext ctx, long gx, int gy, out TileSnapshot tile)
    {
        tile = default;
        if (!ctx.IsInChunk(gx, gy))
        {
            return false;
        }
        tile = ctx.Chunk[ctx.LocalX(gx), ctx.LocalY(gy)];
        return true;
    }

    private static void ClearTile(ChunkGenContext ctx, long gx, int gy)
    {
        if (!TryGetTile(ctx, gx, gy, out TileSnapshot tile) || !tile.HasTile)
        {
            return;
        }
        tile.HasTile = false;
        tile.FrameX = 0;
        tile.FrameY = 0;
        ctx.Chunk[ctx.LocalX(gx), ctx.LocalY(gy)] = tile;
    }

    private static void ClearWall(ChunkGenContext ctx, long gx, int gy)
    {
        if (!TryGetTile(ctx, gx, gy, out TileSnapshot tile) || tile.WallType == 0)
        {
            return;
        }
        tile.WallType = 0;
        ctx.Chunk[ctx.LocalX(gx), ctx.LocalY(gy)] = tile;
    }

    /// <summary>石笋桥的骨架：1 号泥土直接激活写入（原版 28119-28120）。</summary>
    private static void WriteActiveDirt(ChunkGenContext ctx, long gx, int gy)
    {
        if (!TryGetTile(ctx, gx, gy, out TileSnapshot tile))
        {
            return;
        }
        tile.HasTile = true;
        tile.TileType = TileID.Dirt;
        tile.FrameX = 0;
        tile.FrameY = 0;
        ctx.Chunk[ctx.LocalX(gx), ctx.LocalY(gy)] = tile;
    }

    private static void WriteStalactite(ChunkGenContext ctx, long gx, int gy, int frameX, int frameY)
    {
        if (!TryGetTile(ctx, gx, gy, out TileSnapshot tile))
        {
            return;
        }
        tile.HasTile = true;
        tile.TileType = TileID.Stalactite;
        tile.FrameX = (short)frameX;
        tile.FrameY = (short)frameY;
        ctx.Chunk[ctx.LocalX(gx), ctx.LocalY(gy)] = tile;
    }

    /// <summary>band 级单位随机，用于外形常数扰动。</summary>
    private static double Unit(ChunkGenContext ctx, long band, int salt)
    {
        return ctx.Hash(band, salt) / (double)int.MaxValue;
    }

    /// <summary>返回 [0, max) 的格级随机。</summary>
    private static int Rand(ChunkGenContext ctx, long band, long x, int y, int draw, int max)
    {
        if (max <= 1)
        {
            return 0;
        }
        return ctx.Hash(Key(band, x, y, draw), SaltTile) % max;
    }

    /// <summary>返回 [min, max) 的格级随机，对应原版 genRand.Next(min, max)。</summary>
    private static int RandRange(
        ChunkGenContext ctx, long band, long x, int y, int draw, int min, int max)
    {
        if (max <= min)
        {
            return min;
        }
        return min + ctx.Hash(Key(band, x, y, draw), SaltTile) % (max - min);
    }

    /// <summary>返回 [0,1) 的格级随机，对应原版 genRand.NextDouble。</summary>
    private static double Rand01(ChunkGenContext ctx, long band, long x, int y, int draw)
    {
        return ctx.Hash(Key(band, x, y, draw), SaltTile) / (double)int.MaxValue;
    }

    /// <summary>
    /// 把 (band, globalX, globalY, draw) 混成一个键。混四种量而不是只用坐标，
    /// 是为了让同一个 band 内的不同用途彼此独立，同时保证跨 chunk 重放一致。
    /// </summary>
    private static long Key(long band, long x, int y, int draw)
    {
        unchecked
        {
            return band * 0x3C6EF372FE94F82BL
                ^ x * 0x517CC1B727220A95L
                ^ (long)y * (long)0x165667B19E3779F9UL
                ^ (long)draw * 0x2545F4914F6CDD1DL;
        }
    }

    /// <summary>一个以太区的全部定值。对应原版 ShimmerMakeBiome 开头抽的那批局部变量。</summary>
    private readonly struct Site
    {
        public Site(
            long band, long centerX, int centerY, int variant,
            double dipFactor, double squashFactor, double cupFactor, int radius,
            int liquidSemi, int carveSemi, int opening)
        {
            Band = band;
            CenterX = centerX;
            CenterY = centerY;
            Variant = variant;
            DipFactor = dipFactor;
            SquashFactor = squashFactor;
            CupFactor = cupFactor;
            Radius = radius;
            LiquidSemi = liquidSemi;
            CarveSemi = carveSemi;
            Opening = opening;
        }

        public long Band { get; }

        public long CenterX { get; }

        public int CenterY { get; }

        /// <summary>原版 num：0 = 带石笋桥的扁变体，1 = 圆变体。</summary>
        public int Variant { get; }

        /// <summary>原版 num2：挖空腔的竖向压缩。</summary>
        public double DipFactor { get; }

        /// <summary>原版 num3：中间腔体的竖向压缩。</summary>
        public double SquashFactor { get; }

        /// <summary>原版 num4：液体椭圆的竖向比例。</summary>
        public double CupFactor { get; }

        /// <summary>原版 num5。</summary>
        public int Radius { get; }

        /// <summary>原版 num6。</summary>
        public int LiquidSemi { get; }

        /// <summary>原版 num7。</summary>
        public int CarveSemi { get; }

        /// <summary>原版 num8。</summary>
        public int Opening { get; }
    }
}
