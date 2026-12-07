using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>
/// 当前版本在每个逻辑区域重放母本沙丘的选址、曲线和修坡，区块只接收属于自己的改动。
/// </summary>
public sealed class DunesPass : ChunkGenPass
{
    /// <summary>相邻沙丘群的平均间距（全局格），由 8400 / (2..4) 取中位。</summary>
    private const int DuneSpacing = 2800;

    /// <summary>单组沙丘宽度范围，对应 SingleDunesWidth = 150..250。</summary>
    private const int MinGroupWidth = 150;
    private const int MaxGroupWidth = 250;

    /// <summary>单组内小丘数量范围，对应原版 rand(3) + 8。</summary>
    private const int MinHillCount = 8;
    private const int MaxHillCount = 10;

    /// <summary>沙丘幅度基准，对应原版 35.0 * HeightScale。</summary>
    private const double RiseBaseTiles = 35.0;

    /// <summary>HeightScale 配置值，对应 DunesBiome.HeightScale = 1.0。</summary>
    private const double HeightScale = 1.0;

    /// <summary>曲线顶需要清理的上方格数，对应原版 [Y - 10, Y)。</summary>
    private const int ClearAboveTiles = 10;

    /// <summary>沙丘群出现概率（百分比）。原版由 Count 与撒点次数决定，这里取等效密度。</summary>
    private const int DuneChancePercent = 75;

    private const int SaltChance = 7101;
    private const int SaltWidthLeft = 7102;
    private const int SaltWidthRight = 7103;
    private const int SaltHeightLeft = 7104;
    private const int SaltHeightRight = 7105;
    private const int SaltWind = 7106;
    private const int SaltHillCount = 7107;
    private const int SaltCentralCount = 7108;
    private const int SaltHillJitter = 7110;

    public DunesPass()
        : base("Dunes", 1.5f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.DeterministicHashApproximation)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (ctx.TerrainProfile.Regions != null)
        {
            ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyDunes(ctx);
            return;
        }
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;

        for (int x = 0; x < width; x++)
        {
            long globalX = ctx.ChunkStartX + x;
            int surfaceY = ctx.SurfaceYInt[x];
            if (surfaceY <= 0 || surfaceY >= ctx.MaxTilesY)
            {
                continue;
            }

            BiomeType biome = ctx.BiomeStream.GetBiomeAt(globalX, 0);
            if (biome != BiomeType.Desert && biome != BiomeType.Beach && biome != BiomeType.Ocean)
            {
                continue;
            }

            int rise = SampleDuneRise(ctx, globalX);
            if (rise <= 0)
            {
                continue;
            }

            ApplyDuneColumn(ctx, x, surfaceY - rise, surfaceY, height);
        }
    }

    /// <summary>
    /// 求某一全局列被沙丘抬升的高度（格）。返回 0 表示该列没有沙丘。
    /// 所有覆盖该列的锚点与丘都参与求值并取最大值，因此锚点与丘的边界不会断裂。
    /// </summary>
    private static int SampleDuneRise(ChunkGenContext ctx, long globalX)
    {
        long firstAnchor = ChunkGeometry.FloorDiv(globalX - DuneSpacing, DuneSpacing);
        long lastAnchor = ChunkGeometry.FloorDiv(globalX + DuneSpacing, DuneSpacing);

        double best = 0.0;
        for (long anchor = firstAnchor; anchor <= lastAnchor; anchor++)
        {
            if (ctx.Hash(anchor, SaltChance) % 100 >= DuneChancePercent)
            {
                continue;
            }

            long anchorX = anchor * DuneSpacing + DuneSpacing / 2;
            int leftWidth = ctx.HashRange(anchor, SaltWidthLeft, MinGroupWidth, MaxGroupWidth);
            int rightWidth = ctx.HashRange(anchor, SaltWidthRight, MinGroupWidth, MaxGroupWidth);
            double leftHeightScale = 0.75 + ctx.HashRange(anchor, SaltHeightLeft, 0, 26) / 100.0;
            double rightHeightScale = 0.75 + ctx.HashRange(anchor, SaltHeightRight, 0, 26) / 100.0;
            bool windRight = ctx.Hash(anchor, SaltWind) % 2 == 0;

            // 原版左右两组的中心分别落在 origin - width/2 + 30 与 origin + width/2 - 30，
            // 即两组几乎相接；这里保持同样的相接关系。
            long leftCenter = anchorX - leftWidth / 2 + 30;
            long rightCenter = anchorX + rightWidth / 2 - 30;

            double left = SampleGroupRise(ctx, anchor, 0, leftCenter, leftWidth, leftHeightScale, windRight, globalX);
            if (left > best)
            {
                best = left;
            }

            double right = SampleGroupRise(ctx, anchor, 1, rightCenter, rightWidth, rightHeightScale, windRight, globalX);
            if (right > best)
            {
                best = right;
            }
        }

        return (int)Math.Round(best);
    }

    /// <summary>
    /// 一个沙丘组在指定列上的抬升高度。
    /// 组内先沿宽度均匀铺 hillCount 个小丘（幅度 0.2..0.5），再叠 1..2 个中央大丘（幅度 0.8）。
    /// </summary>
    private static double SampleGroupRise(
        ChunkGenContext ctx,
        long anchor,
        int groupIndex,
        long groupCenterX,
        int groupWidth,
        double heightScale,
        bool windRight,
        long globalX)
    {
        int hillCount = ctx.HashRange(anchor, SaltHillCount + groupIndex, MinHillCount, MaxHillCount);
        int centralCount = ctx.HashRange(anchor, SaltCentralCount + groupIndex, 1, 3);
        double best = 0.0;

        double halfSpan = groupWidth / 2.0;
        if (globalX < groupCenterX - halfSpan - 8 || globalX > groupCenterX + halfSpan + 8)
        {
            return 0.0;
        }

        double hillHalfWidth = groupWidth / (double)hillCount / 2.0;
        if (hillHalfWidth < 3.0)
        {
            hillHalfWidth = 3.0;
        }

        for (int i = 0; i < hillCount; i++)
        {
            double ratio = hillCount <= 2 ? 0.5 : (double)i / (hillCount - 1);
            long hillCenterX = groupCenterX + (long)Math.Round((ratio - 0.5) * groupWidth);
            hillCenterX += ctx.HashRange(anchor, SaltHillJitter + groupIndex * 32 + i, -5, 6);

            double envelope = 1.0 - Math.Abs(ratio - 0.5) * 2.0;
            double scale = (envelope * 0.3 + 0.2) * heightScale;
            best = Math.Max(best, SampleHillRise(hillCenterX, hillHalfWidth, scale, windRight, globalX));
        }

        double centralHalfWidth = groupWidth / 4.0;
        for (int j = 0; j < centralCount; j++)
        {
            long centralCenterX = groupCenterX + ctx.HashRange(anchor, SaltHillJitter + 200 + groupIndex * 8 + j, -10, 11);
            best = Math.Max(best, SampleHillRise(centralCenterX, centralHalfWidth, 0.8 * heightScale, windRight, globalX));
        }

        return best;
    }

    /// <summary>
    /// 单个沙丘丘在指定列的抬升高度。
    /// 原版由两段二次曲线组成，顶点沿风向偏移；这里用对称抛物线并在顶点处加风向偏移，
    /// 轮廓与原版一致（两端落到地表、中点为峰）。
    /// </summary>
    private static double SampleHillRise(long centerX, double halfWidth, double scale, bool windRight, long globalX)
    {
        // 顶点偏移范围对应原版 rand((endX - midX) / 16, (endX - midX) / 4 + 1)。
        double windShift = halfWidth * (windRight ? 0.18 : -0.18);
        double peakX = centerX + windShift;

        double dx = (globalX - peakX) / halfWidth;
        if (dx <= -1.0 || dx >= 1.0)
        {
            return 0.0;
        }

        double rise = RiseBaseTiles * scale * (1.0 - dx * dx);
        return rise < 0.0 ? 0.0 : rise;
    }

    /// <summary>
    /// 把一列从曲线顶填成沙，并清掉曲线顶上方挡路的非沙块。
    /// 底部深度按原版 surface + sqrt(剩余宽度) * 3 近似：这里用抬升高度反推剩余宽度。
    /// </summary>
    private static void ApplyDuneColumn(ChunkGenContext ctx, int localX, int topGlobalY, int surfaceGlobalY, int height)
    {
        int localTop = topGlobalY - ctx.ChunkStartY;
        int localSurface = surfaceGlobalY - ctx.ChunkStartY;

        int clearFrom = Math.Max(0, localTop - ClearAboveTiles);
        for (int y = clearFrom; y < localTop && y < height; y++)
        {
            TileSnapshot tile = ctx.Chunk[localX, y];
            if (tile.HasTile && tile.TileType != TileID.Sand)
            {
                tile.HasTile = false;
                tile.TileType = 0;
                tile.FrameX = 0;
                tile.FrameY = 0;
                ctx.Chunk[localX, y] = ctx.Chunk.GeneratorVersion >= ChunkGenerator.VanillaTileWritesVersion ? default : tile;
            }
        }

        int rise = surfaceGlobalY - topGlobalY;
        int edgeDepth = (int)(Math.Sqrt(Math.Max(1, rise)) * 3.0);
        int fillTop = Math.Max(0, localTop);
        bool vanillaWrites = ctx.Chunk.GeneratorVersion >= ChunkGenerator.VanillaTileWritesVersion;
        int fillBottom = Math.Min(height - 1, localSurface + edgeDepth - (vanillaWrites ? 1 : 0));
        for (int y = fillTop; y <= fillBottom; y++)
        {
            TileSnapshot tile = ctx.Chunk[localX, y];
            if (vanillaWrites)
                tile = new TileSnapshot { WallType = tile.WallType };
            tile.HasTile = true;
            tile.TileType = TileID.Sand;
            tile.Slope = 0;
            tile.HalfBlock = false;
            ctx.Chunk[localX, y] = tile;
        }
    }
}
