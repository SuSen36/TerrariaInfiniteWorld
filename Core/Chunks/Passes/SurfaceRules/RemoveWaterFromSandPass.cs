using Terraria.ID;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>
/// 旧生成路径只检查当前区块内的列片段。第52项母本以区域边缘内缩400格和从第100行起的首个活动格为准。区域规则 DrainSurfaceSandColumn 需要完整前序输入及候选列。
/// </summary>
public sealed class RemoveWaterFromSandPass : ChunkGenPass
{
    /// <summary>原版 `for (int j = 100; ...)`：扫描与回清的行号下界。</summary>
    private const int ScanTopY = 100;

    private readonly int _regionalVersion;

    public RemoveWaterFromSandPass() : this(0)
    {
    }

    public RemoveWaterFromSandPass(int regionalVersion)
        : base("Remove Water From Sand", 0.4f,
            category: PassCategory.LiquidAndPhysics,
            readScope: regionalVersion > 0 ? PassReadScope.GlobalLogicalWorld : PassReadScope.TargetChunkOnly,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: regionalVersion > 0 ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
    {
        _regionalVersion = regionalVersion;
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (_regionalVersion > 0) ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyBatch(ctx, _regionalVersion);
        else ApplyLegacy(ctx);
    }

    private static void ApplyLegacy(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;
        int worldSurface = (int)ctx.WorldSurfaceBase;
        if (width <= 0 || height <= 0 || worldSurface <= ScanTopY)
        {
            return;
        }

        int chunkTopY = ctx.ChunkStartY;
        int chunkBottomY = chunkTopY + height - 1;

        // 原版 j 的区间与本 chunk 的可见范围取交集。
        int fromY = System.Math.Max(ScanTopY, chunkTopY);
        int toY = System.Math.Min(worldSurface - 1, chunkBottomY);
        if (toY < fromY)
        {
            return;
        }

        for (int x = 0; x < width; x++)
        {
            int firstSolidY = FindFirstSolidY(ctx, x, fromY, toY);
            if (firstSolidY < 0)
            {
                continue;
            }

            TileSnapshot anchor = ctx.Chunk[x, firstSolidY - chunkTopY];
            if (!IsPermeableSand(anchor.TileType))
            {
                continue;
            }

            DrainAboveSand(ctx, x, firstSolidY);
        }
    }

    /// <summary>
    /// 原版内层循环只做到第一块实心图格就 break：该列上方全是空的或全是沙，第一块决定归不归本 Pass。
    /// 交集区间内一块实心都没有时，说明该列的空腔不在本 chunk 的可见行里，跳过。
    /// </summary>
    private static int FindFirstSolidY(ChunkGenContext ctx, int localX, int fromY, int toY)
    {
        int chunkTopY = ctx.ChunkStartY;
        for (int globalY = fromY; globalY <= toY; globalY++)
        {
            if (ctx.Chunk[localX, globalY - chunkTopY].HasTile)
            {
                return globalY;
            }
        }

        return -1;
    }

    /// <summary>
    /// 原版 `int num = j; while (num > 100) { num--; if (active) break; liquid = 0; }`：
    /// 先减再判定，所以实际被清的是 j-1 … 100（含 100）。
    /// </summary>
    private static void DrainAboveSand(ChunkGenContext ctx, int localX, int firstSolidY)
    {
        int chunkTopY = ctx.ChunkStartY;
        int globalY = firstSolidY;

        while (globalY > ScanTopY)
        {
            globalY--;

            int localY = globalY - chunkTopY;
            if (localY < 0)
            {
                // 越过 chunk 上界：上方那段由相邻 chunk 处理，本 Pass 不回读也不跨 chunk 写。
                break;
            }

            TileSnapshot tile = ctx.Chunk[localX, localY];
            if (tile.HasTile)
            {
                break;
            }

            if (tile.LiquidAmount == 0)
            {
                continue;
            }

            tile.LiquidAmount = 0;
            tile.LiquidKind = LiquidKind.None;
            ctx.Chunk[localX, localY] = tile;
        }
    }

    /// <summary>原版列出的六种透水材质：沙、沙岩砖、沙岩、硬化沙、沙漠化石、化石矿。</summary>
    private static bool IsPermeableSand(ushort tileType)
    {
        return tileType == TileID.Sand
            || tileType == TileID.SandstoneBrick
            || tileType == TileID.Sandstone
            || tileType == TileID.HardenedSand
            || tileType == TileID.DesertFossil
            || tileType == TileID.FossilOre;
    }
}
