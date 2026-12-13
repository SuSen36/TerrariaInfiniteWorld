using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Shared;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.NoiseTerrain;

/// <summary>
/// 地狱。对应原版 "Underworld"（AddGenPasses 第 21 项，WorldGen.cs:10133-10409）。
///
/// 原版这段全部用 <c>Main.maxTilesY - N</c> 定纵深，没有一处依赖水位派生线，因此这里
/// 也只用 <see cref="ChunkGenContext.MaxTilesY"/> 推导，绝不使用 ctx.LavaLine ——
/// 后者是 waterLine 派生的相对线，和"距世界底部固定 N 行"不是同一个量。
///
/// 本类旧实现（ApplyLegacy，版本 0，从未注册）复现的七段：
///   1. 灰烬线：逐列 ±3 抖动、夹在 maxTilesY-190..maxTilesY-160；线上 20~22 行写灰烬(57)，
///      线以下整列清空，形成地狱空腔；
///   2. 岩浆面：逐列 ±10 抖动、夹在 maxTilesY-120..maxTilesY-60（含原版"低于 -100 直接置 -120"
///      的怪癖，照抄以保持同款湖面轮廓）；面以下的空气灌满岩浆；
///   3. 灰烬柱：1/50 列触发，先沿列向上找第一块实心（窗口 maxTilesY-135..-65），
///      再以 strength 15~19、steps 1000、speedY 1~2 垂直填灰烬；
///   4. 岩浆面装饰：1/13 列触发，以岩浆面为锚撒一根灰烬柱 + 两团斜向灰烬 + 三团挖空灌岩浆；
///   5. 逐列小挖空：每列一团 -2，strength/steps 均 2~6；
///   6. 固定两行 maxTilesY-145/-144 的空气灌岩浆；
///   7. 狱石(58)：面积密度 0.0008。
/// 收尾是灰烬表层结壳：暴露在空气里的灰烬换成灰烬草(633)。
///
/// 为什么这样改写：
///   - 灰烬线/岩浆面在原版是横跨整张图的顺序随机游走。无限世界没有"整张图"，
///     所以按 <see cref="WalkBlockLength"/> 列分段：段首值由段号哈希锚定，段内严格逐列累加。
///     这样每 chunk 的成本是常数、跨 chunk 连续，代价只是每 65536 列可能出现一次
///     不超过各自带宽（30 行 / 60 行）的接缝。
///   - 第 3~5 段在原版是"按列概率触发、落点再随机撒到全图"。无限世界无法全图取点，
///     所以把事件锚在触发列自身：同一列在任何 chunk 重放都得到同一团；再按左右各
///     <see cref="SourceMargin"/> 列重放来源列，补齐团块跨 chunk 的部分。
///   - 狱石是纯面积密度，交给 PatchScatterChunk 的全局 X 分带撒点：
///     0.0008 × 30000 格 = 每 chunk 期望 24 团，与原版同密度且跨 chunk 一致。
///   - 结壳在原版只发生在世界左右 17% 边缘带。无限世界没有边界，因此把"边缘带"
///     周期化（周期取大型世界宽度 8400），保留同样的 34% 覆盖率，避免把整个地狱洞壁刷成草。
///
/// 本类不承载生成逻辑：Apply 只把区域层链推进到 RegionalUnderworldVersion(38)，
/// 实体逻辑在 RegionalTerrain.Underworld.cs 的 GenerateUnderworld。
///
/// 以下四项在本类旧实现（ApplyLegacy，版本 0，从未注册）里是显式跳过的；
/// 区域实现把它们全部并入地狱地形层，位置如下：
///   - drunkWorldGen / remixWorldGen 专属段：醉酒灰烬柱、醉酒双倍挖空、remix 地狱地表重建
///     与 633/634 植被 —— GenerateUnderworld 内按 _settings.Drunk / _settings.Remix 分支；
///   - AddHellHouses()：由 GenerateUnderworld 直接调用，房屋本体为堡砖 75/76 + 墙 13/14；
///     屋内家具由 DecorateHellForts（RegionalTerrain.HellFortDecor.cs）铺设；
///   - 灰烬树 TryGrowingTreeByType(634)：由 GrowAshTree（RegionalTerrain.UnderworldTrees.cs）
///     在地狱地形层内写入；
///   - Liquid.QuickWater(-2)：由 SettleUnderworldLiquid 在地狱地形层内完成沉降与接触反应。
/// </summary>
public sealed class UnderworldPass : BiomePass
{
    /// <summary>地狱整体带宽：灰烬线最浅在地底 160 行，加 22 行结壳，300 行足以覆盖。</summary>
    private const int HellBandHeight = 300;

    /// <summary>灰烬线夹持区间（相对世界底部）：原版 maxTilesY-190 .. maxTilesY-160。</summary>
    private const int AshLineDeepOffset = 190;
    private const int AshLineShallowOffset = 160;

    /// <summary>灰烬线初值取 maxTilesY - rnd(150,190)，随后被夹进上面的区间。</summary>
    private const int AshStartMinOffset = 150;
    private const int AshStartMaxOffset = 190;

    /// <summary>灰烬线上方结壳的基础行数；原版再叠 rand(3)。</summary>
    private const int AshCrustRows = 20;

    /// <summary>岩浆面夹持区间：原版 maxTilesY-120 .. maxTilesY-60。</summary>
    private const int LavaLineDeepOffset = 120;
    private const int LavaLineShallowOffset = 60;

    /// <summary>原版"低于 maxTilesY-100 直接改成 maxTilesY-120"的怪癖偏移，照抄。</summary>
    private const int LavaLineQuirkOffset = 100;

    /// <summary>岩浆面初值取 maxTilesY - rnd(40,70)。</summary>
    private const int LavaStartMinOffset = 40;
    private const int LavaStartMaxOffset = 70;

    /// <summary>岩浆只灌到 maxTilesY-10：原版底部 10 行不灌。</summary>
    private const int LavaBottomSkip = 10;

    /// <summary>固定岩浆海面的起始行（原版 maxTilesY-145 与 -144 两行）。</summary>
    private const int LavaRowTopOffset = 145;

    /// <summary>灰烬柱的实心扫描窗口：maxTilesY-135 .. maxTilesY-65，1/50 列触发。</summary>
    private const int PillarScanTopOffset = 65;
    private const int PillarScanBottomOffset = 135;
    private const int PillarTriggerOneIn = 50;
    private const int PillarStrengthMin = 15;
    private const int PillarStrengthMax = 20;
    private const int PillarSteps = 1000;

    /// <summary>岩浆面装饰的扫描窗口：maxTilesY-140 .. maxTilesY-65，1/13 列触发。</summary>
    private const int SurfaceScanTopOffset = 65;
    private const int SurfaceScanBottomOffset = 140;
    private const int SurfaceTriggerOneIn = 13;
    private const int SurfaceRunnerSteps = 1000;

    /// <summary>灰烬草结壳窗口：原版 [maxTilesY-300, maxTilesY-100)。</summary>
    private const int CrustWindowTopOffset = 300;
    private const int CrustWindowBottomOffset = 100;

    /// <summary>结壳边缘带的周期化参数：周期 = 大型世界宽度，band = 原版 17%，skip = 原版两端各 25 列。</summary>
    private const int AshGrassPeriod = 8400;
    private const int AshGrassBandWidth = 1428;
    private const int AshGrassSkipEdge = 25;

    /// <summary>单团事件的最大水平影响（含漂移），用于来源列重放边距与包围盒剪枝。</summary>
    private const int SourceMargin = 40;

    /// <summary>逐列游走的段长：段首由段号哈希锚定，把 O(|x|) 的全图重放降成常数。</summary>
    private const int WalkBlockLength = 65536;

    private const double ChunkTiles = ChunkGeometry.DefaultWidth * ChunkGeometry.DefaultHeight;
    private const double HellstoneDensityPerTile = 0.0008;

    private const int SaltAshAnchor = 9601;
    private const int SaltAshStep = 9602;
    private const int SaltLavaAnchor = 9603;
    private const int SaltLavaStep = 9604;
    private const int SaltCrustJitter = 9605;

    private const int SaltPillarBase = 9610;
    private const int SaltSurfaceBase = 9616;
    private const int SaltCarveBase = 9632;
    private const int SaltCarveMediumBase = 9640;
    private const int SaltCarveLargeBase = 9648;
    private const int SaltHoleBase = 9656;
    private const int SaltHellstone = 9664;

    private readonly int _regionalVersion;

    public UnderworldPass() : this(false)
    {
    }

    public UnderworldPass(bool regional) : this(regional ? ChunkGenerator.RegionalUnderworldVersion : 0)
    {
    }

    internal UnderworldPass(int regionalVersion)
        : base(regionalVersion == ChunkGenerator.RegionalHellforgeVersion ? "Hellforge" : "Underworld", BiomeType.Underworld, 2.0f,
            category: regionalVersion > 0 ? PassCategory.TerrainShape : PassCategory.BiomeMaterial,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: regionalVersion > 0 ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
    {
        _regionalVersion = regionalVersion;
    }

    public override void Apply(ChunkGenContext ctx)
    {
        ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyStructureBatch(ctx, _regionalVersion);
    }

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        int maxY = ctx.MaxTilesY;
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;
        if (maxY < HellBandHeight + AshLineDeepOffset || width <= 0 || height <= 0)
        {
            return;
        }

        // 地狱只占底部约 300 行：整块 chunk 在地狱之上时直接退出，省掉每 chunk 的固定采样成本。
        int chunkStartY = ctx.ChunkStartY;
        int chunkEndY = chunkStartY + height;
        if (chunkEndY <= maxY - HellBandHeight || chunkStartY >= maxY)
        {
            return;
        }

        long firstSourceX = ctx.ChunkStartX - SourceMargin;
        int sourceCount = width + SourceMargin * 2;

        int[] ashLine = new int[sourceCount];
        int[] lavaLine = new int[sourceCount];
        SampleLines(ctx, firstSourceX, sourceCount, maxY, ashLine, lavaLine);

        CarveAshHollow(ctx, ashLine, maxY);
        FillLavaSea(ctx, lavaLine, maxY);
        PlacePillars(ctx, maxY, firstSourceX, sourceCount);
        DecorateLavaSurface(ctx, lavaLine, maxY, firstSourceX, sourceCount);
        FillFixedLavaRows(ctx, maxY);
        PlaceHellstone(ctx, maxY);
        ApplyAshGrassCrust(ctx, maxY);
    }

    /// <summary>
    /// 采样灰烬线与岩浆面。两个游走都按"段首哈希 + 段内逐列累加"实现，
    /// 因为原版是全图顺序流，chunk 版本必须给出与 x 单点对应的确定值，
    /// 同时又不能为远坐标付出 O(|x|) 的重放成本。
    /// </summary>
    private static void SampleLines(ChunkGenContext ctx, long firstX, int count, int maxY, int[] ashLine, int[] lavaLine)
    {
        // 灰烬线：初值 maxTilesY - rnd(150,190)，每列 ±3，夹在 [-190,-160]。
        SampleWalk(ctx, firstX, count, SaltAshAnchor, SaltAshStep,
            anchorMin: maxY - (AshStartMaxOffset - 1),
            anchorMax: maxY - AshStartMinOffset + 1,
            stepMin: -3, stepMax: 4,
            clampMin: maxY - AshLineDeepOffset,
            clampMax: maxY - AshLineShallowOffset,
            lowQuirkBelow: int.MinValue, lowQuirkTarget: 0,
            output: ashLine);

        // 岩浆面：初值 maxTilesY - rnd(40,70)，每列 ±10，夹在 [-120,-60]。
        SampleWalk(ctx, firstX, count, SaltLavaAnchor, SaltLavaStep,
            anchorMin: maxY - (LavaStartMaxOffset - 1),
            anchorMax: maxY - LavaStartMinOffset + 1,
            stepMin: -10, stepMax: 11,
            clampMin: maxY - LavaLineDeepOffset,
            clampMax: maxY - LavaLineShallowOffset,
            lowQuirkBelow: maxY - LavaLineQuirkOffset,
            lowQuirkTarget: maxY - LavaLineDeepOffset,
            output: lavaLine);
    }

    /// <summary>
    /// 逐列随机游走采样器：段首值由段号哈希给出，段内严格按"先走一步再使用"累加，
    /// 与原版 <c>num += rand(...); clamp; use(num)</c> 的顺序一致。
    /// </summary>
    private static void SampleWalk(
        ChunkGenContext ctx,
        long firstX,
        int count,
        int saltAnchor,
        int saltStep,
        int anchorMin,
        int anchorMax,
        int stepMin,
        int stepMax,
        int clampMin,
        int clampMax,
        int lowQuirkBelow,
        int lowQuirkTarget,
        int[] output)
    {
        long block = long.MinValue;
        long blockStart = 0;
        int blockOffset = 0;
        int value = clampMin;

        for (int i = 0; i < count; i++)
        {
            long globalX = firstX + i;
            long currentBlock = ChunkGeometry.FloorDiv(globalX, WalkBlockLength);
            if (currentBlock != block)
            {
                block = currentBlock;
                blockStart = currentBlock * WalkBlockLength;
                blockOffset = 0;
                value = ClampWalkValue(ctx.HashRange(block, saltAnchor, anchorMin, anchorMax),
                    clampMin, clampMax, lowQuirkBelow, lowQuirkTarget);
            }

            // 段内必须从段首一路走到当前列，因此把进度推进到当前列（含），后缀列只多走一步。
            int target = (int)(globalX - blockStart);
            while (blockOffset <= target)
            {
                int step = ctx.HashRange(blockStart + blockOffset, saltStep, stepMin, stepMax);
                value = ClampWalkValue(value + step, clampMin, clampMax, lowQuirkBelow, lowQuirkTarget);
                blockOffset++;
            }

            output[i] = value;
        }
    }

    /// <summary>复刻原版夹持顺序：先封顶，再处理"低于某值直接跳到另一值"的怪癖，最后兜底。</summary>
    private static int ClampWalkValue(int value, int clampMin, int clampMax, int lowQuirkBelow, int lowQuirkTarget)
    {
        if (value > clampMax)
        {
            value = clampMax;
        }

        if (lowQuirkBelow != int.MinValue && value < lowQuirkBelow)
        {
            return lowQuirkTarget;
        }

        if (value < clampMin)
        {
            value = clampMin;
        }

        return value;
    }

    /// <summary>
    /// 段 1：灰烬线与地狱空腔。线上 20~22 行写灰烬材质，线以下整列清空。
    /// 只改 type 而不激活是原版行为（空气格保留 type 不影响渲染），照抄以便周围 pass 看到同样的类型分布。
    /// </summary>
    private static void CarveAshHollow(ChunkGenContext ctx, int[] ashLine, int maxY)
    {
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;
        int chunkStartY = ctx.ChunkStartY;

        for (int x = 0; x < width; x++)
        {
            long globalX = ctx.GlobalX(x);
            int line = ashLine[x + SourceMargin];
            int top = line - AshCrustRows - ctx.HashRange(globalX, SaltCrustJitter, 0, 3);

            int firstLocalY = Math.Max(0, top - chunkStartY);
            int lastLocalY = Math.Min(height, maxY - chunkStartY);
            for (int localY = firstLocalY; localY < lastLocalY; localY++)
            {
                int globalY = chunkStartY + localY;
                TileSnapshot tile = ctx.Chunk[x, localY];
                if (globalY < line)
                {
                    tile.TileType = TileID.Ash;
                }
                else
                {
                    tile.HasTile = false;
                    tile.TileType = 0;
                    tile.FrameX = 0;
                    tile.FrameY = 0;
                    tile.LiquidAmount = 0;
                    tile.LiquidType = (ushort)LiquidID.Water;
                }

                ctx.Chunk.SetTileWithoutDirty(x, localY, tile);
            }
        }
    }

    /// <summary>
    /// 段 2：岩浆面以下的空气灌满岩浆。只灌空气，因为原版先挖空地狱，
    /// 这里相当于把空腔底部填成岩浆海；实心格保持不动。
    /// </summary>
    private static void FillLavaSea(ChunkGenContext ctx, int[] lavaLine, int maxY)
    {
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;
        int chunkStartY = ctx.ChunkStartY;

        for (int x = 0; x < width; x++)
        {
            int line = lavaLine[x + SourceMargin];
            int firstLocalY = Math.Max(0, line - chunkStartY);
            int lastLocalY = Math.Min(height, (maxY - LavaBottomSkip) - chunkStartY);
            for (int localY = firstLocalY; localY < lastLocalY; localY++)
            {
                TileSnapshot tile = ctx.Chunk[x, localY];
                if (tile.HasTile)
                {
                    continue;
                }

                tile.LiquidAmount = byte.MaxValue;
                tile.LiquidType = (ushort)LiquidID.Lava;
                ctx.Chunk.SetTileWithoutDirty(x, localY, tile);
            }
        }
    }

    /// <summary>
    /// 段 3：灰烬柱。原版 1/50 列触发，但落点 x 是全图随机；无限世界无法全图取点，
    /// 因此把柱锚在触发列自身——同列在任何 chunk 重放都得到同一根柱。
    /// </summary>
    private static void PlacePillars(ChunkGenContext ctx, int maxY, long firstSourceX, int sourceCount)
    {
        for (int i = 0; i < sourceCount; i++)
        {
            long globalX = firstSourceX + i;
            if (ctx.HashRange(globalX, SaltPillarBase, 0, PillarTriggerOneIn) != 0)
            {
                continue;
            }

            int top = FindPillarTop(ctx, globalX, maxY);
            int centerY = top + ctx.HashRange(globalX, SaltPillarBase + 1, 20, 50);
            int strength = ctx.HashRange(globalX, SaltPillarBase + 2, PillarStrengthMin, PillarStrengthMax);
            int speedY = ctx.HashRange(globalX, SaltPillarBase + 3, 1, 3);

            RunRunner(ctx, globalX, centerY, strength, PillarSteps, TileID.Ash,
                ctx.Hash(globalX, SaltPillarBase + 4), addTile: true, speedX: 0.0, speedY: speedY);
        }
    }

    /// <summary>
    /// 段 3 的实心扫描。chunk 外查不到时按"空"处理：这段窗口落在地狱空腔里，
    /// 原版那里本来就几乎全空，按空处理能保证同一列在任何 chunk 得到同一个柱顶。
    /// </summary>
    private static int FindPillarTop(ChunkGenContext ctx, long globalX, int maxY)
    {
        int top = maxY - PillarScanTopOffset;
        int bottom = maxY - PillarScanBottomOffset;
        while (top > bottom)
        {
            if (IsCellActive(ctx, globalX, top))
            {
                break;
            }

            top--;
        }

        return top;
    }

    /// <summary>
    /// 段 4 + 5：岩浆面装饰与逐列小挖空。两者都按列触发，所以按"来源列"重放，
    /// 左右各放宽 SourceMargin 列，保证团块跨 chunk 的部分不被裁掉。
    /// </summary>
    private static void DecorateLavaSurface(ChunkGenContext ctx, int[] lavaLine, int maxY, long firstSourceX, int sourceCount)
    {
        for (int i = 0; i < sourceCount; i++)
        {
            long globalX = firstSourceX + i;
            if (ctx.HashRange(globalX, SaltSurfaceBase, 0, SurfaceTriggerOneIn) == 0)
            {
                int surfaceY = FindLavaSurface(ctx, lavaLine[i], globalX, maxY);
                RunLavaSurfaceRunners(ctx, globalX, surfaceY);
            }

            // 原版每列固定一团 -2 小挖空，落点全图随机。这里锚在列上并加 ±4 列抖动：
            // 既保住每 chunk 200 团的密度，又让每个 chunk 能独立重放。
            int holeY = ctx.HashRange(globalX, SaltHoleBase + 1, maxY - 180, maxY - 10);
            RunRunner(ctx, globalX + ctx.HashRange(globalX, SaltHoleBase, -4, 5), holeY,
                ctx.HashRange(globalX, SaltHoleBase + 2, 2, 7), ctx.HashRange(globalX, SaltHoleBase + 3, 2, 7),
                -2, ctx.Hash(globalX, SaltHoleBase + 4), addTile: false);
        }
    }

    /// <summary>
    /// 段 4 的岩浆面定位。原版从 maxTilesY-65 向上找第一格"无液体且无方块"。
    /// 岩浆面以下的格子是段 2 刚灌的岩浆（y &gt;= lavaLine），所以即使该列在 chunk 外，
    /// 也能靠 lavaLine 得到与原版一致的判定。
    /// </summary>
    private static int FindLavaSurface(ChunkGenContext ctx, int lavaLine, long globalX, int maxY)
    {
        int y = maxY - SurfaceScanTopOffset;
        int floorY = maxY - SurfaceScanBottomOffset;
        while (y > floorY)
        {
            bool occupied = y >= lavaLine;
            if (!occupied && ctx.IsInChunk(globalX, y))
            {
                TileSnapshot tile = ctx.Chunk[ctx.LocalX(globalX), ctx.LocalY(y)];
                occupied = tile.HasTile || tile.LiquidAmount > 0;
            }

            if (!occupied)
            {
                break;
            }

            y--;
        }

        return y;
    }

    /// <summary>段 4 的六团：一根灰烬柱、两团斜向灰烬、三团挖空灌岩浆（顺序与概率照抄原版）。</summary>
    private static void RunLavaSurfaceRunners(ChunkGenContext ctx, long globalX, int surfaceY)
    {
        int seed = ctx.Hash(globalX, SaltSurfaceBase + 1);
        int columnAnchorY = surfaceY - ctx.HashRange(globalX, SaltSurfaceBase + 2, 2, 5);
        int columnStrength = ctx.HashRange(globalX, SaltSurfaceBase + 3, 5, 30);
        int columnSpeed = ctx.HashRange(globalX, SaltSurfaceBase + 4, 1, 3);

        RunRunner(ctx, globalX, columnAnchorY, columnStrength, SurfaceRunnerSteps, TileID.Ash, seed,
            addTile: true, speedX: 0.0, speedY: columnSpeed);

        double scale = ctx.HashRange(globalX, SaltSurfaceBase + 5, 1, 3);
        if (ctx.HashRange(globalX, SaltSurfaceBase + 6, 0, 3) == 0)
        {
            scale *= 0.5;
        }

        if (ctx.HashRange(globalX, SaltSurfaceBase + 7, 0, 2) == 0)
        {
            int strength = (int)(ctx.HashRange(globalX, SaltSurfaceBase + 8, 5, 15) * scale);
            int steps = (int)(ctx.HashRange(globalX, SaltSurfaceBase + 9, 10, 15) * scale);
            int anchorY = surfaceY - ctx.HashRange(globalX, SaltSurfaceBase + 10, 2, 5);
            RunRunner(ctx, globalX, anchorY, strength, steps, TileID.Ash, seed,
                addTile: true, speedX: 1.0, speedY: 0.3);
        }

        if (ctx.HashRange(globalX, SaltSurfaceBase + 11, 0, 2) == 0)
        {
            // 原版在这个分支里重抽 num6，所以这里也用独立盐重新取缩放。
            double leftScale = ctx.HashRange(globalX, SaltSurfaceBase + 12, 1, 3);
            int strength = (int)(ctx.HashRange(globalX, SaltSurfaceBase + 13, 5, 15) * leftScale);
            int steps = (int)(ctx.HashRange(globalX, SaltSurfaceBase + 14, 10, 15) * leftScale);
            int anchorY = surfaceY - ctx.HashRange(globalX, SaltSurfaceBase + 15, 2, 5);
            RunRunner(ctx, globalX, anchorY, strength, steps, TileID.Ash, seed,
                addTile: true, speedX: -1.0, speedY: 0.3);
        }

        CarveAround(ctx, globalX, surfaceY, SaltCarveBase,
            offsetXMin: -10, offsetXMax: 11, offsetYMin: -10, offsetYMax: 11,
            strengthMin: 5, strengthMax: 15, stepsMin: 5, stepsMax: 10);

        if (ctx.HashRange(globalX, SaltCarveMediumBase, 0, 3) == 0)
        {
            CarveAround(ctx, globalX, surfaceY, SaltCarveMediumBase + 1,
                offsetXMin: -10, offsetXMax: 11, offsetYMin: -10, offsetYMax: 11,
                strengthMin: 10, strengthMax: 30, stepsMin: 10, stepsMax: 20);
        }

        if (ctx.HashRange(globalX, SaltCarveLargeBase, 0, 5) == 0)
        {
            CarveAround(ctx, globalX, surfaceY, SaltCarveLargeBase + 1,
                offsetXMin: -15, offsetXMax: 15, offsetYMin: -15, offsetYMax: 10,
                strengthMin: 15, strengthMax: 30, stepsMin: 5, stepsMax: 20);
        }
    }

    /// <summary>
    /// 以锚点为圆心撒一团 -2（挖空并按水位灌液）。原版这几团的圆心、力度、步长、
    /// 初速都是独立随机量，所以每个字段用独立的盐，保持同一列在任何 chunk 的重放一致。
    /// </summary>
    private static void CarveAround(
        ChunkGenContext ctx,
        long globalX,
        int anchorY,
        int saltBase,
        int offsetXMin,
        int offsetXMax,
        int offsetYMin,
        int offsetYMax,
        int strengthMin,
        int strengthMax,
        int stepsMin,
        int stepsMax)
    {
        long centerX = globalX + ctx.HashRange(globalX, saltBase, offsetXMin, offsetXMax);
        int centerY = anchorY + ctx.HashRange(globalX, saltBase + 1, offsetYMin, offsetYMax);
        int strength = ctx.HashRange(globalX, saltBase + 2, strengthMin, strengthMax);
        int steps = ctx.HashRange(globalX, saltBase + 3, stepsMin, stepsMax);
        double speedX = ctx.HashRange(globalX, saltBase + 4, -1, 3);
        double speedY = ctx.HashRange(globalX, saltBase + 5, -1, 3);

        RunRunner(ctx, centerX, centerY, strength, steps, -2, ctx.Hash(globalX, saltBase + 6),
            addTile: false, speedX: speedX, speedY: speedY);
    }

    /// <summary>段 6：原版在 maxTilesY-145/-144 两行给空气灌满岩浆，作为地狱最低海面基准。</summary>
    private static void FillFixedLavaRows(ChunkGenContext ctx, int maxY)
    {
        int width = ctx.Geometry.Width;
        for (int row = 0; row < 2; row++)
        {
            int globalY = maxY - LavaRowTopOffset + row;
            if (!ctx.IsInChunkY(globalY))
            {
                continue;
            }

            int localY = ctx.LocalY(globalY);
            for (int x = 0; x < width; x++)
            {
                TileSnapshot tile = ctx.Chunk[x, localY];
                if (tile.HasTile)
                {
                    continue;
                }

                tile.LiquidAmount = byte.MaxValue;
                tile.LiquidType = (ushort)LiquidID.Lava;
                ctx.Chunk.SetTileWithoutDirty(x, localY, tile);
            }
        }
    }

    /// <summary>
    /// 段 7：狱石。原版数量 = 世界面积 × 0.0008，是纯面积密度，因此交给全局 X 分带撒点：
    /// 0.0008 × 30000 格 = 每 chunk 期望 24 团，天然跨 chunk 一致。
    /// </summary>
    private static void PlaceHellstone(ChunkGenContext ctx, int maxY)
    {
        PatchScatterChunk.Run(ctx, SaltHellstone, HellstoneDensityPerTile * ChunkTiles, searchRadius: 12,
            minY: maxY - 140, maxY: maxY,
            minStrength: 2, maxStrength: 7,
            minSteps: 3, maxSteps: 7,
            type: TileID.Hellstone);
    }

    /// <summary>
    /// 灰烬表层结壳：暴露在空气里的灰烬换成灰烬草(633)。原版只在世界左右 17% 边缘带做，
    /// 无限世界把边缘带周期化以保住同样的覆盖率；邻居在 chunk 外时按"实心"处理，
    /// 宁可少刷一格，也不在 chunk 边界伪造整条草带。
    /// </summary>
    private static void ApplyAshGrassCrust(ChunkGenContext ctx, int maxY)
    {
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;
        int chunkStartY = ctx.ChunkStartY;

        int firstLocalY = Math.Max(0, (maxY - CrustWindowTopOffset) - chunkStartY);
        int lastLocalY = Math.Min(height, (maxY - CrustWindowBottomOffset) - chunkStartY);
        for (int x = 0; x < width; x++)
        {
            long globalX = ctx.GlobalX(x);
            if (!IsInAshGrassBand(globalX))
            {
                continue;
            }

            for (int localY = firstLocalY; localY < lastLocalY; localY++)
            {
                TileSnapshot tile = ctx.Chunk[x, localY];
                if (!tile.HasTile || tile.TileType != TileID.Ash)
                {
                    continue;
                }

                int globalY = chunkStartY + localY;
                if (!HasAirNeighbor(ctx, globalX, globalY))
                {
                    continue;
                }

                tile.TileType = TileID.AshGrass;
                ctx.Chunk.SetTileWithoutDirty(x, localY, tile);
            }
        }
    }

    /// <summary>原版边缘带判定（x &lt; 0.17W 或 x &gt; 0.83W）的周期化版本。</summary>
    private static bool IsInAshGrassBand(long globalX)
    {
        int offset = ChunkGeometry.FloorMod(globalX, AshGrassPeriod);
        bool leftBand = offset >= AshGrassSkipEdge && offset < AshGrassBandWidth;
        bool rightBand = offset > AshGrassPeriod - AshGrassBandWidth
            && offset < AshGrassPeriod - AshGrassSkipEdge;
        return leftBand || rightBand;
    }

    /// <summary>原版结壳条件：八邻域里只要有一个不是实心，就说明这格暴露在空气里。</summary>
    private static bool HasAirNeighbor(ChunkGenContext ctx, long globalX, int globalY)
    {
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0)
                {
                    continue;
                }

                if (!IsNeighborActive(ctx, globalX + dx, globalY + dy))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>chunk 外的邻居查不到；按实心处理，避免在 chunk 边界伪造结壳。</summary>
    private static bool IsNeighborActive(ChunkGenContext ctx, long globalX, int globalY)
    {
        if (!ctx.IsInChunk(globalX, globalY))
        {
            return true;
        }

        return ctx.Chunk[ctx.LocalX(globalX), ctx.LocalY(globalY)].HasTile;
    }

    /// <summary>chunk 外的格子查不到；扫描窗口在地狱空腔里，按"空"处理与原版一致。</summary>
    private static bool IsCellActive(ChunkGenContext ctx, long globalX, int globalY)
    {
        if (!ctx.IsInChunk(globalX, globalY))
        {
            return false;
        }

        return ctx.Chunk[ctx.LocalX(globalX), ctx.LocalY(globalY)].HasTile;
    }

    /// <summary>
    /// 调 TileRunnerChunk 前的包围盒剪枝：完全落在本 chunk 外的团不可能写入任何格。
    /// 来源列向外放宽 SourceMargin 后重放的团大多属于这种情况，剪掉它们才能把成本压回常数。
    /// </summary>
    private static void RunRunner(
        ChunkGenContext ctx,
        long centerX,
        int centerY,
        int strength,
        int steps,
        int type,
        int seed,
        bool addTile,
        double speedX = 0.0,
        double speedY = 0.0)
    {
        if (strength <= 0 || steps <= 0)
        {
            return;
        }

        bool fixedDirection = speedX != 0.0 || speedY != 0.0;
        double driftX = fixedDirection ? Math.Abs(speedX) * steps : steps;
        double driftY = fixedDirection ? Math.Abs(speedY) * steps : steps;
        int reachX = (int)Math.Ceiling(strength * 0.5 + driftX) + 2;
        int reachY = (int)Math.Ceiling(strength * 0.5 + driftY) + 2;

        long chunkEndX = ctx.ChunkStartX + ctx.Geometry.Width;
        if (centerX + reachX < ctx.ChunkStartX || centerX - reachX >= chunkEndX)
        {
            return;
        }

        int chunkEndY = ctx.ChunkStartY + ctx.Geometry.Height;
        if ((long)centerY + reachY < ctx.ChunkStartY || (long)centerY - reachY >= chunkEndY)
        {
            return;
        }

        TileRunnerChunk.Run(ctx, centerX, centerY, strength, steps, type, seed, addTile,
            overRide: true, speedX: speedX, speedY: speedY);
    }
}
