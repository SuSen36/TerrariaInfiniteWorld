using System;
using Terraria;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Shared;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 地表湖泊。对应原版 "Lakes"（AddGenPasses 第 23 项，WorldGen.cs:10961-11097）
/// 与它唯一调用的挖湖函数 WorldGen.SonOfLakinater（WorldGen.cs:74421-74601）。
///
/// 原版选点：湖数 = genRand.Next(3k, 6k)，k = maxTilesX / 4200（8400 宽 → 6..10 个）；
/// 每个湖先在 x ∈ [lakesBeachAvoidance, maxTilesX - lakesBeachAvoidance) 取列，
/// 从 worldSurfaceLow - 20 往下扫到第一个非空气格 j（扫到 worldSurface 或撞到墙就放弃），
/// 再要求 j 距起点 ≤ 10、j 上方 20 格与 ±60 列无实心/墙、±20 列处必须是实心、
/// 120x120 框内 80% 实心、且不撞地下沙漠，才放湖。
///
/// 原版造形（SonOfLakinater，本类逐格照搬）：
///   strength = Next(15,31)、steps = Next(30,61)，各 1/5 概率同时 ×1.3；
///   方向 speedX ∈ ±(0.01..0.15)（3/4）或 ±(0.00..0.50)（1/4，同时把漂移幅度放大约 2 倍），
///   speedY ∈ 0..1；每步 radius -= Next(11)*0.1，窗口 [x ± radius*4] × [y - radius*3, y + radius*2]，
///   椭圆权重按 num2/num5 从 (0.6, 1.4) 线性插值到 (0.3, 5.0)，
///   dist < radius*0.4 处挖空并灌水（l ≥ j 且 l ≤ j+1 的顶行要先过 WillWaterPlacedHereStayPut），
///   挖到的泥(59)/丛林草(60) 会向四邻蔓延丛林草，另有「用墙补湖底」与「首步云面开口」两个分支。
///
/// 无限世界为什么不照抄选点、又为什么不换成 TileRunner：
///   1. 选点用分带：原版湖数按 maxTilesX 线性缩放，所以每列密度 4.5/4200 与世界宽度无关，
///      换算成带间距 933 列。不能用「密度 × 30000 格」那一套——湖泊只占地表薄带，
///      按面积折会把纵深当成可用空间，湖数直接被放大一个数量级。
///   2. 造形不能换 TileRunner：TileRunner 是曼哈顿菱形 + 每步半宽收束，
///      而原版湖是各向异性椭圆且权重随进度从「宽扁」插值到「窄深」，
///      菱形挖出来是漏斗，不是平底湖。这里改为直接逐格遍历，只在写入时裁到本 chunk。
///   3. j 用 TerrainProfile.GetSurfaceYInt(globalX) 取全球列地表，不用本 chunk 的 SurfaceYInt：
///      同一个湖在相邻 chunk 上必须落在同一个 j，否则湖沿会沿 chunk 边界错开一层。
///   4. 逐格随机（radius 衰减、方向漂移）改为 (band, step) 哈希。原版是全局 genRand 顺序流，
///      按 chunk 裁剪遍历会让序列错位；用 band 派生才能让任何 chunk 独立重放出同一个湖。
///
/// 已知差异：
///   - 选点的邻域校验（80% 实心、不撞地下沙漠、与已有湖/洞穴/隧道保持距离）没有搬：
///     这些校验要读整幅邻域，且依赖此前 pass 已落地。分带间距 933 列天然满足「湖间距」，
///     其余校验留下的后果是极少数湖会落在地下洞穴顶上，水面仍与地表齐平。
///   - WillWaterPlacedHereStayPut 降级为「下方格是实心或有液体才算站得住」；
///     下方格落在 chunk 外时按「站得住」处理，避免相邻 chunk 对同一湖面行给出相反结论。
/// </summary>
public sealed class LakesPass : ChunkGenPass
{
    /// <summary>原版每列期望湖数：Next(3k,6k) / maxTilesX = 4.5 / 4200。</summary>
    private const double LakesPerColumn = 4.5 / 4200.0;

    /// <summary>单湖最大水平影响：radius 上限 30*1.3 的 4 倍窗口，加方向漂移累积上限。</summary>
    private const int SearchRadius = 240;

    /// <summary>原版 strength 区间 Next(15, 31)。</summary>
    private const int MinStrength = 15;
    private const int MaxStrength = 31;

    /// <summary>原版 steps 区间 Next(30, 61)。</summary>
    private const int MinSteps = 30;
    private const int MaxSteps = 61;

    /// <summary>原版 1/5 概率把 strength 与 steps 同时放大的系数。</summary>
    private const double BoostFactor = 1.3;

    /// <summary>原版循环终止条件 num &gt; 3.0。</summary>
    private const double RadiusFloor = 3.0;

    /// <summary>原版湖顶行相对 j 的上浮量（num11 = j + 5）。</summary>
    private const int WaterTopOffset = 5;

    private const int SaltCenter = 7901;
    private const int SaltStrength = 7902;
    private const int SaltSteps = 7903;
    private const int SaltBoost = 7904;
    private const int SaltDirX = 7905;
    private const int SaltDriftAmp = 7906;
    private const int SaltDirY = 7907;
    private const int SaltLava = 7908;
    private const int SaltRadiusStep = 7920;
    private const int SaltDriftStep = 7980;

    private readonly bool _regional;

    public LakesPass() : this(false)
    {
    }

    public LakesPass(bool regional)
        : base("Lakes", 1.5f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: regional ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
    {
        _regional = regional;
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (_regional) ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyBatch(ctx, ChunkGenerator.RegionalLakesVersion);
        else ApplyLegacy(ctx);
    }

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        if (width <= 0 || ctx.MaxTilesY < 100)
        {
            return;
        }

        // 带间距 = 1 / 每列密度 = 933 列；与原版「整图 6..10 个湖」的间距同一量级。
        int bandSpacing = Math.Max(8, (int)Math.Round(1.0 / LakesPerColumn));
        if (bandSpacing <= 0)
        {
            return;
        }

        long chunkStartX = ctx.ChunkStartX;
        long chunkEndX = chunkStartX + width;
        long firstBand = ChunkGeometry.FloorDiv(chunkStartX - SearchRadius, bandSpacing);
        long lastBand = ChunkGeometry.FloorDiv(chunkEndX + SearchRadius, bandSpacing);

        for (long band = firstBand; band <= lastBand; band++)
        {
            long centerX = band * bandSpacing + ctx.HashRange(band, SaltCenter, 0, bandSpacing);

            // 原版的 j 是「从天上往下第一个实心格」，对一列而言就是地表那一行。
            int topY = ctx.TerrainProfile.GetSurfaceYInt(centerX);
            if (topY <= 1 || topY >= ctx.MaxTilesY - 1)
            {
                continue;
            }

            CarveLake(ctx, band, centerX, topY);
        }
    }

    /// <summary>
    /// 一个湖的完整造形。所有随机量只由 band（或 band + step）决定，
    /// 因此同一个 band 在任何 chunk 上重放出的湖形状一致，只有写入被裁到当前 chunk。
    /// </summary>
    private static void CarveLake(ChunkGenContext ctx, long band, long centerX, int topY)
    {
        double radius = ctx.HashRange(band, SaltStrength, MinStrength, MaxStrength);
        double stepsTotal = ctx.HashRange(band, SaltSteps, MinSteps, MaxSteps);
        if ((ctx.Hash(band, SaltBoost) % 5) == 0)
        {
            radius *= BoostFactor;
            stepsTotal *= BoostFactor;
        }

        // 原版 getGoodWorldGen（十周年）有 1/3 概率把湖灌成岩浆；这里按 band 派生同一概率。
        bool lava = WorldGen.getGoodWorldGen && (ctx.Hash(band, SaltLava) % 3) == 0;

        // 原版 3/4 概率是小漂移、1/4 概率是大漂移，大漂移同时把漂移幅度从 0.002 抬到 0.004+。
        double driftAmp;
        double speedX;
        if ((ctx.Hash(band, SaltDirX) % 4) != 0)
        {
            speedX = ctx.HashRange(band, SaltDirX + 1, -15, 16) * 0.01;
            driftAmp = Unit(ctx, band, SaltDriftAmp) * 0.002;
        }
        else
        {
            speedX = ctx.HashRange(band, SaltDirX + 2, -50, 51) * 0.01;
            driftAmp = Unit(ctx, band, SaltDriftAmp + 1) * 0.004 + 0.001;
        }

        double speedY = ctx.HashRange(band, SaltDirY, 0, 101) * 0.01;

        double posX = centerX;
        double posY = topY;
        double remaining = stepsTotal;
        int stepLimit = (int)Math.Ceiling(stepsTotal);
        int waterTop = topY + WaterTopOffset;
        double surfaceLow = ctx.WorldSurfaceBase;

        for (int step = 0; step < stepLimit; step++)
        {
            if (radius <= RadiusFloor || remaining <= 0.0)
            {
                break;
            }

            // 原版每步先衰减半径再减步数，且减步数在前、用衰减前的 num2 算插值进度；顺序不能换。
            radius -= ctx.HashRange(band, SaltRadiusStep + step, 0, 11) * 0.1;
            remaining -= 1.0;
            double progress = remaining / stepsTotal;

            long minX = (long)(posX - radius * 4.0);
            long maxX = (long)(posX + radius * 4.0);
            int minY = (int)(posY - radius * 3.0);
            int maxY = (int)(posY + radius * 2.0);

            // 步子可能已经走出本 chunk：先比包围盒再逐格，避免为远处的步白白跑几万格。
            if (!BoxTouchesChunk(ctx, minX, maxX, minY, maxY))
            {
                AdvanceStep(ctx, band, ref posX, ref posY, ref speedX, ref speedY,
                    driftAmp, remaining, stepsTotal, step);
                continue;
            }

            for (long globalX = minX; globalX < maxX; globalX++)
            {
                for (int globalY = minY; globalY < maxY; globalY++)
                {
                    // 裁到本 chunk：chunk 外的格既不读也不写，判定所需的一切都来自 band 与全球基准，
                    // 所以裁掉不改变 chunk 内任何一格的结论。
                    if (!ctx.IsInChunk(globalX, globalY))
                    {
                        continue;
                    }

                    ApplyLakeCell(ctx, globalX, globalY, posX, posY, centerX, topY, waterTop,
                        surfaceLow, radius, maxX, progress, remaining, stepsTotal, lava);
                }
            }

            AdvanceStep(ctx, band, ref posX, ref posY, ref speedX, ref speedY,
                driftAmp, remaining, stepsTotal, step);
        }
    }

    /// <summary>
    /// 推进一个步长：位置累加速度，速度再受漂移与两处 clamp 修正。
    /// 抽成方法是因为「步包围盒没碰到本 chunk」时也要照常推进，否则后续步的轨迹会错位。
    /// </summary>
    private static void AdvanceStep(
        ChunkGenContext ctx,
        long band,
        ref double posX,
        ref double posY,
        ref double speedX,
        ref double speedY,
        double driftAmp,
        double remaining,
        double stepsTotal,
        int step)
    {
        posX += speedX;
        posY += speedY;

        speedX += ctx.HashRange(band, SaltDriftStep + step * 2, -100, 101) * driftAmp;
        speedY += ctx.HashRange(band, SaltDriftStep + step * 2 + 1, -100, 101) * 0.01;
        if (speedX > 1.0) speedX = 1.0;
        else if (speedX < -1.0) speedX = -1.0;
        if (speedY > 1.0) speedY = 1.0;

        // 原版保证 Y 速度不低于剩余进度对应的下界，湖只会往下鼓，不会往上翻水。
        double minDown = 0.5 * (1.0 - remaining / stepsTotal);
        if (speedY < minDown)
        {
            speedY = minDown;
        }
    }

    /// <summary>包围盒是否与本 chunk 相交。仅用于省掉完全落在 chunk 外的步。</summary>
    private static bool BoxTouchesChunk(ChunkGenContext ctx, long minX, long maxX, int minY, int maxY)
    {
        long chunkEndX = ctx.ChunkStartX + ctx.Geometry.Width;
        int chunkEndY = ctx.ChunkStartY + ctx.Geometry.Height;
        return maxX >= ctx.ChunkStartX && minX < chunkEndX && maxY >= ctx.ChunkStartY && minY < chunkEndY;
    }

    /// <summary>
    /// 单格判定，逐分支对应 SonOfLakinater 74503-74577：
    /// 内椭圆挖空灌水 → 中椭圆用墙补底 → 首步云面开口。
    /// </summary>
    private static void ApplyLakeCell(
        ChunkGenContext ctx,
        long globalX,
        int globalY,
        double posX,
        double posY,
        long centerX,
        int topY,
        int waterTop,
        double surfaceLow,
        double radius,
        long windowRight,
        double progress,
        double remaining,
        double stepsTotal,
        bool lava)
    {
        int localX = (int)(globalX - ctx.ChunkStartX);
        int localY = globalY - ctx.ChunkStartY;
        TileSnapshot tile = ctx.Chunk[localX, localY];

        // 原版椭圆：横向权重 0.6、纵向 1.4，随进度插值到 0.3 / 5.0（越来越窄深）。
        double wx = Math.Abs(globalX - posX) * 0.6;
        double wy = Math.Abs(globalY - posY) * 1.4;
        double wxEnd = Math.Abs(globalX - posX) * 0.3;
        double wyEnd = Math.Abs(globalY - posY) * 5.0;
        wx = Lerp(wx, wxEnd, progress);
        wy = Lerp(wy, wyEnd, progress);
        double dist = Math.Sqrt(wx * wx + wy * wy);

        if (dist < radius * 0.4)
        {
            if (globalY >= topY)
            {
                // 湖顶两行只在「水站得住」时灌，否则会在湖岸上挂出一条悬空水膜。
                bool canFill = globalY > topY + 1 || WaterStaysPut(ctx, globalX, globalY);
                if (canFill)
                {
                    FillLiquid(ctx, localX, localY, ref tile, lava);
                }
            }

            CarveTile(ctx, localX, localY, ref tile);
            return;
        }

        if (globalY > topY + 1 && dist < radius && tile.LiquidAmount == 0)
        {
            // 原版这一支只把格「激活」、不改类型：湖底贴着背景墙的部分重新长出实心，
            // 免得挖穿带墙的地层后留下悬空墙。四个邻居必须都可见才判定，否则跳过。
            if (Math.Abs(globalX - posX) * 0.8 < radius && tile.WallType > 0
                && WallAt(ctx, globalX - 1, globalY) > 0
                && WallAt(ctx, globalX + 1, globalY) > 0
                && WallAt(ctx, globalX, globalY + 1) > 0)
            {
                tile.HasTile = true;
                ctx.Chunk[localX, localY] = tile;
            }

            return;
        }

        // 首步云面开口：原版只在 num2 == num5 - 1（第一次迭代）、湖顶以上、且该格不是云时执行。
        if (globalY >= topY
            || remaining != stepsTotal - 1.0
            || !((double)globalY > surfaceLow - 20.0)
            || (tile.HasTile && TileID.Sets.Clouds[tile.TileType]))
        {
            return;
        }

        long span = windowRight - centerX;
        if (span <= 0)
        {
            return;
        }

        double nx = Math.Abs(globalX - centerX) * 0.7;
        double ny = Math.Abs(globalY - waterTop) * 1.35;
        double near = Math.Sqrt(nx * nx + ny * ny);
        double halfWidth = radius * 0.4;

        double taper = Math.Abs(globalX - centerX) / (double)span;
        taper = 1.0 - taper;
        taper *= 2.3;
        taper *= taper;
        taper *= taper;

        if (globalY < waterTop && nx < halfWidth + Math.Abs(globalY - waterTop) * 0.5 * taper)
        {
            CarveTile(ctx, localX, localY, ref tile);
        }
    }

    /// <summary>
    /// 挖空一格，并复刻原版紧跟其后的丛林草蔓延：
    /// 原版对 type == 59/60 的格调用 SpreadGrass(k±1, l) 与 (k, l+1)，把邻格泥变成丛林草。
    /// </summary>
    private static void CarveTile(ChunkGenContext ctx, int localX, int localY, ref TileSnapshot tile)
    {
        ushort wasType = tile.TileType;
        bool hadTile = tile.HasTile;

        if (hadTile)
        {
            tile.HasTile = false;
            tile.TileType = 0;
            tile.FrameX = 0;
            tile.FrameY = 0;
            ctx.Chunk[localX, localY] = tile;
        }

        if (!hadTile || (wasType != TileID.Mud && wasType != TileID.JungleGrass))
        {
            return;
        }

        GrassSpreadChunk.Spread(ctx, localX - 1, localY, TileID.Mud, TileID.JungleGrass);
        GrassSpreadChunk.Spread(ctx, localX + 1, localY, TileID.Mud, TileID.JungleGrass);
        GrassSpreadChunk.Spread(ctx, localX, localY + 1, TileID.Mud, TileID.JungleGrass);
    }

    /// <summary>
    /// 原版 liquid = 255 + lava(lava) 的等价物。只写液体，不动图格与墙。
    /// </summary>
    private static void FillLiquid(ChunkGenContext ctx, int localX, int localY, ref TileSnapshot tile, bool lava)
    {
        tile.LiquidAmount = byte.MaxValue;
        tile.LiquidKind = lava ? LiquidKind.Lava : LiquidKind.Water;
        ctx.Chunk[localX, localY] = tile;
    }

    /// <summary>
    /// WillWaterPlacedHereStayPut 的降级版：下方格是实心或有液体，水才留在这两行里。
    /// 下方落在 chunk 外时按「留得住」处理——否则相邻 chunk 会对同一湖面行给出相反结果，
    /// 在边界上留下一条一格宽的水缝。
    /// </summary>
    private static bool WaterStaysPut(ChunkGenContext ctx, long globalX, int globalY)
    {
        if (!ctx.IsInChunk(globalX, globalY + 1))
        {
            return true;
        }

        TileSnapshot below = ctx.Chunk[ctx.LocalX(globalX), ctx.LocalY(globalY + 1)];
        return below.HasTile || below.LiquidAmount > 0;
    }

    /// <summary>
    /// 读指定格的墙。chunk 外返回 0（当作没墙），只影响「用墙补湖底」这一支的取舍。
    /// </summary>
    private static ushort WallAt(ChunkGenContext ctx, long globalX, int globalY)
    {
        if (!ctx.IsInChunk(globalX, globalY))
        {
            return 0;
        }

        return ctx.Chunk[ctx.LocalX(globalX), ctx.LocalY(globalY)].WallType;
    }

    private static double Lerp(double from, double to, double amount)
    {
        return from + (to - from) * amount;
    }

    /// <summary>[0,1) 的确定性小数，对应原版 genRand.NextDouble()。</summary>
    private static double Unit(ChunkGenContext ctx, long key, int salt)
    {
        return ctx.Hash(key, salt) / (double)int.MaxValue;
    }
}
