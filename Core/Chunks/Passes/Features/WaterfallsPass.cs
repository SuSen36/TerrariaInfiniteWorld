using System;
using Terraria;
using Terraria.ID;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>瀑布按上游液体位置派生两遍候选。</summary>
/// <remarks>
/// 以下为旧生成版本的实现记录。
/// 瀑布唇口。对应原版 "Waterfalls"（AddGenPasses，WorldGen.cs:12661-12716）。
///
/// 原版不是撒团，而是两遍逐格判定，全部落在 PoundTile（WorldGen.cs:75591）上：
///   第一遍：SolidTile(i,j) &amp;&amp; 左格空 &amp;&amp; SolidTile(i,j+1) &amp;&amp; 右格空 &amp;&amp; 左右至少一侧有水
///           → 从 (i,j) 往上抽 rand(8,20) 格、往下抽 rand(8,20) 格，区间内若有半砖就放弃；
///             若该格是 75 ObsidianBrick / 76 HellstoneBrick，只有 1/10 概率继续；
///             通过则 PoundTile(i,j)。
///   第二遍：跳过 48 Spikes / 232 WoodenSpikes，SolidTile(l,m) 且下方也 Solid：
///             左邻空、左二格是半砖、左三格有水 → PoundTile(l,m)；
///             右邻空、右二格是半砖、右三格有水 → PoundTile(l,m)。
/// 收尾的 Main.tileSolid[191] 关/开是全局静态表，不是 chunk 数据。
///
/// 旧版本路径：
///   - 原版 rand 只决定"上下各抽多少格"和"75/76 的 1/10 概率"，这里按 (全局 X, 全局 Y) 哈希成
///     逐格确定量；同一格在任何 chunk 上判定相同，chunk 边界两侧不会各算出不同结果；
///   - 邻格落在本 chunk 外时读不到，这一格跳过：不跨 chunk 读，改由拥有邻格的 chunk 自己判定；
///   - PoundTile 在生成期（gen==true）只做一件事：把 halfBrick 取反。第一遍入口的 SolidTile
///     已保证该格不是半砖，所以等价于"压成半砖"；第二遍沿用取反语义（两次命中会翻回整砖，与原版一致）；
///   - CanPoundTile 的排除项（48/137/138/232/380/387/388/476/484/664/665 与生成期的 190/30、
///     以及上方是箱子/梳妆台）在本 Pass 里按图格类型复现；箱子类容器本工程由结构 Pass 单独落盘，
///     不在这层判定（无跨 chunk 容器查询）。
///
/// 未移植：Main.tileSolid[191] 的临时开关（全局静态表，由引擎初始化负责）。
/// </remarks>
public sealed class WaterfallsPass : ChunkGenPass
{
    /// <summary>原版两遍扫描都是 [20, maxTilesY-20)：上下各留 20 格。</summary>
    private const int ScanMargin = 20;

    /// <summary>原版 genRand.Next(8, 20)：瀑布唇上下各抽的格数范围。</summary>
    private const int SpanMin = 8;
    private const int SpanMax = 20;

    /// <summary>原版 `genRand.Next(10) != 0`：75/76 只有 1/10 的概率被打薄。</summary>
    private const int RarityDenominator = 10;

    private const int SaltDownSpan = 14301;
    private const int SaltUpSpan = 14302;
    private const int SaltRarity = 14303;

    private readonly int _regionalVersion;

    public WaterfallsPass() : this(0)
    {
    }

    public WaterfallsPass(int regionalVersion)
        : base("Waterfalls", 0.5f,
            category: regionalVersion > 0 ? PassCategory.TerrainShape : PassCategory.SurfaceDecoration,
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

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        PoundWaterfallLedges(ctx);
        PoundWaterfallLips(ctx);
    }

    /// <summary>
    /// 第一遍：找"上表面朝天、下方有岩脊、两侧是水"的那一列，把它压成半砖，形成落差唇口。
    /// </summary>
    private static void PoundWaterfallLedges(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        int chunkTopY = ctx.ChunkStartY;

        int fromY = Math.Max(chunkTopY, ScanMargin);
        int toY = Math.Min(chunkTopY + ctx.Geometry.Height - 1, ctx.MaxTilesY - 1 - ScanMargin);
        if (toY <= fromY)
        {
            return;
        }

        for (int x = 0; x < width; x++)
        {
            long globalX = ctx.GlobalX(x);

            for (int globalY = fromY; globalY <= toY; globalY++)
            {
                int localY = globalY - chunkTopY;
                TileSnapshot tile = ctx.Chunk[x, localY];
                if (!IsSolidTile(tile))
                {
                    continue;
                }

                // 左右邻格必须读得到：读不到（跨 chunk）就无法判定"两侧是否是空的装水槽"。
                if (!TryGetTile(ctx, x - 1, localY, out TileSnapshot left)
                    || !TryGetTile(ctx, x + 1, localY, out TileSnapshot right))
                {
                    continue;
                }

                if (left.HasTile || right.HasTile)
                {
                    continue;
                }

                if (left.LiquidAmount == 0 && right.LiquidAmount == 0)
                {
                    continue;
                }

                if (!TryGetTile(ctx, x, localY + 1, out TileSnapshot below) || !IsSolidTile(below))
                {
                    continue;
                }

                long cellKey = (globalX << 20) ^ (uint)globalY;
                int downSpan = ctx.HashRange(cellKey, SaltDownSpan, SpanMin, SpanMax);
                int upSpan = ctx.HashRange(cellKey, SaltUpSpan, SpanMin, SpanMax);

                if (HasHalfBlockInSpan(ctx, x, globalY - downSpan, globalY + upSpan))
                {
                    continue;
                }

                // 75 黑曜石砖 / 76 狱石砖本来就该是瀑布口：原版只让 1/10 的格被打薄。
                if ((tile.TileType == TileID.ObsidianBrick || tile.TileType == TileID.HellstoneBrick)
                    && ctx.Hash(cellKey, SaltRarity) % RarityDenominator != 0)
                {
                    continue;
                }

                PoundTile(ctx, x, localY, tile);
            }
        }
    }

    /// <summary>
    /// 第二遍：水量被半砖挡住后，把半砖后面那一格也压薄，让水流沿台阶自然下落。
    /// 原版先判 `type != 48 &amp;&amp; type != 232`（尖刺类不打薄，否则整排尖刺会变成台阶）。
    /// </summary>
    private static void PoundWaterfallLips(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        int chunkTopY = ctx.ChunkStartY;

        int fromY = Math.Max(chunkTopY, ScanMargin);
        int toY = Math.Min(chunkTopY + ctx.Geometry.Height - 1, ctx.MaxTilesY - 1 - ScanMargin);
        if (toY <= fromY)
        {
            return;
        }

        for (int x = 0; x < width; x++)
        {
            for (int globalY = fromY; globalY <= toY; globalY++)
            {
                int localY = globalY - chunkTopY;
                TileSnapshot tile = ctx.Chunk[x, localY];
                if (tile.TileType == TileID.Spikes || tile.TileType == TileID.WoodenSpikes)
                {
                    continue;
                }

                if (!IsSolidTile(tile))
                {
                    continue;
                }

                if (!TryGetTile(ctx, x, localY + 1, out TileSnapshot below) || !IsSolidTile(below))
                {
                    continue;
                }

                // 右邻不实心、左邻是半砖、左二格有水 → 把本格也压薄（水系从左侧台阶跨过来）。
                if (TryGetTile(ctx, x + 1, localY, out TileSnapshot right)
                    && TryGetTile(ctx, x - 1, localY, out TileSnapshot left1)
                    && TryGetTile(ctx, x - 2, localY, out TileSnapshot left2)
                    && !IsSolidTile(right)
                    && left1.HalfBlock
                    && left2.LiquidAmount > 0)
                {
                    PoundTile(ctx, x, localY, tile);
                }

                // 左侧对称：重读本格，因为上一次 PoundTile 可能已经把半砖状态翻转过。
                TileSnapshot again = ctx.Chunk[x, localY];
                if (TryGetTile(ctx, x - 1, localY, out TileSnapshot left)
                    && TryGetTile(ctx, x + 1, localY, out TileSnapshot right1)
                    && TryGetTile(ctx, x + 2, localY, out TileSnapshot right2)
                    && !IsSolidTile(left)
                    && right1.HalfBlock
                    && right2.LiquidAmount > 0)
                {
                    PoundTile(ctx, x, localY, again);
                }
            }
        }
    }

    /// <summary>
    /// 原版上下抽格区间内的半砖扫描。越出 chunk 的格读不到，按"没有半砖"处理：
    /// 只影响本 chunk 自己这一格的判定，不会写出 chunk 之外。
    /// </summary>
    private static bool HasHalfBlockInSpan(ChunkGenContext ctx, int localX, int fromY, int toY)
    {
        int chunkTopY = ctx.ChunkStartY;
        for (int globalY = fromY; globalY <= toY; globalY++)
        {
            int localY = globalY - chunkTopY;
            if (!TryGetTile(ctx, localX, localY, out TileSnapshot probe))
            {
                continue;
            }

            if (probe.HalfBlock)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 原版 PoundTile 在生成期的行为：halfBrick 取反（CanPoundTile 的排除项另判）。
    /// 入口已保证本格是整砖，所以这里是"压成半砖"；同一格被两遍都命中时按原版翻回整砖。
    /// </summary>
    private static void PoundTile(ChunkGenContext ctx, int localX, int localY, TileSnapshot tile)
    {
        if (!CanPound(tile))
        {
            return;
        }

        tile.HalfBlock = !tile.HalfBlock;
        if (tile.HalfBlock)
        {
            // 半砖不能再带斜坡，否则渲染与碰撞都取不到半砖那一半。
            tile.Slope = 0;
        }

        ctx.Chunk[localX, localY] = tile;
    }

    /// <summary>原版 CanPoundTile 的排除清单（对应类型不可锤薄）。</summary>
    private static bool CanPound(TileSnapshot tile)
    {
        if (!tile.HasTile)
        {
            return false;
        }

        ushort type = tile.TileType;
        return type != TileID.Spikes
            && type != TileID.Traps
            && type != 138
            && type != TileID.WoodenSpikes
            && type != 380
            && type != 387
            && type != 388
            && type != 476
            && type != 484
            && type != 664
            && type != 665
            && type != TileID.MushroomBlock
            && type != 30;
    }

    private static bool TryGetTile(ChunkGenContext ctx, int localX, int localY, out TileSnapshot tile)
    {
        if (localX < 0 || localX >= ctx.Geometry.Width || localY < 0 || localY >= ctx.Geometry.Height)
        {
            tile = default;
            return false;
        }

        tile = ctx.Chunk[localX, localY];
        return true;
    }

    /// <summary>原版 WorldGen.SolidTile：激活 + tileSolid + 非平台 + 非半砖 + 无斜坡 + 未虚化。</summary>
    private static bool IsSolidTile(TileSnapshot tile)
    {
        if (!tile.HasTile || tile.HalfBlock || tile.Slope != 0 || tile.Inactive)
        {
            return false;
        }

        ushort type = tile.TileType;
        return type < Main.tileSolid.Length && Main.tileSolid[type] && !Main.tileSolidTop[type];
    }
}
