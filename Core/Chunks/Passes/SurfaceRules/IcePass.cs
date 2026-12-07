using System;
using Terraria;
using Terraria.ID;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>薄冰由 Surface Rules 在第 57 个观察点沿实际水面放置。</summary>
/// <remarks>
/// 以下为旧生成版本的实现记录。
/// 水面薄冰。对应原版 "Ice"（AddGenPasses，WorldGen.cs:12717-12736 + WorldGen.MakeWateryIceThing，WorldGen.cs:74268）。
///
/// 原版逐格扫描 i ∈ [10, maxTilesX-10)、j ∈ [worldSurface, maxTilesY-100)：
///   有液体且（不是岩浆，或 remix 世界）→ MakeWateryIceThing(i, j)：
///     1. 从该格向下找托住水柱的第一块实心格，越过 maxTilesY-50 放弃；
///     2. 托层必须是 147 SnowBlock 或 161 IceBlock，否则放弃；
///     3. 从托层向上找回水面之上第一格非液体；若它是实心（水被压住）就放弃，行号 &lt; 10 也放弃；
///     4. 回到水柱最顶行，从起点向左右铺 162 BreakableIce：
///        每格要求"本格有液体且无图格、正上方无液体且无图格、行进方向邻格不是半砖"，四者缺一即停。
/// 收尾的 Main.tileSolid[226]/[162] 是全局静态表，不是 chunk 数据。
///
/// 旧版本路径：
///   - 逐列独立、无 genRand、无强度/步数，所以不经过 PatchScatterChunk / TileRunnerChunk；
///   - y 上界取 WorldSurfaceBase（原版 Main.worldSurface），下界 maxTilesY-100 与原版一致；
///   - 只处理"每个水体的顶行"：非顶行的液体格调进 MakeWateryIceThing 也会一路回溯到同一顶行、
///     铺出同一段冰，跳过它们只是省掉重复扫描，结果不变；
///   - 水柱的向下探底与向上回溯限制在本 chunk 内：探不到底、回不到水面就放弃这一格，
///     由水面所在的那个 chunk 负责铺冰（它在自己范围内同样能探到底）；
///   - 原版 notTheBees 特殊世界分支不适用：无限世界不生成该世界类型。
///
/// 未移植：Main.tileSolid[226] / Main.tileSolid[162] 的开关（全局静态表，由引擎初始化负责）。
/// </remarks>
public sealed class IcePass : ChunkGenPass
{
    /// <summary>原版扫描下界余量：j 只到 maxTilesY-100。</summary>
    private const int ScanBottomSlack = 100;

    /// <summary>原版探底余量：向下越过 maxTilesY-50 直接放弃这一列。</summary>
    private const int DescentBottomSlack = 50;

    /// <summary>原版向上回溯的行号下限：num &lt; 10 放弃。</summary>
    private const int MinRow = 10;

    private readonly int _regionalVersion;

    public IcePass() : this(0)
    {
    }

    public IcePass(int regionalVersion)
        : base("Ice", 0.5f,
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
        int surfaceY = (int)ctx.WorldSurfaceBase;
        if (surfaceY <= 0 || surfaceY >= ctx.MaxTilesY)
        {
            return;
        }

        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;
        int scanBottomY = ctx.MaxTilesY - ScanBottomSlack;
        int chunkTopY = ctx.ChunkStartY;

        for (int x = 0; x < width; x++)
        {
            for (int localY = 0; localY < height; localY++)
            {
                int globalY = chunkTopY + localY;
                if (globalY < surfaceY || globalY >= scanBottomY)
                {
                    continue;
                }

                TileSnapshot tile = ctx.Chunk[x, localY];
                if (tile.HasTile || tile.LiquidAmount <= 0)
                {
                    continue;
                }

                // 原版外层 !lava() 与函数内的 lava()&amp;&amp;!remix 是同一个判断：岩浆只在 remix 世界结冰。
                if (tile.LiquidKind == LiquidKind.Lava && !WorldGen.remixWorldGen)
                {
                    continue;
                }

                // 只处理水体顶行：上方还是液体说明这一格在水面以下，冰块不在那里生成。
                if (localY > 0)
                {
                    TileSnapshot above = ctx.Chunk[x, localY - 1];
                    if (!above.HasTile && above.LiquidAmount > 0)
                    {
                        continue;
                    }
                }

                FreezeWaterSurface(ctx, x, localY);
            }
        }
    }

    /// <summary>
    /// 原版 MakeWateryIceThing 的等价实现：确认托层是雪/冰块、水面上方敞开，再把水柱最顶行铺成薄冰。
    /// 所有纵向行走都限制在本 chunk 内——跨出 chunk 等于"看不到底/看不到水面"，本格放弃。
    /// </summary>
    private static void FreezeWaterSurface(ChunkGenContext ctx, int localX, int localY)
    {
        int height = ctx.Geometry.Height;
        int chunkTopY = ctx.ChunkStartY;

        // 1) 向下探底：原版 `while (!active &amp;&amp; liquid &gt; 0) { num++; if (num &gt; maxTilesY-50) return; }`
        int floorY = localY;
        while (floorY < height)
        {
            TileSnapshot probe = ctx.Chunk[localX, floorY];
            if (probe.HasTile || probe.LiquidAmount <= 0)
            {
                break;
            }

            floorY++;
            if (floorY >= height)
            {
                // chunk 底之前没探到底：托层不在可见范围，交给下面那个 chunk。
                return;
            }

            if (chunkTopY + floorY > ctx.MaxTilesY - DescentBottomSlack)
            {
                return;
            }
        }

        if (floorY >= height)
        {
            return;
        }

        // 2) 托层必须是雪块或冰块，否则这不是"雪原水面的薄冰"。
        TileSnapshot floorTile = ctx.Chunk[localX, floorY];
        if (!floorTile.HasTile
            || (floorTile.TileType != TileID.SnowBlock && floorTile.TileType != TileID.IceBlock))
        {
            return;
        }

        // 3) 向上回溯到水面之上的第一格非液体。
        int aboveY = floorY - 1;
        while (aboveY >= 0 && ctx.Chunk[localX, aboveY].LiquidAmount > 0)
        {
            aboveY--;
            if (aboveY < 0)
            {
                return;
            }

            if (chunkTopY + aboveY < MinRow)
            {
                return;
            }
        }

        if (aboveY < 0)
        {
            return;
        }

        if (ctx.Chunk[localX, aboveY].HasTile)
        {
            // 水面上方是实心：水面被封在岩缝里，不是敞开的湖面。
            return;
        }

        int surfaceY = aboveY + 1;
        if (surfaceY >= height || ctx.Chunk[localX, surfaceY].HasTile)
        {
            return;
        }

        // 4) 从起点向左右铺薄冰，先左后右（原版也是先 num2-- 再 num2++ 两段循环）。
        for (int x = localX; CanFreeze(ctx, x, surfaceY, -1); x--)
        {
            PlaceThinIce(ctx, x, surfaceY);
        }

        for (int x = localX + 1; CanFreeze(ctx, x, surfaceY, 1); x++)
        {
            PlaceThinIce(ctx, x, surfaceY);
        }
    }

    /// <summary>
    /// 原版左右铺冰循环的推进条件：本格有液体且无图格、正上方无液体且无图格、
    /// 行进方向邻格不是半砖。邻格或上方落在 chunk 外时读不到，按"停"处理。
    /// </summary>
    private static bool CanFreeze(ChunkGenContext ctx, int x, int y, int direction)
    {
        int width = ctx.Geometry.Width;
        if (x < 0 || x >= width || y <= 0)
        {
            return false;
        }

        TileSnapshot tile = ctx.Chunk[x, y];
        if (tile.HasTile || tile.LiquidAmount <= 0)
        {
            return false;
        }

        TileSnapshot above = ctx.Chunk[x, y - 1];
        if (above.HasTile || above.LiquidAmount != 0)
        {
            return false;
        }

        int sideX = x + direction;
        if (sideX < 0 || sideX >= width)
        {
            return false;
        }

        return !ctx.Chunk[sideX, y].HalfBlock;
    }

    /// <summary>原版 PlaceTile(162)：只改图格身份，格内液体原样保留（冰下的水不该被抽走）。</summary>
    private static void PlaceThinIce(ChunkGenContext ctx, int x, int y)
    {
        TileSnapshot tile = ctx.Chunk[x, y];
        tile.HasTile = true;
        tile.TileType = TileID.BreakableIce;
        tile.FrameX = 0;
        tile.FrameY = 0;
        tile.HalfBlock = false;
        tile.Slope = 0;
        ctx.Chunk.SetTileWithoutDirty(x, y, tile);
    }
}
