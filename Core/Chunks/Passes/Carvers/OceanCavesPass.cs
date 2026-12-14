using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Carvers;

/// <summary>按地牢侧选取海床入口，记录洞道最后一个可藏宝的位置。</summary>
public sealed partial class OceanCavesPass : ChunkGenPass
{
    /// <summary>每段海洋期望洞数：两侧各 1/3 命中。</summary>
    private const double CaveStartsPerOceanBand = 2.0 / 3.0;

    /// <summary>海洋带长度基准（BiomeStream 的 Ocean 区间 250..400 取中值）。</summary>
    private const double OceanBandLength = 325.0;

    /// <summary>海洋洞纵向作用厚度，只用于把「每段海洋」折成「每格」密度。</summary>
    private const double OceanCaveDepthSpan = 100.0;

    private const int MinBandSpacing = 64;

    /// <summary>单洞最大水平行程：起始 speedX 上限 0.85、步数上限约 1000，取 900 覆盖。</summary>
    private const int BandReach = 900;

    /// <summary>原版 budget = Next(600, 800)。</summary>
    private const int MinBudget = 600;
    private const int MaxBudget = 800;

    /// <summary>原版 radius = Next(17, 25)，地板 num6 = 4.0。</summary>
    private const int MinRadius = 17;
    private const int MaxRadius = 25;
    private const double RadiusFloor = 4.0;

    /// <summary>原版「radius &lt; num6 + 2 或 budget &lt; 20 就停挖」。</summary>
    private const double RadiusCarveCutoff = RadiusFloor + 2.0;
    private const double BudgetCarveCutoff = 20.0;

    /// <summary>原版每步的位移与衰减常量。</summary>
    private const double DescendBudgetStep = 0.5;
    private const double AscendBudgetStep = 1.0;
    private const double LandShrink = 0.96;

    /// <summary>轴线水柱：宽 5（k ± 2）、高 100。</summary>
    private const int ColumnHalfWidth = 2;
    private const int ColumnHeight = 100;

    /// <summary>迭代保险丝。原版靠 budget 归零退出，这一步数远大于任何真实洞。</summary>
    private const int MaxIterations = 4000;

    private const ushort SandShell = TileID.Sand;
    private const ushort HardenedSandShell = TileID.HardenedSand;

    private const int SaltStartDirX = 7801;
    private const int SaltStartDirY = 7802;
    private const int SaltRadius = 7803;
    private const int SaltBudget = 7804;
    private const int SaltDecay = 7900;
    private const int SaltDriftX = 7905;
    private const int SaltDriftY = 7910;
    private const int SaltCenter = 7950;

    private readonly bool _regional;

    public OceanCavesPass() : this(false)
    {
    }

    public OceanCavesPass(bool regional)
        : base("Create Ocean Caves", 0.5f,
            category: regional ? PassCategory.TerrainShape : PassCategory.CaveAndCarving,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: regional ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
    {
        _regional = regional;
    }

    public override void Apply(ChunkGenContext ctx)
    {
        RegionalTerrain region = ctx.Region;
        const int version = ChunkGenerator.RegionalOceanCavesVersion;
        BatchField layer;
        lock (region.GenerationLock)
        {
            layer = region.GenerationInput(ctx, version);
            if (!layer.Published)
            {
                GenerateOceanCaves(layer);
                layer.Publish();
            }
        }
        layer.Project(ctx);
    }

    /// <summary>
    /// 海洋水下洞穴。对应原版 "Create Ocean Caves"（WorldGen.cs:11430-11453）与其唯一调用体
    /// WorldGen.oceanCave（WorldGen.cs:70882-71180）。
    ///
    /// 原版选点：两侧各掷一次 genRand.Next(3) == 0（remix 世界为 Next(2)），命中侧在
    /// x ∈ [55, 95) 或 [maxTilesX-95, maxTilesX-55) 起洞，j 从 y=0 往下扫到第一个实心格（海床）。
    ///
    /// 原版造形（本类逐段照搬）：
    ///   speedX 起始 0.25..0.50（左半）或 -0.35..-0.85（右半），speedY 起始 0.4..0.65；
    ///   radius = Next(17,25)、budget = Next(600,800)、地板 4.0；
    ///   每迭代：在陆地上（x 不在两端海滩 50 格内）radius/budget 各 ×0.96；
    ///           radius &lt; 6 或 budget &lt; 20 时停挖（flag4=false，但管壁继续贴）；
    ///           朝向仍在「下潜」阶段则 radius -= 0.01+rand*0.01、budget -= 0.5，
    ///           转入「回撤」阶段后改为 -= 0.02+rand*0.02 与 -= 1.0；
    ///           窗口 [x ± radius*3] × [y ± radius*3]；
    ///           dist &lt; radius*0.5+1 挖空；dist &lt; radius*1.5+1 处贴沙(53)/硬化沙(397)壳；
    ///           dist &lt; radius*1.3+1 且在 j-10 以下灌水；轴线处额外拉一条 5 格宽、100 格高的水柱；
    ///   结束条件 val.Y 越过 (worldSurface*2 + rockLayer)/3 且比 j 深 30 格后，切换成回撤阶段。
    ///
    /// 为什么这样改写：
    ///   1. 不能再用 TileRunnerChunk：它的 -2 只在「水位以上或岩浆线以下」灌液，
    ///      而海洋洞穴整段位于水位与岩浆线之间，会得到一条干隧道；
    ///      原版是显式写 liquid = 255，这里必须自己算。
    ///   2. 也不能照原版用 genRand 顺序流：按 chunk 裁剪遍历会让序列错位。
    ///      所有随机量改成 (band, step) 哈希，同一条洞在任何 chunk 上重放出同一形状。
    ///   3. 每步先比包围盒再逐格：一条洞有 600..1000 步，绝大部分步游走到别的 chunk 去了，
    ///      只对与当前 chunk 相交的步遍历格子，成本与洞长解耦。
    ///   4. 「在陆地上加快收口」的判定从「x 是否落在两端海滩 50 格内」改为
    ///      「该列群系是否不是 Ocean/Beach」——无限世界里海洋是周期性噪声产出，没有固定两端。
    ///
    /// 已知差异：
    ///   - badOceanCaveTiles 的地牢/神庙/蜘蛛洞保护降级为「不可在生成期清除的图格一律跳过」；
    ///   - oceanCaveTreasure 宝箱点未记录（宝箱由 ChestPlacement 系列 Pass 负责）；
    ///   - 原版「轴线水柱」的触发格判定（首个 l &gt; val.Y 且 k == (int)val.X 的格）简化为
    ///     「该步轴线落在本 chunk 时补一条水柱」，只在 chunk 边界处可能少一段水柱。
    /// </summary>
    private static void ApplyLegacy(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        if (width <= 0 || ctx.Geometry.Height <= 0 || ctx.MaxTilesY <= 0)
        {
            return;
        }

        double startDensity = CaveStartsPerOceanBand / (OceanBandLength * OceanCaveDepthSpan);
        double startsPerChunk = startDensity * (width * (double)ctx.Geometry.Height);
        if (startsPerChunk <= 0.0)
        {
            return;
        }

        int bandSpacing = Math.Max(MinBandSpacing, (int)Math.Round(width / startsPerChunk));
        long chunkStartX = ctx.ChunkStartX;
        long chunkEndX = chunkStartX + width;
        long firstBand = ChunkGeometry.FloorDiv(chunkStartX - BandReach, bandSpacing);
        long lastBand = ChunkGeometry.FloorDiv(chunkEndX + BandReach, bandSpacing);

        for (long band = firstBand; band <= lastBand; band++)
        {
            long centerX = band * bandSpacing + ctx.HashRange(band, SaltCenter, 0, bandSpacing);
            BiomeType biome = ctx.BiomeStream.GetBiomeAt(centerX, 0);
            if (biome != BiomeType.Ocean && biome != BiomeType.Beach)
            {
                continue;
            }

            int startY = ctx.TerrainProfile.GetSurfaceYInt(centerX);
            if (startY <= 1 || startY >= ctx.MaxTilesY - 1)
            {
                continue;
            }

            CarveCave(ctx, band, centerX, startY);
        }
    }

    /// <summary>
    /// 一条海洋洞的完整推进。位置、半径、预算全部由 band 与 step 派生，
    /// 因此任何 chunk 独立重放都得到同一条洞，只是写入被裁到自身范围。
    /// </summary>
    private static void CarveCave(ChunkGenContext ctx, long band, long centerX, int startY)
    {
        // 原版按「洞在世界左半还是右半」决定 speedX 的量级与符号，两段不对称；
        // 无限世界没有中心，用哈希挑一侧，保留两段的真实分布。
        bool leftStyle = (ctx.Hash(band, SaltStartDirX) & 1) == 0;
        double speedX = leftStyle
            ? 0.25 + Unit(ctx, band, SaltStartDirX + 1) * 0.25
            : -0.35 - Unit(ctx, band, SaltStartDirX + 2) * 0.5;
        double speedY = 0.4 + Unit(ctx, band, SaltStartDirY) * 0.25;

        double radius = ctx.HashRange(band, SaltRadius, MinRadius, MaxRadius);
        double budget = ctx.HashRange(band, SaltBudget, MinBudget, MaxBudget);

        double posX = centerX;
        double posY = startY;
        bool descending = true;
        bool waterColumnDone = false;

        int turnY = (int)((ctx.WorldSurfaceBase * 2.0 + ctx.RockLayerBase) / 3.0);
        int turnDepth = startY + 30;
        int chunkEndY = ctx.ChunkStartY + ctx.Geometry.Height;

        for (int step = 0; step < MaxIterations; step++)
        {
            if (radius <= RadiusFloor || budget <= 0.0)
            {
                break;
            }

            double decayRand = Unit(ctx, band, SaltDecay + step);

            // 原版先判陆地收口，再判停挖，最后才衰减；顺序影响同一迭代的半径。
            if (!IsOceanBand(ctx, (long)posX))
            {
                radius *= LandShrink;
                budget *= LandShrink;
            }

            bool carveEnabled = radius >= RadiusCarveCutoff && budget >= BudgetCarveCutoff;
            if (descending)
            {
                radius -= 0.01 + decayRand * 0.01;
                budget -= DescendBudgetStep;
            }
            else
            {
                radius -= 0.02 + decayRand * 0.02;
                budget -= AscendBudgetStep;
            }

            long minX = (long)(posX - radius * 3.0);
            long maxX = (long)(posX + radius * 3.0);
            int minY = (int)(posY - radius * 3.0);
            int maxY = (int)(posY + radius * 3.0);

            bool touches = minX < ctx.ChunkStartX + ctx.Geometry.Width && maxX >= ctx.ChunkStartX
                && maxY >= ctx.ChunkStartY && minY < chunkEndY;
            if (touches)
            {
                CarveStep(ctx, axisX: posX, axisY: posY, anchorY: startY,
                    radius: radius, carveEnabled: carveEnabled, speedX: speedX,
                    minX: minX, maxX: maxX, minY: minY, maxY: maxY);
            }

            // 轴线水柱：原版在首个「中心列、洞心以下」的格上补一条 5x100 的水柱。
            if (!waterColumnDone)
            {
                long columnX = (long)posX;
                if (columnX >= ctx.ChunkStartX - ColumnHalfWidth && columnX < ctx.ChunkStartX + ctx.Geometry.Width + ColumnHalfWidth
                    && (int)posY < chunkEndY && (int)posY + ColumnHeight >= ctx.ChunkStartY)
                {
                    FillWaterColumn(ctx, columnX, (int)posY);
                    waterColumnDone = true;
                }
            }

            posX += speedX;
            posY += speedY;

            speedX += Unit(ctx, band, SaltDriftX + step) * 0.1 - 0.05;
            speedY += Unit(ctx, band, SaltDriftY + step) * 0.1 - 0.05;

            if (descending)
            {
                if (posY > turnY && posY > turnDepth)
                {
                    descending = false;
                }

                if (speedY > 1.0) speedY = 1.0;
                else if (speedY < 0.35) speedY = 0.35;
            }
            else
            {
                // 回撤阶段：X 往世界中心方向收（无限世界改用「往本带起始列收」），Y 上限/下限各自夹住。
                if (posX < centerX)
                {
                    if (speedX < 0.5) speedX += 0.02;
                }
                else if (speedX > -0.5)
                {
                    speedX -= 0.02;
                }

                if (carveEnabled && posY < (ctx.WorldSurfaceBase * 4.0 + ctx.RockLayerBase) / 5.0)
                {
                    if (speedY < 0.0) speedY *= 0.97;
                    speedY += 0.02;
                }
                else if (speedY > -0.1)
                {
                    speedY *= 0.99;
                    speedY -= 0.01;
                }

                if (speedY > 1.0) speedY = 1.0;
                else if (speedY < -1.0) speedY = -1.0;
            }

            if (leftStyle)
            {
                if (speedX < 0.1) speedX = 0.1;
                else if (speedX > 1.0) speedX = 1.0;
            }
            else
            {
                if (speedX > -0.1) speedX = -0.1;
                else if (speedX < -1.0) speedX = -1.0;
            }
        }
    }

    /// <summary>
    /// 单步的格子处理：内圈挖空、外圈贴沙壳、再灌水。
    /// </summary>
    private static void CarveStep(
        ChunkGenContext ctx,
        double axisX,
        double axisY,
        int anchorY,
        double radius,
        bool carveEnabled,
        double speedX,
        long minX,
        long maxX,
        int minY,
        int maxY)
    {
        long chunkStartX = ctx.ChunkStartX;
        long chunkEndX = chunkStartX + ctx.Geometry.Width;
        int chunkStartY = ctx.ChunkStartY;
        int chunkEndY = chunkStartY + ctx.Geometry.Height;

        long fromX = Math.Max(minX, chunkStartX);
        long toX = Math.Min(maxX, chunkEndX - 1);
        int fromY = Math.Max(minY, chunkStartY);
        int toY = Math.Min(maxY, chunkEndY - 1);

        double carveRadius = radius * 0.5 + 1.0;
        double shellRadius = radius * 1.5 + 1.0;
        double innerShellRadius = radius * 1.1 + 1.0;
        double waterRadius = radius * 1.3 + 1.0;

        for (long globalX = fromX; globalX <= toX; globalX++)
        {
            for (int globalY = fromY; globalY <= toY; globalY++)
            {
                int localX = (int)(globalX - chunkStartX);
                int localY = globalY - chunkStartY;
                TileSnapshot tile = ctx.Chunk[localX, localY];

                // 原版 badOceanCaveTiles：地牢/神庙/蜘蛛洞等不可清除图格直接跳过。
                if (tile.HasTile && !TileID.Sets.CanBeClearedDuringGeneration[tile.TileType])
                {
                    continue;
                }

                double dx = Math.Abs(globalX - axisX);
                double dy = Math.Abs(globalY - axisY);
                double dist = Math.Sqrt(dx * dx + dy * dy);

                if (carveEnabled && dist < carveRadius)
                {
                    tile.HasTile = false;
                    tile.TileType = 0;
                    tile.FrameX = 0;
                    tile.FrameY = 0;
                }
                else if (dist < shellRadius && tile.TileType != 0)
                {
                    // 上半圈只贴朝向洞外的半边，下半圈整圈贴沙：让洞壁朝陆地一侧更厚。
                    bool upper = globalY < axisY;
                    bool outward = (speedX < 0.0 && globalX < axisX) || (speedX > 0.0 && globalX > axisX);
                    if (upper)
                    {
                        if (outward)
                        {
                            if (dist < innerShellRadius)
                            {
                                tile.TileType = HardenedSandShell;
                                if (tile.LiquidAmount == byte.MaxValue)
                                {
                                    tile.WallType = WallID.None;
                                }
                            }
                            else if (tile.TileType != HardenedSandShell)
                            {
                                tile.TileType = SandShell;
                            }
                        }
                    }
                    else if (outward)
                    {
                        if (tile.LiquidAmount == byte.MaxValue)
                        {
                            tile.WallType = WallID.None;
                        }

                        tile.TileType = SandShell;
                        tile.HasTile = true;
                    }
                }

                if (dist < waterRadius && globalY > anchorY - 10)
                {
                    tile.LiquidAmount = byte.MaxValue;
                    tile.LiquidType = (ushort)LiquidID.Water;
                }

                ctx.Chunk[localX, localY] = tile;
            }
        }
    }

    /// <summary>
    /// 原版轴线水柱：以洞心列为中心，宽 5 格、高 100 格，整段灌满水（不挖格）。
    /// 只写落在本 chunk 内的格。
    /// </summary>
    private static void FillWaterColumn(ChunkGenContext ctx, long centerX, int topY)
    {
        for (long globalX = centerX - ColumnHalfWidth; globalX <= centerX + ColumnHalfWidth; globalX++)
        {
            for (int globalY = topY + 1; globalY <= topY + ColumnHeight; globalY++)
            {
                if (!ctx.IsInChunk(globalX, globalY))
                {
                    continue;
                }

                int localX = ctx.LocalX(globalX);
                int localY = ctx.LocalY(globalY);
                TileSnapshot tile = ctx.Chunk[localX, localY];
                if (tile.HasTile)
                {
                    continue;
                }

                tile.LiquidAmount = byte.MaxValue;
                tile.LiquidType = (ushort)LiquidID.Water;
                ctx.Chunk[localX, localY] = tile;
            }
        }
    }

    /// <summary>该列是否仍属于海洋带（原版判定是「是否落在两端海滩 50 格以外」）。</summary>
    private static bool IsOceanBand(ChunkGenContext ctx, long globalX)
    {
        BiomeType biome = ctx.BiomeStream.GetBiomeAt(globalX, 0);
        return biome == BiomeType.Ocean || biome == BiomeType.Beach;
    }

    /// <summary>[0,1] 的确定性小数，对应原版 genRand.NextDouble()。</summary>
    private static double Unit(ChunkGenContext ctx, long key, int salt)
    {
        return ctx.Hash(key, salt) / (double)int.MaxValue;
    }
}
