using TerrariaInfiniteWorld.Core.World;
using System;
using Terraria.ID;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 泥土墙变岩石墙的随机游走。对应原版 "Dirt Rock Wall Runner"（AddGenPasses 第 34 项，
/// WorldGen.cs:11659-11670），触发体是 WorldGen.DirtyRockRunner（WorldGen.cs:71675-71760）。
///
/// 原版流程：抽 maxTilesX 次点 (x, y ∈ [10, worldSurface))，落点墙是 2（不安全泥土墙）就从该点起
/// 跑一次 DirtyRockRunner：strength = Next(2,6)、steps = Next(5,50)、初速 = Next(-10,11)*0.1，
/// 逐步以 (x±strength*0.5, y±strength*0.5) 为 bbox 扫菱形（逐格 ±1.5% 抖动），
/// 把菱形内 wall == 2 的格改成 59（不安全岩石墙），再按当前速度位移、速度逐轴 ±0.05 抖动并夹在 ±1。
/// 菱形半径用**初始** strength，bbox 半径用 num4 = strength * 剩余步数/总步数，
/// 所以团一边走一边收窄——这是它看起来像"从泥土层钻进岩石层的指状墙"的原因。
/// 本 pass 只写墙、不写图格，因此不走 PatchScatterChunk / TileRunnerChunk。
///
/// 无限世界的四处改写及理由：
///   1. 原版抽 maxTilesX 次点均匀撒在 maxTilesX 列上，等价于"每列期望一次、y 均匀"。
///      这里直接按列确定：y 只由全局 X 的哈希决定，任何 chunk 都能独立算出同一列的落点，
///      因此跨 chunk 一致、不依赖生成顺序，也不需要在 chunk 边界重放邻居的撒点。
///   2. 原版有 x ∈ [10, maxTilesX-10) 的世界边缘留白；无限世界没有横向边界，该留白取消，
///      纵向下界 10 是原版的真实下限，保留。
///   3. 随机游走跨出本 chunk 的格一律只跳过写入、不跳过随机数消耗——消耗次数必须先于裁剪，
///      否则同一团在不同 chunk 上重放会得到不同形状，边界处就会裂开。
///   4. 只接受 wall == 2，与 WallVarietyPass（原版 #49，晚于本 pass）保持一致：变色墙
///      196..199 不该再被这里改写成 59，否则同一区域会随生成顺序出现两种结果。
/// </summary>
public sealed class DirtRockWallRunnerPass : ChunkGenPass
{
    /// <summary>原版 genRand.Next(10, worldSurface) 的下界。</summary>
    private const int MinTopY = 10;

    /// <summary>原版判据 Main.tile[x, y].wall == 2。</summary>
    private const ushort DirtWall = WallID.DirtUnsafe;

    /// <summary>原版 DirtyRockRunner 里写死的 wall = 59（不安全岩石墙）。</summary>
    private const ushort RockWall = 59;

    /// <summary>原版 Next(2, 6) / Next(5, 50) 的闭开区间上界。</summary>
    private const int StrengthMaxExclusive = 6;
    private const int StepsMaxExclusive = 50;

    /// <summary>速度与抖动的共同分母：原版 Next(-10, 11) 之后分别乘 0.1 / 0.015 / 0.05。</summary>
    private const int JitterMin = -10;
    private const int JitterMaxExclusive = 11;

    private const int SaltStartY = 10801;
    private const int SaltRunnerSeed = 10802;

    private readonly int _regionalVersion;

    public DirtRockWallRunnerPass() : this(0)
    {
    }

    public DirtRockWallRunnerPass(int regionalVersion)
        : base("Dirt Rock Wall Runner", 0.5f,
            category: regionalVersion > 0 ? PassCategory.TerrainShape : PassCategory.TerrainShape,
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

        // 原版只在地表线以上抽点：整块在地表线以下，或整块在世界最顶端以上，都不会有落点。
        int yEnd = Math.Min((int)ctx.WorldSurfaceBase, ctx.MaxTilesY);
        if (yEnd <= MinTopY + 1)
        {
            return;
        }

        int chunkStartY = ctx.ChunkStartY;
        if (chunkStartY >= yEnd || chunkStartY + height <= MinTopY)
        {
            return;
        }

        long chunkStartX = ctx.ChunkStartX;
        for (int localX = 0; localX < width; localX++)
        {
            long globalX = chunkStartX + localX;
            int globalY = ctx.HashRange(globalX, SaltStartY, MinTopY, yEnd);

            // 抽点落在别的 chunk 的纵向范围里：那一点由那个 chunk 自己处理，这里什么都不做。
            if (!ctx.IsInChunkY(globalY))
            {
                continue;
            }

            if (ctx.Chunk[localX, globalY - chunkStartY].WallType != DirtWall)
            {
                continue;
            }

            RunRunner(ctx, globalX, globalY);
        }
    }

    /// <summary>
    /// 原版 DirtyRockRunner 的逐格复刻。团的形状只由触发点坐标决定，
    /// 所以同一个团无论由哪个 chunk 执行，扫过的格集合完全相同。
    /// </summary>
    private static void RunRunner(ChunkGenContext ctx, long centerX, int centerY)
    {
        // 二维坐标压成一个键：两个大素数相乘后异或，避免 (x, y) 与 (x±1, y∓1) 撞进同一序列。
        long key = centerX * 73856093L ^ (long)centerY * 19349663L;
        int seed = ctx.Hash(key, SaltRunnerSeed);

        uint state = unchecked((uint)seed * 2654435761u + 0x9E3779B9u);
        if (state == 0u)
        {
            state = 0xA341316Cu;
        }

        // 原版 num / num2：菱形半径与总步数。
        double strength = NextRange(ref state, 2, StrengthMaxExclusive);
        double totalSteps = NextRange(ref state, 5, StepsMaxExclusive);
        double remaining = totalSteps;

        double posX = centerX;
        double posY = centerY;
        double dirX = NextRange(ref state, JitterMin, JitterMaxExclusive) * 0.1;
        double dirY = NextRange(ref state, JitterMin, JitterMaxExclusive) * 0.1;

        double halfStrength = strength * 0.5;

        while (remaining > 0.0)
        {
            // 原版 num4：bbox 半径随剩余步数线性收缩，而菱形半径（halfStrength）不收缩，
            // 于是菱形被越走越小的方框裁掉两侧，形成收窄的指状墙。
            double boxRadius = strength * (remaining / totalSteps);
            remaining -= 1.0;

            int minX = (int)(posX - boxRadius * 0.5);
            int maxX = (int)(posX + boxRadius * 0.5);
            int minY = (int)(posY - boxRadius * 0.5);
            int maxY = (int)(posY + boxRadius * 0.5);

            for (int globalX = minX; globalX < maxX; globalX++)
            {
                for (int globalY = minY; globalY < maxY; globalY++)
                {
                    // 抖动必须逐格消耗，且必须在任何裁剪判定之前：先把序列走完再看归属，
                    // 否则 chunk 裁剪范围一变，整条游走的随机序列就错位、团形随之改变。
                    double jitter = 1.0 + NextRange(ref state, JitterMin, JitterMaxExclusive) * 0.015;
                    if (Math.Abs(globalX - posX) + Math.Abs(globalY - posY) >= halfStrength * jitter)
                    {
                        continue;
                    }

                    if (!ctx.IsInChunkX(globalX) || !ctx.IsInChunkY(globalY))
                    {
                        continue;
                    }

                    int localX = (int)(globalX - ctx.ChunkStartX);
                    int localY = globalY - ctx.ChunkStartY;
                    TileSnapshot tile = ctx.Chunk[localX, localY];
                    if (tile.WallType != DirtWall)
                    {
                        continue;
                    }

                    tile.WallType = RockWall;
                    ctx.Chunk[localX, localY] = tile;
                }
            }

            // 顺序与原版一致：先按旧速度位移，再让速度逐轴抖动并夹在 ±1。
            posX += dirX;
            posY += dirY;

            dirX += NextRange(ref state, JitterMin, JitterMaxExclusive) * 0.05;
            if (dirX > 1.0)
            {
                dirX = 1.0;
            }
            else if (dirX < -1.0)
            {
                dirX = -1.0;
            }

            dirY += NextRange(ref state, JitterMin, JitterMaxExclusive) * 0.05;
            if (dirY > 1.0)
            {
                dirY = 1.0;
            }
            else if (dirY < -1.0)
            {
                dirY = -1.0;
            }
        }
    }

    /// <summary>返回 [min, max)，对应原版 genRand.Next(min, max)。</summary>
    private static int NextRange(ref uint state, int min, int max)
    {
        if (max <= min)
        {
            return min;
        }

        state = unchecked(state * 1664525u + 1013904223u);
        return min + (int)((state >> 8) % (uint)(max - min));
    }
}
