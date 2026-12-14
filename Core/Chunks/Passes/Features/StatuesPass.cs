using System;
using System.Collections.Generic;
using Terraria;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 地下雕像。对应原版 "Statues"（WorldGen.cs:12858-12940）。
///
/// 原版参数（12861-12928）：
///   num2 = maxTilesX / 4200.0
///   num3 = (int)(GenVars.statueList.Length * 2 * num2)；大世界 73*2*2 = 292 个
///   x    = genRand.Next(20, maxTilesX - 20)
///   y    = genRand.Next((int)(worldSurface*2 + rockLayer)/3, maxTilesY - 300)   （12891）
///   oceanDepths(x, y) 成立就换点（12896）；沿该列向下找第一个实心块 k，
///   把 k 上一行作为锚点 PlaceTile(x, k-1, type, forced:true, style)，失败重试至 10000 次。
///   样式按 statueList 顺序轮转（12878：num 越界归零）。
///   SetupStatueList（1523-1563）给出 73 项：105/0..43（34 号换成 349/0，43 号换成 105/50），
///   再追加 63..66,68..73,75,51..62,77,78,67,74,37,2。
///
/// 无限世界换算：
///   - 292 个雕像摊在 8400 列上 ⇒ 列距 8400/292 ≈ 29；深度在 ~460 行的带内均匀抽取，
///     所以 chunk 在带内的期望数 = 292×30000/(8400×460) ≈ 2.26，乘带的世界高度占比 0.38
///     后回到 0.87/chunk（= 292/336），与"面积折算"口径一致。
///   - 原版靠 10000 次重试凑满总数；区块版不重试（重试次数不可本地化），所以实际数量受
///     "带内 40 格内能找到 2x3 见方空位"的比例限制，密度参数本身与原版一致。
///   - "避开海洋"在无限世界没有左右边缘，改为排除 Ocean/Beach 群系。
///   - 样式沿用轮转语义：带号沿全局 X 递增，对 73 取模即复现"每种雕像都会出现"的性质；
///     失败的分带也消耗一个下标，与原版 num 的自增位置略有差异。
///
/// 元数据是"资源与物件"而不是"结构"：雕像没有可注册的整体结构，分带重放已经保证跨 chunk 一致。
/// </summary>
public sealed partial class StatuesPass : ChunkGenPass
{
    /// <summary>雕像物件宽度（TileID.Statues 是 2x3 的多格物件）。</summary>
    private const int StatueWidth = 2;

    private const int StatueHeight = 3;

    /// <summary>图格的帧步长，雕像贴图按 18 像素一格切。</summary>
    private const int FrameStep = 18;

    /// <summary>一个样式占 2 格宽，所以同一样式的下一列要偏移 36 像素。</summary>
    private const int StyleStride = StatueWidth * FrameStep;

    /// <summary>
    /// 从抽中的深度向下最多找这么多格才放弃。原版用重试换成功率，区块版用固定搜索深度换
    /// "同一条带在任何 chunk 上判定相同"；再深就会把 2x3 空位顶出 chunk。
    /// </summary>
    private const int GroundSearchDepth = 40;

    /// <summary>原版 y 上界 maxTilesY-300：避开地狱与岩浆带。</summary>
    private const int UnderworldMargin = 300;

    private const int SaltColumn = 8901;
    private const int SaltStartDepth = 8902;

    /// <summary>
    /// 原版雕像样式表（SetupStatueList，1523-1561）：0..43 连续样式，34 号换成蘑菇雕像、
    /// 43 号换成样式 50，之后按原版追加顺序补齐，共 73 项。
    ///
    /// 不复用 GenVars.statueList：那是世界生成期才填充的可变全局，异步区块生成时读它有竞态，
    /// 也无法保证已初始化；这里用等价副本，顺序与原版列表逐项对应。
    ///
    /// 必须声明在 BandSpacing 之前：静态字段按文本顺序初始化，列距要靠它的长度算。
    /// </summary>
    private static readonly (ushort Type, short Style)[] StatueList = BuildStatueList();

    /// <summary>列距 = 大型世界宽度 / 大世界雕像总数（292 个 ⇒ 29 列一个候选）。</summary>
    private static readonly int BandSpacing = ComputeBandSpacing();

    private readonly int _regionalVersion;

    public StatuesPass() : this(0)
    {
    }

    internal StatuesPass(int regionalVersion)
        : base("Statues", 0.9f,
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
        if (surfaceBase <= 0 || rockBase <= surfaceBase || maxTilesY < 400 || ctx.Geometry.Width <= 0)
        {
            return;
        }

        // 原版 12891 的表达式 (int)(worldSurface*2 + rockLayer) / 3：强制转换只作用于和。
        int bandMinY = (int)(surfaceBase * 2.0 + rockBase) / 3;
        int bandMaxY = maxTilesY - UnderworldMargin;
        if (bandMaxY <= bandMinY + StatueHeight)
        {
            return;
        }

        long chunkStartX = ctx.ChunkStartX;
        long chunkEndX = chunkStartX + ctx.Geometry.Width;

        // 雕像宽 2，相邻 chunk 也要重放越界的带，但只有两列都在本 chunk 内时才落子（见下）。
        long firstBand = ChunkGeometry.FloorDiv(chunkStartX - StatueWidth, BandSpacing);
        long lastBand = ChunkGeometry.FloorDiv(chunkEndX + StatueWidth, BandSpacing);

        for (long band = firstBand; band <= lastBand; band++)
        {
            long columnX = band * BandSpacing + ctx.HashRange(band, SaltColumn, 0, BandSpacing);

            // 两列分属不同 chunk 时，任何一侧都读不到另一侧的地形，判定必然不同；
            // 两侧一律跳过比"一侧放半截、另一侧再放一次"更稳定。
            if (!ctx.IsInChunkX(columnX) || !ctx.IsInChunkX(columnX + StatueWidth - 1))
            {
                continue;
            }

            // 原版用 oceanDepths 排除左右海洋；无限世界没有世界边缘，改为排除海洋/沙滩群系。
            BiomeType biome = ctx.BiomeStream.GetBiomeAt(columnX, 0);
            if (biome == BiomeType.Ocean || biome == BiomeType.Beach)
            {
                continue;
            }

            int startY = ctx.HashRange(band, SaltStartDepth, bandMinY, bandMaxY);

            // 起扫行不在本 chunk 的高度范围内时无法判定地面：直接放弃，避免相邻 chunk 各放一个。
            if (!ctx.IsInChunkY(startY))
            {
                continue;
            }

            int floorY = FindFloor(ctx, columnX, startY, bandMaxY);
            if (floorY <= 0)
            {
                continue;
            }

            // 原版 num 逐次自增并按列表长度取模；带号沿全局 X 递增，取模即可复现同一轮转顺序。
            int styleIndex = (int)(band % StatueList.Length);
            if (styleIndex < 0)
            {
                styleIndex += StatueList.Length;
            }

            (ushort type, short style) = StatueList[styleIndex];
            PlaceStatue(ctx, columnX, floorY, type, style);
        }
    }

    private static int ComputeBandSpacing()
    {
        double count = StatueList.Length * 2.0 * (GenDensity.VanillaLargeMaxTilesX / 4200.0);
        if (count <= 0.0)
        {
            return 1;
        }

        return Math.Max(1, (int)Math.Round(GenDensity.VanillaLargeMaxTilesX / count));
    }

    /// <summary>
    /// 从 startY 向下找第一个能承托 2x3 雕像的地面行（返回地面格的全局 Y）。
    ///
    /// 与原版的两点差异：
    ///   1. 原版只要求锚点所在列是实心；这里要求两列都实心，否则雕像一半悬空。
    ///   2. 原版 PlaceTile(forced) 会覆盖已有图格；这里要求 2x3 区域为空，避免雕像嵌进岩体。
    /// </summary>
    private static int FindFloor(ChunkGenContext ctx, long globalX, int startY, int bandMaxY)
    {
        int chunkEndYExclusive = ctx.ChunkStartY + ctx.Geometry.Height;
        int limit = Math.Min(Math.Min(startY + GroundSearchDepth, bandMaxY), chunkEndYExclusive - 1);
        int localX = ctx.LocalX(globalX);

        for (int globalY = startY; globalY <= limit; globalY++)
        {
            int localY = ctx.LocalY(globalY);
            if (localY < 0 || localY >= ctx.Geometry.Height)
            {
                break;
            }

            if (!IsSolid(ctx, localX, localY) || !IsSolid(ctx, localX + 1, localY))
            {
                continue;
            }

            if (HasStatueHeadroom(ctx, localX, localY))
            {
                return globalY;
            }
        }

        return 0;
    }

    /// <summary>2x3 的容纳空间：三行两列都必须是空图格，且整块都在本 chunk 内（否则读不到）。</summary>
    private static bool HasStatueHeadroom(ChunkGenContext ctx, int localX, int floorLocalY)
    {
        int topLocalY = floorLocalY - StatueHeight;
        if (topLocalY < 0)
        {
            // 上方几行落在前一个 chunk，无法判定是否为空，放弃这一处。
            return false;
        }

        for (int dx = 0; dx < StatueWidth; dx++)
        {
            for (int dy = 0; dy < StatueHeight; dy++)
            {
                if (ctx.Chunk[localX + dx, topLocalY + dy].HasTile)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static bool IsSolid(ChunkGenContext ctx, int localX, int localY)
    {
        TileSnapshot tile = ctx.Chunk[localX, localY];
        return tile.HasTile && Main.tileSolid[tile.TileType];
    }

    /// <summary>
    /// 对应原版 PlaceTile(x, y, type, mute, forced, -1, style)：写一个 2x3 物件。
    /// 样式偏移 36 像素、列偏移 18 像素、行偏移 18 像素，因此同一行的三格共用同一个 frameX。
    /// </summary>
    private static void PlaceStatue(ChunkGenContext ctx, long globalX, int floorY, ushort type, short style)
    {
        int localBaseX = ctx.LocalX(globalX);
        int localBaseY = ctx.LocalY(floorY) - StatueHeight;
        short frameX = (short)(style * StyleStride);

        for (int dx = 0; dx < StatueWidth; dx++)
        {
            for (int dy = 0; dy < StatueHeight; dy++)
            {
                TileSnapshot tile = ctx.Chunk[localBaseX + dx, localBaseY + dy];
                tile.HasTile = true;
                tile.TileType = type;
                tile.FrameX = (short)(frameX + dx * FrameStep);
                tile.FrameY = (short)(dy * FrameStep);
                tile.Slope = 0;
                tile.HalfBlock = false;
                tile.Inactive = false;
                tile.LiquidAmount = 0;
                tile.LiquidType = (ushort)LiquidID.Water;
                ctx.Chunk[localBaseX + dx, localBaseY + dy] = tile;
            }
        }
    }

    private static (ushort Type, short Style)[] BuildStatueList()
    {
        var list = new List<(ushort Type, short Style)>(73);
        for (int i = 0; i < 44; i++)
        {
            list.Add((TileID.Statues, (short)i));
        }

        // 原版在这两处替换：蘑菇雕像（349）与雕像样式 50。
        list[34] = (TileID.MushroomStatue, 0);
        list[43] = (TileID.Statues, 50);

        short[] appendedStyles =
        {
            63, 64, 65, 66, 68, 69, 70, 71, 72, 73, 75,
            51, 52, 53, 54, 55, 56, 57, 58, 59, 60, 61, 62,
            77, 78, 67, 74, 37, 2,
        };

        foreach (short style in appendedStyles)
        {
            list.Add((TileID.Statues, style));
        }

        return list.ToArray();
    }
}
