using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>
/// 清理地表浮空泥土墙 / 凹坑残留墙。对应原版 "Clean Up Dirt"（WorldGen.cs:11507）。
///
/// 原版不是撒团器，而是一条逐列状态机：每列从 y=0 扫到 worldSurface，
/// 在「还没撞到第一块实心块」的阶段里，把本列的四种不安全泥土墙抹成空气墙，
/// 并顺带清左右各 1~3 格的泥土墙（±1 无条件，±2/±3 各 50%）；
/// 一旦本列出现非沙实心块，阶段结束。之后只有遇到「本列 5 格 + 左右各 2 格全是空气」
/// 的天窗时才会重新进入清理阶段——天窗判定就是原版避免把洞穴内部的墙当浮空墙清掉的闸门。
///
/// 原版整体跑两趟：先左→右（沙/黑沙/血沙都不算实心块），再右→左（只有普通沙不算）。
/// 第二趟刻意放宽保护范围，用来补掉第一趟清墙后新露出的邪恶沙漠地表残留墙体，两趟都保留。
///
/// 无限世界：两趟顺序、两趟的沙保护差异、以及 50% 判定都按原版保留。
/// 横向清墙在本 chunk 内按偏移逐个放弃（不跨 chunk 读写），
/// 50% 判定改用坐标哈希，保证同一格无论由哪个 chunk 生成，结果都一致。
/// </summary>
public sealed partial class CleanUpDirtPass : ChunkGenPass
{
    /// <summary>原版横向清墙的最大偏移（i±3）。</summary>
    private const int NeighborReach = 3;

    private const int SaltNeighborClear = 7301;

    /// <summary>
    /// 原版中心格判定用 2/40/64/86（不安全泥土墙的四个变体）；
    /// 邻格判定源码写作 2/40/40（第三个条件重复了 40，是应为 64 的笔误）。
    /// 这里照数值复刻、不"修好"笔误，否则墙洞分布会偏离原版。
    /// </summary>
    private const ushort DirtWallA = WallID.DirtUnsafe;
    private const ushort DirtWallB = 40;
    private const ushort DirtWallC = 64;
    private const ushort DirtWallD = 86;

    private readonly int _regionalVersion;

    public CleanUpDirtPass() : this(0)
    {
    }

    public CleanUpDirtPass(int regionalVersion)
        : base("Clean Up Dirt", 0.5f,
            category: regionalVersion > 0 ? PassCategory.TerrainShape : PassCategory.CleanupAndFraming,
            readScope: regionalVersion > 0 ? PassReadScope.GlobalLogicalWorld : PassReadScope.TargetChunkOnly,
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
                PublishDirtWallCleanup(layer);
                layer.Publish();
            }
        }
        layer.Project(ctx);
    }

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        // 原版只扫 y < Main.worldSurface；整块在地表以下的 chunk 直接跳过。
        int yEnd = Math.Min(ctx.ChunkStartY + ctx.Geometry.Height,
            Math.Min((int)ctx.WorldSurfaceBase, ctx.MaxTilesY));
        int yStart = Math.Max(ctx.ChunkStartY, 0);
        if (yStart >= yEnd)
        {
            return;
        }

        Sweep(ctx, yStart, yEnd, ascending: true, protectEvilSand: true);
        Sweep(ctx, yStart, yEnd, ascending: false, protectEvilSand: false);
    }

    /// <summary>
    /// 单趟扫描。原版两趟共用同一段状态机，只有列方向与保护集合不同。
    /// </summary>
    private static void Sweep(ChunkGenContext ctx, int yStart, int yEnd, bool ascending, bool protectEvilSand)
    {
        int width = ctx.Geometry.Width;
        for (int step = 0; step < width; step++)
        {
            int x = ascending ? step : width - 1 - step;
            SweepColumn(ctx, x, yStart, yEnd, protectEvilSand);
        }
    }

    /// <summary>
    /// 单列状态机。注意：chunk 从半空开始生成时无从得知该列上方是否已被实心块封闭，
    /// 这里按原版初值（未封闭）起步；影响只落在 chunk 顶部几行、且仅限地表以上的浮空墙。
    /// </summary>
    private static void SweepColumn(ChunkGenContext ctx, int x, int yStart, int yEnd, bool protectEvilSand)
    {
        bool aboveSurface = true;
        for (int globalY = yStart; globalY < yEnd; globalY++)
        {
            int localY = globalY - ctx.ChunkStartY;
            TileSnapshot tile = ctx.Chunk[x, localY];

            if (aboveSurface)
            {
                if (IsDirtWallCenter(tile.WallType))
                {
                    tile.WallType = WallID.None;
                    ctx.Chunk[x, localY] = tile;
                }

                // 原版对沙类图格既不收束阶段也不清邻墙（否则海滩/沙漠会被掏空）
                if (IsProtectedTile(tile.TileType, protectEvilSand))
                {
                    continue;
                }

                ClearNeighborWalls(ctx, x, localY, globalY);

                if (tile.HasTile)
                {
                    aboveSurface = false;
                }
            }
            else if (IsOpenSkyWindow(ctx, x, localY))
            {
                aboveSurface = true;
            }
        }
    }

    /// <summary>
    /// 横向清墙：以当前列为中心向两侧各探 3 格。
    /// 邻格判定只认 2/40（原版笔误，见 DirtWallA 注释），±2/±3 各给 50%。
    /// </summary>
    private static void ClearNeighborWalls(ChunkGenContext ctx, int x, int localY, int globalY)
    {
        int width = ctx.Geometry.Width;
        for (int dx = -NeighborReach; dx <= NeighborReach; dx++)
        {
            if (dx == 0)
            {
                continue;
            }

            int nx = x + dx;
            if (nx < 0 || nx >= width)
            {
                // 邻格落在 chunk 外：保守跳过，绝不跨 chunk 读写
                continue;
            }

            int dist = dx < 0 ? -dx : dx;
            if (dist > 1)
            {
                // 原版这里是 genRand.Next(2) == 0；改成坐标哈希后，
                // 相邻 chunk 各自生成时对同一格给出同样的取舍
                long key = ((long)globalY * 1_000_003L + nx) * 8L + dist;
                if ((ctx.Hash(key, SaltNeighborClear) & 1) != 0)
                {
                    continue;
                }
            }

            TileSnapshot neighbor = ctx.Chunk[nx, localY];
            if (!IsDirtWallNeighbor(neighbor.WallType))
            {
                continue;
            }

            neighbor.WallType = WallID.None;
            ctx.Chunk[nx, localY] = neighbor;
        }
    }

    /// <summary>
    /// 天窗判定：本列 j..j+4 无墙、左右各 2 格同排无墙、本列 j..j+3 无图格。
    /// 任何一个探测点需要出 chunk 就判否——宁可少清一层浮空墙，也不跨 chunk 读邻列。
    /// </summary>
    private static bool IsOpenSkyWindow(ChunkGenContext ctx, int x, int localY)
    {
        if (localY + 4 >= ctx.Geometry.Height || x - 2 < 0 || x + 2 >= ctx.Geometry.Width)
        {
            return false;
        }

        for (int dy = 0; dy <= 4; dy++)
        {
            if (ctx.Chunk[x, localY + dy].WallType != WallID.None)
            {
                return false;
            }
        }

        for (int dx = -2; dx <= 2; dx++)
        {
            if (dx == 0)
            {
                continue;
            }

            if (ctx.Chunk[x + dx, localY].WallType != WallID.None)
            {
                return false;
            }
        }

        for (int dy = 0; dy <= 3; dy++)
        {
            if (ctx.Chunk[x, localY + dy].HasTile)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 第一趟把沙/黑沙/血沙都当"非实心块"（沙丘上的浮空墙留着会穿帮），
    /// 第二趟只认普通沙，用来清邪恶沙漠地表附近第一趟之后才露出来的墙体。
    /// </summary>
    private static bool IsProtectedTile(ushort type, bool protectEvilSand)
    {
        if (type == TileID.Sand)
        {
            return true;
        }

        return protectEvilSand && (type == TileID.Ebonsand || type == TileID.Crimsand);
    }

    private static bool IsDirtWallCenter(ushort wall)
    {
        return wall == DirtWallA || wall == DirtWallB || wall == DirtWallC || wall == DirtWallD;
    }

    private static bool IsDirtWallNeighbor(ushort wall)
    {
        return wall == DirtWallA || wall == DirtWallB;
    }
}
