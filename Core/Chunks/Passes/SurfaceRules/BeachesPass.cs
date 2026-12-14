using System;
using System.Collections.Generic;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>从两侧岸线复演海床并记录贝壳起点。</summary>
public sealed partial class BeachesPass : ChunkGenPass
{
    /// <summary>
    /// 沙滩/海洋列的地表被 TerrainPass 夹在 MaxTilesY 的这个比例以内。
    /// 找不到岸线时用它当水位的上界，避免水位落到地表以下几百格、把整个上地壳挖穿。
    /// </summary>
    private const double BeachShelfFraction = 0.23;

    /// <summary>原版 `num6 * 0.75 - 3`：水只占海盆深度的 3/4，剩下的留给沙帽。</summary>
    private const double WaterDepthRatio = 0.75;

    private const int SandCapMin = 15;
    private const int SandCapMax = 20;

    /// <summary>depth 查表在离岸 200 格后封顶（约 92 格）+ 抖动 3 + 沙帽 20，取 130 作为 chunk 垂直早退阈值。</summary>
    private const int MaxOceanDepth = 130;

    /// <summary>原版 genRand.Next(1, 5)：水面比岸线地表再低 1..4 格。</summary>
    private const int SeaLevelDropMin = 1;
    private const int SeaLevelDropMax = 5;

    /// <summary>海床抖动的低频采样宽度：太细会抖成锯齿，太粗又像一块平板。</summary>
    private const int DepthJitterStride = 12;
    private const double DepthJitterAmplitude = 3.0;

    /// <summary>原版 TuneOceanDepth 的累加速率分段（离岸格数上界 → 每格平均增量；随机量 10..20 取均值 15）。</summary>
    private static readonly int[] DepthTierEnd = { 3, 6, 9, 15, 50, 75, 100, 125, 150, 175, 200 };
    private static readonly double[] DepthTierRate = { 3.0, 2.25, 1.5, 1.05, 0.75, 0.6, 0.45, 0.3, 0.15, 0.075, 0.015 };

    private const int SaltSandCap = 7501;
    private const int SaltDepthJitter = 7502;
    private const int SaltSeaLevelDrop = 7503;

    private readonly bool _regional;

    public BeachesPass() : this(false)
    {
    }

    public BeachesPass(bool regional)
        : base("Beaches", 1.0f,
            category: regional ? PassCategory.TerrainShape : PassCategory.LiquidAndPhysics,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: regional ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
    {
        _regional = regional;
    }

    public override void Apply(ChunkGenContext ctx)
    {
        RegionalTerrain region = ctx.Region;
        const int version = ChunkGenerator.RegionalBeachesVersion;
        BatchField layer;
        lock (region.GenerationLock)
        {
            layer = region.GenerationInput(ctx, version);
            if (!layer.Published)
            {
                GenerateBeaches(layer, ctx);
                layer.Publish();
            }
        }
        layer.Project(ctx);
    }

    /// <summary>
    /// 海洋与沙滩。对应原版 "Beaches"（AddGenPasses 第 27 项，WorldGen.cs:11176-11321）。
    ///
    /// 原版结构（左右两端各跑一次）：
    ///   1. 从沙滩端点列往下找第一格实心，得到海面行 j（写进 GenVars.shellStartY*）；
    ///   2. 朝世界边界走（左端 i 递减 / 右端 i 递增），每列累加一次 TuneOceanDepth，
    ///      得到该列的海盆深度 num6（佛罗里达风格换一套更浅的系数）；
    ///   3. 该列 k &lt; j + num6*0.75 - 3 全部清空，k &gt; j 的行灌满水（liquid = 255），
    ///      k == j 这一行写 127（半格水，代表水面）；
    ///   4. k ∈ [j + num6*0.75 - 3, j + num6 + num8] 且 k &gt; j 变成 Sand(53)，num8 = 15..20，即海床沙壳；
    ///   5. 整个区间（含海面以上）的墙都清 0——海洋上方是开阔天空，而不是被自家地表封死的洞。
    ///
    /// 无限世界适配：
    ///   - 原版"两端"在这里变成"每段 Ocean 带"，判定改用
    ///     <see cref="ChunkGenContext.BiomeStream"/> 的 <see cref="BiomeType.Ocean"/> / <see cref="BiomeType.Beach"/>；
    ///   - 原版第 1 步（岸边往下找第一格实心）换成在 TerrainProfile 上取岸线列的地表。
    ///     TerrainProfile 对任意 globalX 都是纯函数，因此同一片海在任何 chunk 里都得到同一个水位；
    ///     若按本 chunk 自己的 SurfaceYInt 现算，两个 chunk 会各得一个水位，接缝处立起一道水墙；
    ///   - num6 的逐列累加换成"到本段 Ocean 带边缘的距离"查表：原版 depth 本来就随离岸距离单调累加，
    ///     写成算子后任一 chunk 对同一列都能独立重放，海床两侧自然收敛到同一个最大深度；
    ///   - 逐列处理，不用撒团器：海盆是连续体，团状撒点会在水面上留下孤岛和断层。
    ///
    /// 与原版的差异（未移植分支）：
    ///   - 佛罗里达风格（原版 1/4 概率把海盆压浅）没有对应物：它是"整段世界"一次掷骰的结果，
    ///     无限世界里没有等价的世界边界，这里固定走普通海盆系数；
    ///   - 世界边缘 30 格内 depth 每列 +1 的特例（原版 num7 &gt; 30 判断）不移植：那是世界边界的收敛项，
    ///     无限世界没有边界；
    ///   - GenVars.shellStartX/Y、oceanWaterStart*、oceanWaterForcedJungleLength 这些"世界两端"标记量不写；
    ///     依赖它们的 pass（Shell Piles 等）需要自己按群系重新定位起点；
    ///   - 原版把 GenVars 里的 j 再随机下移 1..4 格，这里同样下移，但用段起点哈希而不是 genRand，
    ///     保证同一片海处处一致。
    /// </summary>
    private static void ApplyLegacy(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;
        if (width <= 0 || height <= 0 || ctx.MaxTilesY <= 0)
        {
            return;
        }

        // 水位按"海洋段起点"缓存：Apply 内一次算好，后续列直接命中；
        // 跨 chunk 的一致靠"水位只依赖段边界 + TerrainProfile"来复现，不依赖生成顺序。
        var seaLevelByBand = new Dictionary<long, int>();

        for (int x = 0; x < width; x++)
        {
            long globalX = ctx.GlobalX(x);

            // depthFromSurface = 0：这一段是地表水体，只需要"这一列在地表属于哪个群系"。
            BiomeType biome = ctx.BiomeStream.GetBiomeAt(globalX, 0);
            if (biome != BiomeType.Ocean && biome != BiomeType.Beach)
            {
                continue;
            }

            BiomeSegment region = ctx.BiomeStream.GetSegment(globalX);
            int seaLevel = ResolveSeaLevel(ctx, region, seaLevelByBand);
            if (seaLevel <= 0 || seaLevel >= ctx.MaxTilesY)
            {
                continue;
            }

            // 海盆最深处也在 seaLevel + MaxOceanDepth 以内，整块都在其下方的 chunk 没有可写位置。
            if (ctx.ChunkStartY > seaLevel + MaxOceanDepth)
            {
                continue;
            }

            if (biome == BiomeType.Ocean)
            {
                CarveOceanColumn(ctx, x, globalX, region, seaLevel);
            }
            else
            {
                FloodBeachColumn(ctx, x, seaLevel);
            }
        }
    }

    /// <summary>
    /// 该列所属水体的海面行。
    /// 原版的 j 是"岸边那一列往下第一格实心"，本质就是岸线地表；这里照此在 TerrainProfile 上取，
    /// 于是同一片海在所有 chunk 里拿到同一个数，接缝处不会出现两道水位。
    /// </summary>
    private static int ResolveSeaLevel(ChunkGenContext ctx, BiomeSegment region, Dictionary<long, int> cache)
    {
        if (!TryFindOceanBand(ctx, region, out BiomeSegment ocean))
        {
            // 不挨海洋的沙滩/孤立海洋段（BiomeStream 正常不会产出）：退回世界级近似，
            // 保证退路也是全局同一个数，而不是每列现算一个。
            return ResolveWorldFallbackSeaLevel(ctx);
        }

        if (cache.TryGetValue(ocean.StartX, out int cached))
        {
            return cached;
        }

        int seaLevel = SampleShoreWaterLine(ctx, ocean);
        cache[ocean.StartX] = seaLevel;
        return seaLevel;
    }

    /// <summary>
    /// 找到该列所属（或紧邻）的 Ocean 带。
    /// BiomeStream 强制"Ocean 两侧紧邻 Beach"，所以沙滩只查两侧邻居就够；
    /// 更远的回溯没必要——不挨海洋的沙滩本来就不该有水面。
    /// </summary>
    private static bool TryFindOceanBand(ChunkGenContext ctx, BiomeSegment region, out BiomeSegment ocean)
    {
        if (region.Type == BiomeType.Ocean)
        {
            ocean = region;
            return true;
        }

        if (region.StartX > long.MinValue + 1)
        {
            BiomeSegment left = ctx.BiomeStream.GetSegment(region.StartX - 1);
            if (left.Type == BiomeType.Ocean)
            {
                ocean = left;
                return true;
            }
        }

        BiomeSegment right = ctx.BiomeStream.GetSegment(region.StartX + Math.Max(1, region.Width));
        if (right.Type == BiomeType.Ocean)
        {
            ocean = right;
            return true;
        }

        ocean = default;
        return false;
    }

    /// <summary>
    /// 岸线水位。
    /// 同一片海两侧岸高不同时取更低的一侧（更大的 Y）：水先在那侧与岸齐平，
    /// 取更高的一侧会把另一侧整片沙滩淹进水里，两片区之间也会对不齐。
    /// </summary>
    private static int SampleShoreWaterLine(ChunkGenContext ctx, BiomeSegment ocean)
    {
        if (ctx.TerrainProfile == null)
        {
            return ResolveWorldFallbackSeaLevel(ctx);
        }

        long leftShore = ocean.StartX;
        long rightShore = ocean.StartX + Math.Max(1, ocean.Width) - 1;

        int leftY = ctx.TerrainProfile.GetSurfaceYInt(leftShore);
        int rightY = ctx.TerrainProfile.GetSurfaceYInt(rightShore);
        int shoreY = Math.Max(leftY, rightY);

        int shelfY = (int)(ctx.MaxTilesY * BeachShelfFraction);
        if (shoreY <= 0 || shoreY > shelfY)
        {
            // 岸线列算出了异常值（群系参数缺失、地表被修正器推走）时退回台地上限，
            // 宁可水位整体偏高一点，也不要一个负数或钻到地下几百格的水面。
            shoreY = shelfY;
        }

        return shoreY + ctx.HashRange(ocean.StartX, SaltSeaLevelDrop, SeaLevelDropMin, SeaLevelDropMax);
    }

    /// <summary>
    /// 世界级兜底水位：原版 oceanLevel = (worldSurface + rockLayer) / 2 + 40。
    /// 这个量是按"地表之下还有半个世界"的世界尺度拟的，在本项目里会落到沙滩台地以下约 250 格
    /// （1200 高的世界：约 520 vs 台地上限 276），直接拿来当水面会把整个上地壳挖穿，
    /// 所以只在拿不到岸线时使用，并且夹到台地上限。
    /// </summary>
    private static int ResolveWorldFallbackSeaLevel(ChunkGenContext ctx)
    {
        int oceanLevel = (int)((ctx.WorldSurfaceBase + ctx.RockLayerBase) / 2.0 + 40.0);
        int shelfY = (int)(ctx.MaxTilesY * BeachShelfFraction);
        return Math.Min(oceanLevel, shelfY);
    }

    /// <summary>
    /// 海洋列：清掉海面以上的地形、挖出海盆灌水、给海床铺沙。
    /// 一次自地表向下的扫描写完三段——分段写要各自算一遍区间边界，三段接缝最容易错位。
    /// </summary>
    private static void CarveOceanColumn(ChunkGenContext ctx, int localX, long globalX, BiomeSegment ocean, int seaLevel)
    {
        double depth = SampleOceanDepth(ctx, ocean, globalX);
        int waterBottomY = seaLevel + (int)(depth * WaterDepthRatio) - 3;
        int sandBottomY = seaLevel + (int)depth + ctx.HashRange(globalX, SaltSandCap, SandCapMin, SandCapMax);

        int chunkTopY = ctx.ChunkStartY;
        int chunkBottomY = chunkTopY + ctx.Geometry.Height - 1;
        int fromY = Math.Max(chunkTopY, 0);
        int toY = Math.Min(chunkBottomY, sandBottomY);

        for (int globalY = fromY; globalY <= toY; globalY++)
        {
            int localY = globalY - chunkTopY;
            TileSnapshot tile = ctx.Chunk[localX, localY];

            // 原版对整个区间无条件 wall = 0：海面以上是开阔海天，留墙会在水下挂着一层"空中墙"。
            tile.WallType = 0;
            tile.WallColor = 0;

            if (globalY > seaLevel)
            {
                if (globalY > waterBottomY)
                {
                    // 海床沙壳。原版只在水面以下的 k &gt; j 才铺沙，所以这一支必须嵌在 globalY &gt; seaLevel 之内：
                    // 海盆很浅时 waterBottomY 会高于水面，否则沙会长到天上去。
                    tile.HasTile = true;
                    tile.TileType = TileID.Sand;
                    tile.FrameX = 0;
                    tile.FrameY = 0;
                    tile.Slope = 0;
                    tile.HalfBlock = false;
                    tile.LiquidAmount = 0;
                    tile.LiquidType = (ushort)LiquidID.Water;
                }
                else
                {
                    tile.HasTile = false;
                    tile.TileType = 0;
                    tile.FrameX = 0;
                    tile.FrameY = 0;
                    tile.Slope = 0;
                    tile.HalfBlock = false;
                    tile.LiquidAmount = byte.MaxValue;
                    tile.LiquidType = (ushort)LiquidID.Water;
                }
            }
            else
            {
                // 海面以上必须朝天：否则海盆会被自己上方的地形封成封闭水袋，液体结算时炸开。
                tile.HasTile = false;
                tile.TileType = 0;
                tile.FrameX = 0;
                tile.FrameY = 0;
                tile.Slope = 0;
                tile.HalfBlock = false;
                tile.LiquidAmount = 0;
                tile.LiquidType = (ushort)LiquidID.Water;

                if (globalY == seaLevel)
                {
                    // 原版水面行写 127 而不是 255：半格水让水面不是一个硬边方块，
                    // 也给后面的液体结算一个"这里开始有水"的起点。
                    tile.LiquidAmount = 127;
                    tile.LiquidType = (ushort)LiquidID.Water;
                }
            }

            ctx.Chunk.SetTileWithoutDirty(localX, localY, tile);
        }
    }

    /// <summary>
    /// 沙滩列：不挖海盆，只把水面以下的空腔灌满水。
    /// 原版靠液体结算把海水推上沙滩；这里直接在生成期补上，免得海面与沙滩之间留下一道由"没结算"造成的空气缝。
    /// 碰到第一格实心就停：再往下要么是岸坡内部，要么是洞穴，不属于这段水面的职责。
    /// </summary>
    private static void FloodBeachColumn(ChunkGenContext ctx, int localX, int seaLevel)
    {
        int chunkTopY = ctx.ChunkStartY;
        int chunkBottomY = chunkTopY + ctx.Geometry.Height - 1;
        int fromY = Math.Max(chunkTopY, seaLevel + 1);

        for (int globalY = fromY; globalY <= chunkBottomY; globalY++)
        {
            int localY = globalY - chunkTopY;
            TileSnapshot tile = ctx.Chunk[localX, localY];

            if (tile.HasTile)
            {
                return;
            }

            if (tile.LiquidAmount == byte.MaxValue)
            {
                continue;
            }

            tile.LiquidAmount = byte.MaxValue;
            tile.LiquidType = (ushort)LiquidID.Water;
            ctx.Chunk.SetTileWithoutDirty(localX, localY, tile);
        }
    }

    /// <summary>
    /// 该列的海盆深度。
    /// 原版是从岸线一格一格累加 TuneOceanDepth，等价于"离岸越远越深"，
    /// 所以这里换成到本段 Ocean 带边缘的距离查表，再叠一层低频抖动避免海床是一块平板。
    /// 距离取自群系段边界（O(1)），不靠逐格探测：探测版会和 GetBiomeAt 的二维扰动打架，
    /// 在海岸线上算出忽大忽小的距离，反而把岸线切出阶梯。
    /// </summary>
    private static double SampleOceanDepth(ChunkGenContext ctx, BiomeSegment ocean, long globalX)
    {
        long leftEdge = ocean.StartX;
        long rightEdge = ocean.StartX + Math.Max(1, ocean.Width) - 1;
        int distanceFromShore = (int)Math.Min(globalX - leftEdge, rightEdge - globalX);
        if (distanceFromShore < 0)
        {
            distanceFromShore = 0;
        }

        double depth = DepthRamp(distanceFromShore);

        // 抖动用 globalX 的低频哈希：同一列在任何 chunk 里都得到同一个值，接缝不会错位。
        depth += ctx.HashNoise(ChunkGeometry.FloorDiv(globalX, DepthJitterStride), SaltDepthJitter) * DepthJitterAmplitude;

        return Math.Max(0.0, depth);
    }

    /// <summary>
    /// 把原版 TuneOceanDepth 的分段累加展开成"距离 → 深度"的积分：
    /// 每段深度增量是常数速率，累加结果就是一张分段线性表，前 20 格长得快、之后逐段变缓。
    /// </summary>
    private static double DepthRamp(int distanceFromShore)
    {
        double depth = 0.0;
        int cursor = 0;

        for (int i = 0; i < DepthTierEnd.Length && distanceFromShore > cursor; i++)
        {
            int tierEnd = DepthTierEnd[i];
            int span = Math.Min(distanceFromShore, tierEnd) - cursor;
            if (span > 0)
            {
                depth += span * DepthTierRate[i];
            }

            cursor = tierEnd;
        }

        return depth;
    }
}
