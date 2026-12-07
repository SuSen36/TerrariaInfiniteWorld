using Terraria;
using Terraria.ID;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>沿地表上方的下落材料查找下方支撑，按 ResetToType 填平空隙。</summary>
public sealed class GravitatingSandPass : ChunkGenPass
{
    /// <summary>原版横移扫描的上下留白（m 从 10 起，到 maxTilesY - 10 止）。</summary>
    private const int SweepMargin = 10;

    /// <summary>「锚点在 chunk 之下」的哨兵值，用 int.MaxValue 而不是 -1，避免和真实 Y 混淆。</summary>
    private const int UnknownAnchorY = int.MaxValue;

    private readonly bool _regional;

    public GravitatingSandPass() : this(false)
    {
    }

    public GravitatingSandPass(bool regional)
        : base("Gravitating Sand", 1.0f,
            // 原版这一项是 #29：所有挖洞 pass 之后、Shimmer(#31) 与结构之前。
            // TerrainShape 阶段早于 CaveAndCarving，那时还没有坑可掉，所以挂在挖洞之后的阶段。
            category: regional ? PassCategory.TerrainShape : PassCategory.StructureAndMacro,
            readScope: regional ? PassReadScope.GlobalLogicalWorld : PassReadScope.TargetChunkOnly,
            writeScope: regional ? PassWriteScope.TargetChunkOnly : PassWriteScope.ClippedFromSourceEvents,
            randomMode: PassRandomMode.CoordinateSeeded)
    {
        _regional = regional;
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (_regional) ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyBatch(ctx, ChunkGenerator.RegionalGravitatingSandVersion);
        else ApplyLegacy(ctx);
    }

    /// <summary>
    /// 沙的重力结算，承接原版两段逐格逻辑：
    ///   1. 「两格竖沙向邻列横移」——WorldGen.cs:11365-11401。原版挂在 "Gems" pass 尾部，
    ///      GemsPass 已注明该段要写邻列、无法在 chunk 内局部化，故交给本 pass 承接；
    ///   2. 「Gravitating Sand」下坠填柱——WorldGen.cs:11403-11429（AddGenerationPass 第 29 项）。
    ///
    /// 为什么逐格而不是撒团器：两段都是「以列为单位、结果由下方最近实心块唯一决定」的状态机，
    /// 沙柱落点与团块形状无关，PatchScatterChunk / TileRunnerChunk 表达不了这种依赖。
    ///
    /// 跨 chunk 裁剪口径（原版在同一张整图上横扫全列，chunk 版只看得见本 chunk）：
    ///   - 横移段要读邻列（l±1）：邻列在 chunk 外时既不读也不写，整次移动裁掉，避免沙凭空消失；
    ///   - 横移落点列在邻列上，若洞底在 chunk 之下则落点不可知，同样整次裁掉；
    ///   - 下坠段只写同列，写入恒在本 chunk 内；锚点（下方最近实心块）在 chunk 之下时，
    ///     原版填充区间 [num2, num) 必然一路盖过 chunk 底，按 chunk 底裁剪与原版等价；
    ///   - 唯一不可等价处：沙源块在上方 chunk、锚点在本 chunk。chunk 顶之上不可见，
    ///     这种跨界沙柱会缺顶上一段。原版要求沙源 y &lt; worldSurface，跨界只可能发生在地表线附近的 chunk 顶行。
    /// </summary>
    private static void ApplyLegacy(ChunkGenContext ctx)
    {
        // 顺序同原版：先横移拉平（原 Gems 段），再竖向下坠（Gravitating Sand 段）。
        LevelSandColumns(ctx);
        CollapseFloatingSand(ctx);
    }

    /// <summary>
    /// 原版横移段的双向扫描。k=0 从左往右、k=1 从右往左各扫一遍，
    /// 第二遍读得到第一遍写下的结果，因此两遍不能合并成一个方向。
    /// </summary>
    private static void LevelSandColumns(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        for (int sweep = 0; sweep < 2; sweep++)
        {
            int step = sweep == 0 ? 1 : -1;
            int start = sweep == 0 ? 0 : width - 1;
            for (int localX = start; localX >= 0 && localX < width; localX += step)
            {
                LevelOneColumn(ctx, localX, step);
            }
        }
    }

    /// <summary>
    /// 对单列执行原版 11376-11400 的横移：本列出现上下相邻两格沙、且邻列同高度两格都是空气时，
    /// 把上面那格沙搬到邻列洞底，本列留出空位。
    /// </summary>
    private static void LevelOneColumn(ChunkGenContext ctx, int localX, int step)
    {
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;
        int neighbourX = localX + step;

        // 邻列在 chunk 外：源格能清、落点写不出去，半次移动会丢掉一格沙，所以整次裁掉。
        if (neighbourX < 0 || neighbourX >= width)
        {
            return;
        }

        int topLimit = SweepMargin;
        int bottomLimit = ctx.MaxTilesY - SweepMargin;

        for (int localY = 0; localY + 1 < height; localY++)
        {
            int globalY = ctx.ChunkStartY + localY;
            if (globalY < topLimit || globalY >= bottomLimit)
            {
                continue;
            }

            TileSnapshot upper = ctx.Chunk[localX, localY];
            TileSnapshot lower = ctx.Chunk[localX, localY + 1];
            if (!upper.HasTile || !lower.HasTile)
            {
                continue;
            }

            // 原版判定是 tileSand[上格] && tileSand[下格]，落沙类型取上格。
            if (!Main.tileSand[upper.TileType] || !Main.tileSand[lower.TileType])
            {
                continue;
            }

            // 邻列同高度的两格必须都是空气，沙才有横向的去处。
            if (ctx.Chunk[neighbourX, localY].HasTile || ctx.Chunk[neighbourX, localY + 1].HasTile)
            {
                continue;
            }

            // 原版从邻列 m+1 一路往下走到第一个实心块，落点就是它上面那一格（代码里的 n--）。
            int holeLocalY = localY + 1;
            while (holeLocalY < height && !ctx.Chunk[neighbourX, holeLocalY].HasTile)
            {
                holeLocalY++;
            }

            if (holeLocalY >= height)
            {
                // 洞底在 chunk 之下：落点不可知，宁可不动，也不要清掉源格却放不下沙。
                continue;
            }

            int destinationLocalY = holeLocalY - 1;

            // 原版顺序：先把源格置空，再在邻列洞底放同类型沙。
            TileSnapshot emptied = upper;
            emptied.HasTile = false;
            ctx.Chunk[localX, localY] = emptied;
            PlaceSand(ctx, neighbourX, destinationLocalY, upper.TileType);
        }
    }

    /// <summary>
    /// 原版 Gravitating Sand 本体：自下而上扫每一列，记住下方最近实心块（num），
    /// 遇到「地表线以上 + 类型会下坠 + 与下方实心块不贴邻」的实心块时，
    /// 把它到下方实心块之间的空格全部填成同类型（等于让浮沙塌到地面）。
    /// </summary>
    private static void CollapseFloatingSand(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;
        int chunkTopY = ctx.ChunkStartY;

        // 原版判据 num2 < (int)Main.worldSurface：沙源必须在地表线以上，用世界级地表基底近似。
        int surfaceLimit = (int)ctx.WorldSurfaceBase;
        if (surfaceLimit <= 0)
        {
            return;
        }

        for (int localX = 0; localX < width; localX++)
        {
            // 原版 flag/num：flag 表示下方已经见过实心块，num 是它的 y。
            // chunk 版从底行起扫，底行之下必然还有实心块（世界底部），所以锚点预置为「在 chunk 之下」，
            // 这样第一个遇到的沙源也能像原版一样触发填充，只是填到 chunk 底为止。
            int anchorY = UnknownAnchorY;

            for (int localY = height - 1; localY >= 0; localY--)
            {
                int globalY = chunkTopY + localY;

                // 原版循环条件是 num2 > 0，世界最顶行不参与判定。
                if (globalY <= 0)
                {
                    continue;
                }

                TileSnapshot tile = ctx.Chunk[localX, localY];
                if (!IsSolidOrSloped(tile))
                {
                    continue;
                }

                bool anchorKnown = anchorY != UnknownAnchorY;

                // 原版条件：已有下方实心块、本格在地表线以上、且不与下方实心块紧贴（num2 != num - 1），
                // 再加上本格类型属于 Falling。
                if (globalY < surfaceLimit
                    && (!anchorKnown || globalY != anchorY - 1)
                    && TileID.Sets.Falling[tile.TileType])
                {
                    // 原版填 [num2, num)：源格自身 + 中间全部空格，到锚点上方一格为止。
                    // 锚点未知时原版的 num 在 chunk 之下，填充必然盖过 chunk 底，故裁到 height。
                    int fillEndExclusive = anchorKnown ? anchorY - chunkTopY : height;
                    for (int y = localY; y < fillEndExclusive; y++)
                    {
                        PlaceSand(ctx, localX, y, tile.TileType);
                    }
                }

                anchorY = globalY;
            }
        }
    }

    /// <summary>
    /// 原版 Tile.ResetToType / active(true) + type 的等价物：造一格干净的沙。
    /// 墙不动 —— 沙落进洞里不该抹掉前面 pass 打好的背景墙；
    /// 液体不动 —— 液体体积留给后续 SettleLiquids / RemoveWaterFromSand 结算，提前清会改变水量。
    /// </summary>
    private static void PlaceSand(ChunkGenContext ctx, int localX, int localY, ushort type)
    {
        TileSnapshot tile = ctx.Chunk[localX, localY];
        tile.HasTile = true;
        tile.TileType = type;
        tile.FrameX = 0;
        tile.FrameY = 0;
        tile.Slope = 0;
        tile.HalfBlock = false;
        tile.Inactive = false;
        ctx.Chunk[localX, localY] = tile;
    }

    /// <summary>
    /// 原版 WorldGen.SolidOrSlopedTile(tile)：active && tileSolid && !tileSolidTop && !inActive。
    /// 平台（tileSolidTop）和虚化方块不算实心，所以沙会穿过平台继续掉，与原版一致。
    /// </summary>
    private static bool IsSolidOrSloped(TileSnapshot tile)
    {
        if (!tile.HasTile || tile.Inactive)
        {
            return false;
        }

        ushort type = tile.TileType;
        return Main.tileSolid[type] && !Main.tileSolidTop[type];
    }
}
