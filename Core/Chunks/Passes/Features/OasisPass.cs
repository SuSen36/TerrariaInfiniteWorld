using System;
using Terraria;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 沙漠绿洲。对应原版 "Oasis"（AddGenPasses，WorldGen.cs:12312-12335），
/// 几何在 WorldGen.PlaceOasis（WorldGen.cs:7657-7891）。
///
/// 原版数量 = maxTilesX / 2100 + genRand.Next(2)，即每 2100 列一个；每个绿洲最多试 maxTilesX*2 次落点：
///   1. 落点 y ∈ [100, worldSurface)，向下走到第一格实心：深度必须浅于 worldSurface-10，且必须是 53 Sand；
///   2. 与已有绿洲距离 &lt; 350 的落点作废（GenVars.oasisPosition 去重）；
///   3. 遮挡检测：扫描 X±(半宽+50) × [i-20, i+24]：
///       实心格 —— 沙岩砖(151)/硬化沙(397) 落在内椭圆内 → 作废；任何非沙实心 → 作废；
///       空格   —— 有液体或有墙且落在内椭圆内 → 作废；
///   4. 若 X±半宽 处 i+5 行还是空的，就把 i 往下压最多 20 格，让池沿落到实地上；
///   5. 地形改造（先大后小两层）：
///       大层 [X±3*halfWidth] × [i-80, i+60)：椭圆内挖空并灌水（i+1 行写 127 半格，更深处写 255）；
///         内侧斜坡带只清掉沙；外侧斜坡带把空格铺回沙，已有实心块保持原样；
///       小层 [X±2*halfWidth] × [i, i+40]：在椭圆外、无墙的空格里，向左右各找最近一块
///         "自身是实心、脚下一行也是实心、本格无墙"的支撑点，把两点之间的空隙铺沙，
///         跨度 &gt; 5 时按 1/5 概率抬高一格（genRand.Next(5,10) 长的一段双行沙唇）。
///
/// 无限世界适配：
///   - 原版数量按整图宽度折算，这里变成"每 2100 列一团"的带：带的中心格所在 chunk 独占生成，
///     落点 X 在该 chunk 的内缩区间里按带号哈希散开——同一个带在任何 chunk 上只得到同一个 X，
///     因此既不重复也不依赖生成顺序；
///   - 原版用 genRand.Next 抽落点并向下探地表；这里直接用 TerrainPass 已经算好的
///     SurfaceYInt（该列精确地表边界，chunk 内可用），省掉跨 chunk 的下探；
///   - 内缩 CenterMargin 保证水体与池沿不跨 chunk（水体半宽 ≈ 24 格，半宽最大 61）；
///     更外侧的原版沙基（±2*halfWidth）与整平带（±3*halfWidth）在 chunk 边界被裁掉，
///     跨 chunk 读地形的代价就体现在这里；
///   - 遮挡检测与支撑点扫描只在本 chunk 可见范围内进行：范围外的格子读不到，按"不遮挡/无支撑"处理；
///   - GenVars.oasisPosition / oasisWidth 的登记不移植：原版用它做 350 格去重与后续水草生成，
///     无限世界没有全局注册表，去重改用 2100 列的带间距天然保证；
///   - 落点深度判据 worldSurface-10 与原版一致；原版向下的那 20 格微调用 i+5 行的可见性近似，
///     行不可见时保持 TerrainPass 给的地表。
/// </summary>
public sealed class OasisPass : ChunkGenPass
{
    /// <summary>原版 maxTilesX/2100：每 2100 列一个绿洲。</summary>
    private const int BandSpacing = 2100;

    /// <summary>GenVars.oasisHeight。</summary>
    private const int OasisHeight = 20;

    /// <summary>原版半宽 num2 = genRand.Next(45, 61)。</summary>
    private const int HalfWidthMin = 45;
    private const int HalfWidthMax = 61;

    /// <summary>落点距 chunk 两侧的最小内缩，保证水体与池沿不跨 chunk。</summary>
    private const int CenterMargin = 40;

    /// <summary>原版 `i &gt; worldSurface - 10 → return false`：太靠近地表边界的落点作废。</summary>
    private const int MinDepthFromSurface = 10;

    /// <summary>原版遮挡检测的纵向余量：上 20 格、下 oasisHeight + 4。</summary>
    private const int ScanUpMargin = OasisHeight;
    private const int ScanDownMargin = 4;

    /// <summary>原版把 i 往下压时的上限步数与每次跨的行数。</summary>
    private const int SettleMaxSteps = 20;
    private const int SettleStepY = 5;

    /// <summary>原版支撑点搜索跨度 num17 = 50。</summary>
    private const int SupportSearchWidth = 50;

    /// <summary>原版 `num25 - num24 > 5` 时才可能抬高沙唇。</summary>
    private const int LiftMinSpan = 5;

    private const int SaltXJitter = 14801;
    private const int SaltHalfWidth = 14802;
    private const int SaltEllipseJitter = 14803;
    private const int SaltLift = 14804;

    private readonly int? _regionalVersion;

    public OasisPass() : this(null)
    {
    }

    public OasisPass(int? regionalVersion)
        : base("Oasis", 0.5f,
            category: PassCategory.SurfaceDecoration,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: regionalVersion.HasValue ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
    {
        _regionalVersion = regionalVersion;
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (_regionalVersion is int version) ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyBatch(ctx, version);
        else ApplyLegacy(ctx);
    }

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;
        int worldSurface = (int)ctx.WorldSurfaceBase;
        if (width <= 2 * CenterMargin || height <= 0 || worldSurface <= MinDepthFromSurface)
        {
            return;
        }

        long chunkStartX = ctx.ChunkStartX;
        long chunkEndX = chunkStartX + width;

        long firstBand = ChunkGeometry.FloorDiv(chunkStartX, BandSpacing);
        long lastBand = ChunkGeometry.FloorDiv(chunkEndX - 1, BandSpacing);

        for (long band = firstBand; band <= lastBand; band++)
        {
            // 带中心所在 chunk 独占这一团：别的 chunk 算出同一个 X，但 IsInChunkX 不成立。
            long bandCenterX = band * BandSpacing + BandSpacing / 2;
            if (!ctx.IsInChunkX(bandCenterX))
            {
                continue;
            }

            int interiorWidth = width - 2 * CenterMargin;
            long oasisX = chunkStartX + CenterMargin + ctx.HashRange(band, SaltXJitter, 0, interiorWidth);

            int localX = ctx.LocalX(oasisX);
            int surfaceY = ctx.SurfaceYInt[localX];
            if (surfaceY <= 0 || surfaceY > worldSurface - MinDepthFromSurface)
            {
                continue;
            }

            if (!ctx.IsInChunkY(surfaceY))
            {
                // 地表行落在本 chunk 之外：看不到落点图格，这一团不在本 chunk 里出。
                continue;
            }

            TileSnapshot anchor = ctx.Chunk[localX, ctx.LocalY(surfaceY)];
            if (!anchor.HasTile || anchor.TileType != TileID.Sand)
            {
                // 原版：第一格实心必须是沙，否则这一抽作废。
                continue;
            }

            int halfWidth = ctx.HashRange(band, SaltHalfWidth, HalfWidthMin, HalfWidthMax);
            if (!HasClearSurroundings(ctx, oasisX, surfaceY, halfWidth))
            {
                continue;
            }

            int settledY = SettleSurfaceY(ctx, oasisX, surfaceY, halfWidth);
            CarveBasin(ctx, oasisX, settledY, halfWidth);
            SealBasinRim(ctx, oasisX, settledY, halfWidth);
        }
    }

    /// <summary>
    /// 原版第 3 步的遮挡检测：内椭圆里的沙岩砖/硬化沙、任何非沙实心、内椭圆里的液体或墙都会作废。
    /// 越出 chunk 的格读不到，按"不遮挡"处理。
    /// </summary>
    private static bool HasClearSurroundings(ChunkGenContext ctx, long oasisX, int centerY, int halfWidth)
    {
        int innerHalfWidth = halfWidth / 2;
        int scanHalfWidth = halfWidth + SupportSearchWidth;

        for (long x = oasisX - scanHalfWidth; x <= oasisX + scanHalfWidth; x++)
        {
            for (int y = centerY - ScanUpMargin; y <= centerY + OasisHeight + ScanDownMargin; y++)
            {
                if (!TryGetTile(ctx, x, y, out TileSnapshot tile))
                {
                    continue;
                }

                bool insideInnerEllipse = Math.Abs(x - oasisX) < halfWidth
                    && Math.Abs(y - centerY) < innerHalfWidth;

                if (tile.HasTile)
                {
                    if (!IsSolid(tile.TileType))
                    {
                        continue;
                    }

                    if (insideInnerEllipse
                        && (tile.TileType == TileID.SandstoneBrick || tile.TileType == TileID.HardenedSand))
                    {
                        return false;
                    }

                    if (tile.TileType != TileID.Sand)
                    {
                        return false;
                    }
                }
                else if ((tile.LiquidAmount > 0 || tile.WallType > 0) && insideInnerEllipse)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    /// 原版第 4 步：X±halfWidth 处 i+5 行还是空的就把 i 往下压，直到池沿落在实地上（最多 20 步）。
    /// 这两列落在 chunk 外时读不到，保持地表原值。
    /// </summary>
    private static int SettleSurfaceY(ChunkGenContext ctx, long oasisX, int surfaceY, int halfWidth)
    {
        int currentY = surfaceY;

        for (int step = 0; step < SettleMaxSteps; step++)
        {
            int probeY = currentY + SettleStepY;
            bool leftEmpty = !TryGetTile(ctx, oasisX - halfWidth, probeY, out TileSnapshot left)
                || (!left.HasTile && left.WallType == 0);
            bool rightEmpty = !TryGetTile(ctx, oasisX + halfWidth, probeY, out TileSnapshot right)
                || (!right.HasTile && right.WallType == 0);

            if (!leftEmpty && !rightEmpty)
            {
                break;
            }

            currentY++;
        }

        return currentY;
    }

    /// <summary>
    /// 原版第 5 步的大层：椭圆内挖空灌水，椭圆外两条斜坡带分别"清沙"和"铺沙"。
    /// 每个格子的椭圆抖动由 (全局 X, 全局 Y) 哈希得到，所以同一格在任何 chunk 上判定一致。
    /// </summary>
    private static void CarveBasin(ChunkGenContext ctx, long oasisX, int centerY, int halfWidth)
    {
        int pondRadius = halfWidth / 2;
        long leftX = oasisX - halfWidth * 3;
        long rightX = oasisX + halfWidth * 3;
        int topY = centerY - OasisHeight * 4;
        int bottomY = centerY + OasisHeight * 3;

        for (long x = leftX; x < rightX; x++)
        {
            double weightedX = Math.Abs(x - oasisX) * 0.7;

            for (int y = topY; y < bottomY; y++)
            {
                double weightedY = Math.Abs(y - centerY) * 1.35;
                double distance = Math.Sqrt(weightedX * weightedX + weightedY * weightedY);

                long cellKey = CellKey(x, y);
                double jitter = 0.53 + (ctx.Hash(cellKey, SaltEllipseJitter) / (double)int.MaxValue) * 0.04;
                double pondLimit = pondRadius * jitter;

                double falloff = 1.0 - Math.Abs(x - oasisX) / (double)(rightX - oasisX);
                falloff *= 2.3;
                falloff *= falloff;
                falloff *= falloff;

                if (distance < pondLimit)
                {
                    ClearTile(ctx, x, y);
                    if (y == centerY + 1)
                    {
                        SetLiquid(ctx, x, y, 127);
                    }
                    else if (y > centerY + 1)
                    {
                        SetLiquid(ctx, x, y, byte.MaxValue);
                    }

                    continue;
                }

                if (y < centerY && weightedX < pondLimit + Math.Abs(y - centerY) * 3 * falloff)
                {
                    // 内侧斜坡：原版只把沙挖掉，别的东西（石头等）留着。
                    if (TryGetTile(ctx, x, y, out TileSnapshot sand) && sand.TileType == TileID.Sand)
                    {
                        ClearTile(ctx, x, y);
                    }

                    continue;
                }

                if (y >= centerY && weightedX < pondLimit + Math.Abs(y - centerY) * falloff)
                {
                    if (!TryGetTile(ctx, x, y, out TileSnapshot cell) || cell.WallType != 0)
                    {
                        continue;
                    }

                    if (cell.HasTile && IsSolid(cell.TileType) && !IsSolidTop(cell.TileType))
                    {
                        // 原版对已有实心块只抹掉斜坡/半砖，不改类型。
                        cell.Slope = 0;
                        cell.HalfBlock = false;
                        SetTile(ctx, x, y, cell);
                        continue;
                    }

                    SetSand(ctx, x, y);
                }
            }
        }
    }

    /// <summary>
    /// 原版第 5 步的小层：椭圆外、无墙的空格里找左右最近的支撑点，铺沙填平，并把过宽的空隙抬高一行。
    /// </summary>
    private static void SealBasinRim(ChunkGenContext ctx, long oasisX, int centerY, int halfWidth)
    {
        int pondRadius = halfWidth / 2;
        long leftX = oasisX - halfWidth * 2;
        long rightX = oasisX + halfWidth * 2;
        int topY = centerY + OasisHeight * 2;

        for (long x = leftX; x < rightX; x++)
        {
            double weightedX = Math.Abs(x - oasisX) * 0.7;

            for (int y = topY; y >= centerY; y--)
            {
                double weightedY = Math.Abs(y - centerY) * 1.35;
                double distance = Math.Sqrt(weightedX * weightedX + weightedY * weightedY);
                if (distance <= pondRadius * 0.57)
                {
                    continue;
                }

                if (!TryGetTile(ctx, x, y, out TileSnapshot cell) || cell.HasTile || cell.WallType != 0)
                {
                    continue;
                }

                long rightEdge = FindSupportEdge(ctx, x, y, 1);
                long leftEdge = FindSupportEdge(ctx, x, y, -1);
                if (rightEdge < 0 || leftEdge < 0)
                {
                    continue;
                }

                FillSpan(ctx, leftEdge + 1, rightEdge, y, rightEdge - leftEdge);
            }
        }
    }

    /// <summary>
    /// 原版向左右找支撑点的循环：要求"本格无墙、脚下一行是实心"，遇到自身实心的格就取为边界。
    /// 越出 chunk 或条件断裂即停。
    /// </summary>
    private static long FindSupportEdge(ChunkGenContext ctx, long originX, int y, int direction)
    {
        long x = originX;
        for (int i = 0; i <= SupportSearchWidth; i++, x += direction)
        {
            if (!TryGetTile(ctx, x, y + 1, out TileSnapshot support)
                || !support.HasTile
                || !IsSolid(support.TileType))
            {
                return -1;
            }

            if (!TryGetTile(ctx, x, y, out TileSnapshot cell) || cell.WallType != 0)
            {
                return -1;
            }

            if (cell.HasTile && IsSolid(cell.TileType))
            {
                return x;
            }

            if (cell.HasTile)
            {
                return -1;
            }
        }

        return -1;
    }

    /// <summary>原版把 [num24+1, num25) 铺沙；跨度过宽时按 1/5 概率抬高一格（genRand.Next(5,10) 段）。</summary>
    private static void FillSpan(ChunkGenContext ctx, long fromX, long toX, int y, long span)
    {
        int lift = 0;
        for (long x = fromX; x < toX; x++)
        {
            long cellKey = CellKey(x, y);
            if (span > LiftMinSpan && ctx.Hash(cellKey, SaltLift) % 5 == 0)
            {
                lift = ctx.HashRange(cellKey, SaltLift, 5, 10);
            }

            SetSand(ctx, x, y);
            if (lift > 0)
            {
                lift--;
                SetSand(ctx, x, y - 1);
            }
        }
    }

    private static long CellKey(long globalX, int globalY)
    {
        return (globalX << 20) ^ (uint)globalY;
    }

    private static void SetSand(ChunkGenContext ctx, long globalX, int globalY)
    {
        if (!ctx.IsInChunk(globalX, globalY))
        {
            return;
        }

        int localX = ctx.LocalX(globalX);
        int localY = ctx.LocalY(globalY);
        TileSnapshot tile = ctx.Chunk[localX, localY];
        tile.HasTile = true;
        tile.TileType = TileID.Sand;
        tile.FrameX = 0;
        tile.FrameY = 0;
        tile.Slope = 0;
        tile.HalfBlock = false;
        tile.LiquidAmount = 0;
        tile.LiquidKind = LiquidKind.None;
        ctx.Chunk.SetTileWithoutDirty(localX, localY, tile);
    }

    private static void ClearTile(ChunkGenContext ctx, long globalX, int globalY)
    {
        if (!ctx.IsInChunk(globalX, globalY))
        {
            return;
        }

        int localX = ctx.LocalX(globalX);
        int localY = ctx.LocalY(globalY);
        TileSnapshot tile = ctx.Chunk[localX, localY];
        if (!tile.HasTile)
        {
            return;
        }

        tile.HasTile = false;
        tile.TileType = 0;
        tile.FrameX = 0;
        tile.FrameY = 0;
        tile.Slope = 0;
        tile.HalfBlock = false;
        ctx.Chunk.SetTileWithoutDirty(localX, localY, tile);
    }

    /// <summary>原版只写 liquid 字节并 lava(false)：水，不动图格身份。</summary>
    private static void SetLiquid(ChunkGenContext ctx, long globalX, int globalY, byte amount)
    {
        if (!ctx.IsInChunk(globalX, globalY))
        {
            return;
        }

        int localX = ctx.LocalX(globalX);
        int localY = ctx.LocalY(globalY);
        TileSnapshot tile = ctx.Chunk[localX, localY];
        tile.LiquidAmount = amount;
        tile.LiquidKind = LiquidKind.Water;
        ctx.Chunk.SetTileWithoutDirty(localX, localY, tile);
    }

    private static void SetTile(ChunkGenContext ctx, long globalX, int globalY, TileSnapshot tile)
    {
        ctx.Chunk.SetTileWithoutDirty(ctx.LocalX(globalX), ctx.LocalY(globalY), tile);
    }

    private static bool TryGetTile(ChunkGenContext ctx, long globalX, int globalY, out TileSnapshot tile)
    {
        if (!ctx.IsInChunk(globalX, globalY))
        {
            tile = default;
            return false;
        }

        tile = ctx.Chunk[ctx.LocalX(globalX), ctx.LocalY(globalY)];
        return true;
    }

    private static bool IsSolid(ushort tileType)
    {
        return tileType < Main.tileSolid.Length && Main.tileSolid[tileType];
    }

    private static bool IsSolidTop(ushort tileType)
    {
        return tileType < Main.tileSolidTop.Length && Main.tileSolidTop[tileType];
    }
}
