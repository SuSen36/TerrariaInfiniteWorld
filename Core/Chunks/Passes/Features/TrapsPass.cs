using System;
using Terraria;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 机关陷阱。对应原版 "Traps"（WorldGen.cs:14395-14516），核心在 placeTrap（5711-6275）。
///
/// 原版参数（14405-14450）：
///   num = maxTilesX * 0.05；大世界 8400 ⇒ 420 组
///   每组最多 1150 次尝试：x ∈ [200, maxTilesX-200]，y ∈ [worldSurface, maxTilesY-210)，
///   oceanDepths 命中就换点，候选格必须 wall == 0，然后 placeTrap(x, y)。
///
/// placeTrap 的公共流程（5715-5836）与本 pass 逐条对齐：
///   沿该列向下找第一个实心块 k，取 k 上方一格 num = k-1（陷阱挂在地面上）；
///   墙 87 拒绝；num 处有岩浆时只允许 type 3；k-1..k-3 与左右各一格必须全空；
///   坑里有 10/48/21/467 之类既有物件就拒绝。类型选择（5763-5787）：
///   5%（rand(20)==0）→ 2；否则若 num &gt; lavaLine+30 且 rand(6)!=0 → 3；否则 rand(2) → 0/1。
///   落地形态：
///     type 0/1（巨石坑）：PlaceTile(x, num, 135, style 7) 放压力板，再在 num 上方 6~10 行的
///       空腔里摆 2x2 的 130（巨石），用红电线连到压力板（6075-6119）；
///     type 2（暗器）：压力板 135（style rand(2,4)）压在 num，向下 4~6 行挖出一个 5x5 实心
///       盒子中心，把中心换成 141（frameY = 18*rand(2)），红电线走 L 形连接（6123-6186）；
///     type 3（间歇泉）：要求 (x,x+1, num+1) 都实心，num 处只有岩浆或没有液体，
///       在 (x..x+1, num) 放 2x1 的 443（frameX = 18*l + 36*rand(2)），不接电线（6188-6236）。
///
/// 区块版简化（都是"无限世界没有的东西"）：
///   - 数量折算成列距 8400/420 = 20；深度在带内哈希抽取，chunk 内期望数自动等于
///     420×chunkArea/bandArea，世界平均回到 420/336（面积密度口径）。
///   - 原版靠 1150 次重试换成功率；区块版每带一次机会，判定不过就没有这组陷阱。
///   - trapDiag / 巨石计数在区块版用**本 chunk 内计数**代替：一块 chunk 里最多
///     <see cref="MaxBouldersPerChunk"/> 个巨石坑，避免同一块图里堆满巨石。
///   - type 1 在 block 里还有一大段"天花板陷阱/226/664/665 校验"，这里按巨石坑处理
///     （差异只影响贴图朝向与极端种子下的额外判定）。
///   - 挖空一律用"清 tile、保留墙与液体"的写法：陷阱是嵌在洞穴里的，不需要再动墙。
/// </summary>
public sealed partial class TrapsPass : StructurePass
{
    /// <summary>原版 14405：maxTilesX * 0.05，大世界 420 组。</summary>
    private const int TrapCount = 420;

    /// <summary>原版 y 上界 maxTilesY-210。</summary>
    private const int BottomMargin = 210;

    /// <summary>135 = 压力板（原版 6064/6157 PlaceTile(..., 135, ..., style)）。</summary>
    private const ushort PressurePlateTile = 135;

    /// <summary>130 = 巨石（原版 6065-6088 的 2x2 摆法）。</summary>
    private const ushort BoulderTile = 130;

    /// <summary>141 = 暗器（原版 6152，frameY = 18*rand(2)）。</summary>
    private const ushort TrapTile = 141;

    /// <summary>443 = 间歇泉（原版 6229，2x1）。</summary>
    private const ushort GeyserTile = 443;

    /// <summary>压力板样式：巨石坑 7，暗器坑 2..3（原版 6064/6157 的 style 实参）。</summary>
    private const int PlateStyleBoulder = 7;
    private const int PlateStyleTrapMin = 2;
    private const int PlateStyleTrapMax = 4;

    /// <summary>暗器坑向下挖的步数范围（原版 6125：rand(4,7)）。</summary>
    private const int TrapDropMin = 4;
    private const int TrapDropMax = 7;

    /// <summary>暗器坑要求周围 5x5 实心（原版 6138-6147 的 ±2 盒）。</summary>
    private const int TrapBoxRadius = 2;

    /// <summary>巨石坑向上找空腔的行数范围（原版 6036：5 &lt; 落差 &lt; 40）。</summary>
    private const int BoulderSearchMin = 5;
    private const int BoulderSearchMax = 40;

    /// <summary>一块 chunk 里最多允许几个巨石坑：替代原版的世界级 trapDiag 计数。</summary>
    private const int MaxBouldersPerChunk = 2;

    /// <summary>原版 5748/13687 都拒绝的墙 87。</summary>
    private const ushort ExcludedWall = 87;

    private const int SaltColumn = 11301;
    private const int SaltDepth = 11302;
    private const int SaltType = 11303;
    private const int SaltVariant = 11304;
    private const int SaltDrop = 11305;
    private const int SaltPlateStyle = 11306;

    private static readonly int BandSpacing = Spacing(TrapCount);

    private readonly int _regionalVersion;

    public TrapsPass() : this(0)
    {
    }

    internal TrapsPass(int regionalVersion)
        : base("Traps", StructureType.Custom, 15, 1.0f,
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
        region.ProjectStructures(ctx, version);
    }

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        int maxTilesY = ctx.MaxTilesY;
        int minY = (int)ctx.WorldSurfaceBase;
        int maxY = maxTilesY - BottomMargin;
        if (maxY <= minY || ctx.Geometry.Width <= 0)
        {
            return;
        }

        long chunkStartX = ctx.ChunkStartX;
        long chunkEndX = chunkStartX + ctx.Geometry.Width;
        long firstBand = ChunkGeometry.FloorDiv(chunkStartX - BandSpacing, BandSpacing);
        long lastBand = ChunkGeometry.FloorDiv(chunkEndX + BandSpacing, BandSpacing);

        int bouldersInChunk = 0;

        for (long band = firstBand; band <= lastBand; band++)
        {
            long globalX = band * BandSpacing + ctx.HashRange(band, SaltColumn, 0, BandSpacing);

            // 巨石坑/暗器坑都会向左下再占 1~2 格，因此要求右邻列也在本 chunk。
            if (!ctx.IsInChunkX(globalX) || !ctx.IsInChunkX(globalX + 2))
            {
                continue;
            }

            int startY = ctx.HashRange(band, SaltDepth, minY, maxY);
            if (!ctx.IsInChunkY(startY))
            {
                continue;
            }

            int localX = ctx.LocalX(globalX);
            int anchor = FindAnchor(ctx, localX, ctx.LocalY(startY));
            if (anchor == int.MinValue || anchor <= TrapBoxRadius)
            {
                continue;
            }

            TileSnapshot anchorTile = ctx.Chunk[localX, anchor];
            if (anchorTile.WallType == ExcludedWall)
            {
                continue;
            }

            int type = PickType(ctx, band, ctx.GlobalY(anchor));

            // 原版 5792-5799：num 处有岩浆时只允许 type 3。
            bool lavaAtAnchor = anchorTile.LiquidAmount > 0 && anchorTile.LiquidType == LiquidID.Lava;
            if (lavaAtAnchor && type != 3)
            {
                continue;
            }

            // 原版 5800-5836：陷阱要挂在 num 上，所以 num 及其上方两行、左右各一格都得空。
            if (!HasTrapHeadroom(ctx, localX, anchor))
            {
                continue;
            }

            bool placed;
            switch (type)
            {
                case 3:
                    placed = TryPlaceGeyser(ctx, localX, anchor, band);
                    break;
                case 2:
                    placed = TryPlaceDartTrap(ctx, localX, anchor, band);
                    break;
                default:
                    if (bouldersInChunk >= MaxBouldersPerChunk)
                    {
                        placed = false;
                    }
                    else
                    {
                        placed = TryPlaceBoulderTrap(ctx, localX, anchor, band);
                        if (placed)
                        {
                            bouldersInChunk++;
                        }
                    }

                    break;
            }

            if (!placed)
            {
                continue;
            }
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
    /// 原版 5726-5742：沿列向下找第一个实心块 k，返回 k-1（陷阱的落脚行）。
    /// 扫出本 chunk 就放弃，保证相邻 chunk 对同一条带结论相同。
    /// </summary>
    private static int FindAnchor(ChunkGenContext ctx, int localX, int startLocalY)
    {
        int bottom = ctx.Geometry.Height - 1;
        for (int localY = Math.Max(1, startLocalY); localY <= bottom; localY++)
        {
            TileSnapshot tile = ctx.Chunk[localX, localY];
            if (tile.HasTile && Main.tileSolid[tile.TileType])
            {
                return localY - 1;
            }
        }

        return int.MinValue;
    }

    /// <summary>原版 5763-5787 的类型选择：5% 暗器、深部 5/6 间歇泉、其余巨石坑。</summary>
    private static int PickType(ChunkGenContext ctx, long band, int anchorGlobalY)
    {
        if (ctx.HashRange(band, SaltType, 0, 20) == 0)
        {
            return 2;
        }

        if (anchorGlobalY > ctx.LavaLine + 30 && ctx.HashRange(band, SaltType + 1, 0, 6) != 0)
        {
            return 3;
        }

        return ctx.HashRange(band, SaltType + 2, 0, 2);
    }

    /// <summary>对应原版 5800-5836 的九格空位判定：陷阱本体所在的三行两列必须是空的。</summary>
    private static bool HasTrapHeadroom(ChunkGenContext ctx, int localX, int anchor)
    {
        for (int dx = -1; dx <= 1; dx++)
        {
            int x = localX + dx;
            if (x < 0 || x >= ctx.Geometry.Width)
            {
                return false;
            }

            for (int dy = 0; dy <= TrapBoxRadius; dy++)
            {
                int y = anchor - dy;
                if (y < 0)
                {
                    return false;
                }

                if (ctx.Chunk[x, y].HasTile)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>type 3：间歇泉占 (x..x+1, anchor)，要求脚下两列都实心（原版 6215-6222）。</summary>
    private static bool TryPlaceGeyser(ChunkGenContext ctx, int localX, int anchor, long band)
    {
        if (localX + 2 > ctx.Geometry.Width)
        {
            return false;
        }

        for (int dx = 0; dx < 2; dx++)
        {
            TileSnapshot below = ctx.Chunk[localX + dx, anchor + 1];
            if (!below.HasTile || !Main.tileSolid[below.TileType])
            {
                return false;
            }

            if (ctx.Chunk[localX + dx, anchor].HasTile)
            {
                return false;
            }
        }

        int variant = ctx.HashRange(band, SaltVariant, 0, 2);
        for (int dx = 0; dx < 2; dx++)
        {
            TileSnapshot tile = ctx.Chunk[localX + dx, anchor];
            tile.HasTile = true;
            tile.TileType = GeyserTile;
            tile.FrameX = (short)(18 * dx + 36 * variant);
            tile.FrameY = 0;
            tile.Slope = 0;
            tile.HalfBlock = false;
            tile.LiquidAmount = 0;
            tile.LiquidType = (ushort)LiquidID.Water;
            ctx.Chunk[localX + dx, anchor] = tile;
        }

        return true;
    }

    /// <summary>
    /// type 2：压力板 + 下方 5x5 实心盒子里挖一个暗器。对应原版 6123-6186。
    /// </summary>
    private static bool TryPlaceDartTrap(ChunkGenContext ctx, int localX, int anchor, long band)
    {
        int drop = ctx.HashRange(band, SaltDrop, TrapDropMin, TrapDropMax);
        int trapX = localX + ctx.HashRange(band, SaltDrop + 1, -1, 2);
        int trapY = anchor + drop;

        if (trapX - TrapBoxRadius < 0 || trapX + TrapBoxRadius >= ctx.Geometry.Width)
        {
            return false;
        }

        if (trapY + TrapBoxRadius >= ctx.Geometry.Height)
        {
            return false;
        }

        // 原版 6129-6137：从 num 向下每一行都要实心，否则没有"墙"可埋。
        for (int y = anchor + 1; y <= trapY; y++)
        {
            TileSnapshot tile = ctx.Chunk[trapX, y];
            if (!tile.HasTile || !Main.tileSolid[tile.TileType])
            {
                return false;
            }
        }

        // 原版 6138-6147：暗器周围 5x5 全实心，保证掏空一格不会破出洞穴。
        for (int x = trapX - TrapBoxRadius; x <= trapX + TrapBoxRadius; x++)
        {
            for (int y = trapY - TrapBoxRadius; y <= trapY + TrapBoxRadius; y++)
            {
                TileSnapshot tile = ctx.Chunk[x, y];
                if (!tile.HasTile || !Main.tileSolid[tile.TileType])
                {
                    return false;
                }
            }
        }

        int plateStyle = ctx.HashRange(band, SaltPlateStyle, PlateStyleTrapMin, PlateStyleTrapMax);
        PlacePressurePlate(ctx, localX, anchor, plateStyle);

        // 原版 6148-6156：掏空中心一格放 141，frameY 决定朝向。
        TileSnapshot trap = ctx.Chunk[trapX, trapY];
        trap.HasTile = true;
        trap.TileType = TrapTile;
        trap.FrameX = 0;
        trap.FrameY = (short)(18 * ctx.HashRange(band, SaltVariant, 0, 2));
        trap.Slope = 0;
        trap.HalfBlock = false;
        ctx.Chunk[trapX, trapY] = trap;

        DrawWirePath(ctx, localX, anchor, trapX, trapY);
        return true;
    }

    /// <summary>
    /// type 0/1：压力板 + 上方空腔里的 2x2 巨石。对应原版 5871-6119。
    /// 原版还要在坑底摆尖刺、横向找 5..50 格的开口，这里只保留"巨石 + 电线"骨架，
    /// 因为尖刺只是伤害数值差异，不影响地形形态。
    /// </summary>
    private static bool TryPlaceBoulderTrap(ChunkGenContext ctx, int localX, int anchor, long band)
    {
        int searchTop = anchor - BoulderSearchMax;
        int searchBottom = anchor - BoulderSearchMin;
        if (searchTop < 0)
        {
            searchTop = 0;
        }

        for (int y = searchBottom; y >= searchTop; y--)
        {
            if (!HasFreeBoulderSpace(ctx, localX, y))
            {
                continue;
            }

            for (int dx = 0; dx < 2; dx++)
            {
                for (int dy = 0; dy < 2; dy++)
                {
                    TileSnapshot tile = ctx.Chunk[localX + dx, y + dy];
                    tile.HasTile = true;
                    tile.TileType = BoulderTile;
                    tile.FrameX = (short)(18 * dx);
                    tile.FrameY = (short)(18 * dy);
                    tile.Slope = 0;
                    tile.HalfBlock = false;
                    ctx.Chunk[localX + dx, y + dy] = tile;
                }
            }

            PlacePressurePlate(ctx, localX, anchor, PlateStyleBoulder);
            DrawWirePath(ctx, localX, anchor, localX, y + 1);
            return true;
        }

        return false;
    }

    /// <summary>2x2 全空：巨石要能整块嵌进去，否则会覆盖既有结构。</summary>
    private static bool HasFreeBoulderSpace(ChunkGenContext ctx, int localX, int localY)
    {
        if (localX + 2 > ctx.Geometry.Width || localY < 0 || localY + 2 > ctx.Geometry.Height)
        {
            return false;
        }

        for (int dx = 0; dx < 2; dx++)
        {
            for (int dy = 0; dy < 2; dy++)
            {
                if (ctx.Chunk[localX + dx, localY + dy].HasTile)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>压力板是 1x1 的 135 号图格，放在陷阱落脚行上（原版 6064/6157）。</summary>
    private static void PlacePressurePlate(ChunkGenContext ctx, int localX, int localY, int style)
    {
        TileSnapshot plate = ctx.Chunk[localX, localY];
        plate.HasTile = true;
        plate.TileType = PressurePlateTile;
        plate.FrameX = 0;
        plate.FrameY = (short)(18 * style);
        plate.Slope = 0;
        plate.HalfBlock = false;
        ctx.Chunk[localX, localY] = plate;
    }

    /// <summary>
    /// 原版用 tile.wire(true) 画 L 形红电线（6075-6119 / 6158-6184）：先走 X 再走 Y。
    /// 只写红线（WireRed），因为原版这里用的就是默认红电线。
    /// </summary>
    private static void DrawWirePath(ChunkGenContext ctx, int fromX, int fromY, int toX, int toY)
    {
        int x = fromX;
        int y = fromY;
        int guard = 0;
        int guardLimit = Math.Abs(toX - fromX) + Math.Abs(toY - fromY) + 4;

        while ((x != toX || y != toY) && guard++ < guardLimit)
        {
            SetWire(ctx, x, y);
            if (x != toX)
            {
                x += x < toX ? 1 : -1;
            }
            else if (y != toY)
            {
                y += y < toY ? 1 : -1;
            }

            SetWire(ctx, x, y);
        }

        SetWire(ctx, toX, toY);
    }

    private static void SetWire(ChunkGenContext ctx, int localX, int localY)
    {
        if (localX < 0 || localX >= ctx.Geometry.Width || localY < 0 || localY >= ctx.Geometry.Height)
        {
            return;
        }

        TileSnapshot tile = ctx.Chunk[localX, localY];
        tile.WireRed = true;
        ctx.Chunk[localX, localY] = tile;
    }
}
