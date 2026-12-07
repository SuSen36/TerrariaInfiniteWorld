using TerrariaInfiniteWorld.Core.World;
using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>
/// 丛林地表湿润。对应原版 "Wet Jungle"（AddGenPasses 第 38 项，WorldGen.cs:11913-11931）。
///
/// 原版一共 19 行，没有任何随机量，也没有 strength/steps：
///   逐列 i，从 worldSurfaceLow 向下扫到 worldSurface-1，遇到第一个 active 格就 break；
///   若这一格是 JungleGrass(60)，把它上方两格（j-1、j-2）的 liquid 字节写满 255。
/// 所以它不是撒团 pass，也不该经过 PatchScatterChunk / TileRunnerChunk：
/// 结果只由该列已有的图格事实决定，写成逐列扫描才和原版同构。
///
/// 无限世界：
///   - 原版扫描带 [worldSurfaceLow, worldSurface) 是世界级两个标量（最低地表 / 平均地表），
///     区块版没有等价值的全局极值，改用该列自己的地表 ctx.SurfaceYInt[x] 上下 SurfaceBand 格。
///     这条带在原版里的作用本来就是"覆盖地表起伏"，逐列锚自家地表既不会漏列，
///     也不会把地下洞穴顶的丛林草当地表（原版同样只处理地表带）。
///   - 原版没有群系判断，靠 JungleGrass 图格隐式判群系；这里加列级群系早退，
///     方向是保守的：只会少加水，不会在非丛林列凭空造水。
///   - 原版只写 liquid 字节、不动 liquidType；这里同样只改 LiquidAmount 并保留 LiquidKind，
///     空气格的 None 落盘时就是水（见 TileSnapshotAdapter.ApplyLiquidKind）。
///   - 本 pass 排在 SettleLiquidsPass 之前，写下的满格水会被后续液体结算摊平，
///     所以这里只负责"灌满"，不负责水位形状。
///   - 写入范围是 TargetChunkOnly：上方两格越出本 chunk 时只写落在 chunk 内的格子。
///     地表正好压在 chunk 顶行时，另一格要由相邻 chunk 自己生成，边界列存在最多两格的缝；
///     跨 chunk 补写属于全局写入，不在本 pass 的写入权限内。
/// </summary>
public sealed class WetJunglePass : ChunkGenPass
{
    /// <summary>
    /// 地表扫描带半宽。原版带宽是 worldSurface-1 - worldSurfaceLow，量级就是地表起伏幅度；
    /// 取 20 格覆盖同一量级，又不至于够到浮岛/树冠——否则第一格会撞上别的结构而提前 break。
    /// </summary>
    private const int SurfaceBand = 20;

    /// <summary>原版写满 j-1 与 j-2 两格。</summary>
    private const int WetDepth = 2;

    private readonly int _regionalVersion;

    public WetJunglePass() : this(0)
    {
    }

    public WetJunglePass(int regionalVersion)
        : base("Wet Jungle", 0.5f,
            category: regionalVersion > 0 ? PassCategory.TerrainShape : PassCategory.LiquidAndPhysics,
            readScope: PassReadScope.GlobalLogicalWorld,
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

        int chunkTopY = ctx.ChunkStartY;
        int chunkBottomY = chunkTopY + height - 1;

        for (int x = 0; x < width; x++)
        {
            long globalX = ctx.GlobalX(x);

            // 列级群系早退：整列都不在丛林时，扫下去也不可能命中 JungleGrass 的地表。
            if (ctx.BiomeStream.GetBiomeAt(globalX, 0) != BiomeType.Jungle)
            {
                continue;
            }

            int surfaceY = ctx.SurfaceYInt[x];
            if (surfaceY <= 0)
            {
                continue;
            }

            // 带宽限制同时保证扫不到 chunk 外的地表：离自家地表太远的列直接无操作。
            int scanFromY = Math.Max(chunkTopY, surfaceY - SurfaceBand);
            int scanToY = Math.Min(chunkBottomY, surfaceY + SurfaceBand);
            if (scanFromY > scanToY)
            {
                continue;
            }

            for (int globalY = scanFromY; globalY <= scanToY; globalY++)
            {
                int localY = globalY - chunkTopY;
                TileSnapshot probe = ctx.Chunk[x, localY];
                if (!probe.HasTile)
                {
                    continue;
                }

                // 原版对第一个 active 格无条件 break：树冠或岩石顶盖压住地表时该列不出湿地。
                if (probe.TileType == TileID.JungleGrass)
                {
                    WetAbove(ctx, x, localY);
                }

                break;
            }
        }
    }

    /// <summary>
    /// 原版 `liquid = byte.MaxValue` 的等价写入：只改液量，不动液体种类。
    /// 越出 chunk 顶的格跳过——那一位由相邻 chunk 生成，本 pass 不越界写。
    /// </summary>
    private static void WetAbove(ChunkGenContext ctx, int localX, int localY)
    {
        for (int i = 1; i <= WetDepth; i++)
        {
            int y = localY - i;
            if (y < 0)
            {
                return;
            }

            TileSnapshot tile = ctx.Chunk[localX, y];
            tile.LiquidAmount = byte.MaxValue;
            ctx.Chunk.SetTileWithoutDirty(localX, y, tile);
        }
    }
}
