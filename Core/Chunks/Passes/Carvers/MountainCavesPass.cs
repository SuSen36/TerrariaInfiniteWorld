using System;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Shared;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Carvers;

/// <summary>从 Mount Caves 留下的原始锚点按顺序开口并向下延伸洞道。</summary>
public sealed class MountainCavesPass : ChunkGenPass
{
    /// <summary>山体间距（列），= 1 / 原版每列密度 0.001，同时是 MountCavesPass 的间距。</summary>
    private const int MountainSpacing = 1000;

    /// <summary>Mountinater 的初始半径上限，决定锚点需要向两侧多重叠多少列。</summary>
    private const int MaxMountainRadius = 120;

    /// <summary>单条横向通道的最大步数，原版 CaveOpenater 的 num4 就是 100。</summary>
    private const int OpenaterSteps = 100;

    /// <summary>原版 Cavinator 的 Y 速度 clamp 在 [0,2]，随机游走均值约 1，取 1 即 45° 下倾。</summary>
    private const double CavinatorDownSpeed = 1.0;

    // 中心点 salt 必须与 MountCavesPass 相同，否则取到的 x 对不上山体；
    // 其余 salt 与中心点错开，避免强度/步数与 x 取到同一组哈希而产生相关性。
    private const int SaltCenterX = 7501;
    private const int SaltOpenaterStrength = 7601;
    private const int SaltOpenaterDir = 7602;
    private const int SaltOpenaterSeed = 7603;
    private const int SaltCaveBudget = 7604;
    private const int SaltSegmentSteps = 7610;
    private const int SaltSegmentStrength = 7620;
    private const int SaltSegmentDir = 7630;
    private const int SaltSegmentSeed = 7640;

    private readonly bool _regional;

    public MountainCavesPass() : this(false)
    {
    }

    public MountainCavesPass(bool regional)
        : base("Mountain Caves", 0.5f,
            category: regional ? PassCategory.TerrainShape : PassCategory.CaveAndCarving,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: regional ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
    {
        _regional = regional;
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (_regional) ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyBatch(ctx, ChunkGenerator.RegionalMountainCavesVersion);
        else ApplyLegacy(ctx);
    }

    private static void ApplyLegacy(ChunkGenContext ctx)
    {
        int surfaceBase = (int)ctx.WorldSurfaceBase;
        int rockBase = (int)ctx.RockLayerBase;
        if (surfaceBase <= 0 || rockBase <= surfaceBase)
        {
            return;
        }

        long chunkStartX = ctx.ChunkStartX;
        long chunkEndX = chunkStartX + ctx.Geometry.Width;

        // 通道最远横向延伸 OpenaterSteps 格，锚点窗口必须按它放宽，
        // 否则相邻 chunk 里诞生、却横向挖进本 chunk 的通道会漏采。
        int anchorWindow = Math.Max(MaxMountainRadius, OpenaterSteps);

        long firstMountain = ChunkGeometry.FloorDiv(chunkStartX - anchorWindow, MountainSpacing);
        long lastMountain = ChunkGeometry.FloorDiv(chunkEndX + anchorWindow, MountainSpacing);

        for (long mountain = firstMountain; mountain <= lastMountain; mountain++)
        {
            long centerX = mountain * MountainSpacing + ctx.HashRange(mountain, SaltCenterX, 0, MountainSpacing);
            if (centerX < chunkStartX - anchorWindow || centerX > chunkEndX + anchorWindow)
            {
                continue;
            }

            int anchorY = SurfaceAt(ctx, centerX);
            if (anchorY <= 0 || anchorY >= ctx.MaxTilesY)
            {
                continue;
            }

            // MountCavesPass 在沙漠/沙滩/海洋不堆山，这些列没有山体，也就没有山体洞穴。
            BiomeType biome = ctx.BiomeStream.GetBiomeAt(centerX, 0);
            if (biome == BiomeType.Desert || biome == BiomeType.Beach || biome == BiomeType.Ocean)
            {
                continue;
            }

            Openater(ctx, mountain, centerX, anchorY);
            Cavinator(ctx, mountain, centerX, anchorY, rockBase);
        }
    }

    /// <summary>
    /// CaveOpenater 的 chunk 版：近似「从山脚横向掏一条楔形通道」。
    /// </summary>
    private static void Openater(ChunkGenContext ctx, long mountain, long centerX, int anchorY)
    {
        int strength = ctx.HashRange(mountain, SaltOpenaterStrength, 7, 12);

        // 原版 9/10 概率朝世界中心开；无限世界没有中心，用哈希决定左右。
        double dirX = (ctx.Hash(mountain, SaltOpenaterDir) & 1) == 0 ? 1.0 : -1.0;

        // 原版 openater 的 Y 速度 clamp 在 [-0.5,0]，实质是水平通道，故 speedY = 0。
        if (!LaneTouchesChunk(ctx, centerX, anchorY, dirX, 0.0, OpenaterSteps, strength))
        {
            return;
        }

        TileRunnerChunk.Run(
            ctx, centerX, anchorY, strength, OpenaterSteps, type: -1,
            seed: ctx.Hash(mountain, SaltOpenaterSeed),
            addTile: false, overRide: true,
            speedX: dirX, speedY: 0.0);
    }

    /// <summary>
    /// Cavinator 的 chunk 版：按原版递归拆成若干段巷道，段起点由上一段位移解析得到。
    /// 原版每次递归都重新掷 rand(7,15) 半径与 rand(20,40) 步数，这里用 segment 序号加盐复现。
    /// </summary>
    private static void Cavinator(ChunkGenContext ctx, long mountain, long centerX, int anchorY, int rockBase)
    {
        // 原版续挖条件：终点仍在 rockLayer+50 以上；低于它就停，所以洞穴不会穿到岩层深处。
        int depthLimit = Math.Min(ctx.MaxTilesY - 1, rockBase + 50);

        // 原版外层的 steps = genRand.Next(40,50)，每次递归减 1，即最多这么多段。
        int budget = ctx.HashRange(mountain, SaltCaveBudget, 40, 50);

        double posX = centerX;
        double posY = anchorY;

        for (int segment = 0; segment < budget && posY < depthLimit; segment++)
        {
            int strength = ctx.HashRange(mountain, SaltSegmentStrength + segment, 7, 15);
            int steps = ctx.HashRange(mountain, SaltSegmentSteps + segment, 20, 40);
            double dirX = (ctx.Hash(mountain, SaltSegmentDir + segment) & 1) == 0 ? 1.0 : -1.0;

            if (LaneTouchesChunk(ctx, posX, posY, dirX, CavinatorDownSpeed, steps, strength))
            {
                TileRunnerChunk.Run(
                    ctx, (long)posX, (int)posY, strength, steps, type: -1,
                    seed: ctx.Hash(mountain, SaltSegmentSeed + segment),
                    addTile: false, overRide: true,
                    speedX: dirX, speedY: CavinatorDownSpeed);
            }

            // 方向固定时 TileRunnerChunk 每步位移恒为 (dirX, speedY)，
            // 因此下一段起点可直接解析求出，等价于原版用上一段终点 val 递归。
            posX += dirX * steps;
            posY += CavinatorDownSpeed * steps;
        }
    }

    /// <summary>
    /// 巷道包围盒是否可能压到本 chunk。TileRunnerChunk 只在 chunk 内落笔，
    /// 因此完全不相交的段直接跳过是精确等价的，只是为了省掉远离本 chunk 的空遍历。
    /// </summary>
    private static bool LaneTouchesChunk(
        ChunkGenContext ctx, double startX, double startY, double dirX, double dirY, int steps, double strength)
    {
        double endX = startX + dirX * steps;
        double endY = startY + dirY * steps;
        double margin = strength * 0.5 + 2.0;

        double minX = Math.Min(startX, endX) - margin;
        double maxX = Math.Max(startX, endX) + margin;
        if (maxX < ctx.ChunkStartX || minX >= ctx.ChunkStartX + ctx.Geometry.Width)
        {
            return false;
        }

        double minY = Math.Min(startY, endY) - margin;
        double maxY = Math.Max(startY, endY) + margin;
        return maxY >= ctx.ChunkStartY && minY < ctx.ChunkStartY + ctx.Geometry.Height;
    }

    /// <summary>
    /// 与 MountCavesPass 相同的列地表取值：夹到本 chunk 边缘列，
    /// 保证锚点 y 与山体放置时用的是同一份高度数据。
    /// </summary>
    private static int SurfaceAt(ChunkGenContext ctx, long globalX)
    {
        long local = globalX - ctx.ChunkStartX;
        if (local >= 0 && local < ctx.Geometry.Width)
        {
            return ctx.SurfaceYInt[(int)local];
        }

        return ctx.SurfaceYInt[local < 0 ? 0 : ctx.Geometry.Width - 1];
    }
}
