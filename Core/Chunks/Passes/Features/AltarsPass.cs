using System;
using Terraria;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 祭坛。对应原版 "Altars"（AddGenPasses 第 40 项，WorldGen.cs:11858）。
///
/// 原版：数量 = 面积 × 3.3e-6（8400×1200 约 33 个）；每个最多重试 10000 次，
/// 在 x ∈ [281, maxTilesX-283) 内取点并避开中央 45%-55%，
/// y ∈ [(worldSurface*2+rockLayer)/3, (rockLayer+(maxTilesY-350)*2)/3) 的地下带内，
/// 避开海洋深度与微光安全距离，且附近 26 格内没有同种祭坛时，
/// 才用 Place3x2(x, y, 26, style) 放一个 3×2 的祭坛；style 由 crimson 决定。
///
/// 无限世界：密度折算为每 chunk 3.3e-6 × 30000 ≈ 0.099 个（约每 10 个 chunk 一个），
/// 按全局 X 分带布置，落点在带内由哈希决定；「中央 45%-55%」与「微光安全距离」在无限世界
/// 没有对应物，改为海洋/沙滩群系排除。祭坛是 3×2 物件，跨 chunk 时两侧都从同一分带重放，
/// 只写落在各自 chunk 内的格。
/// </summary>
public sealed class AltarsPass : ChunkGenPass
{
    private const double ChunkTiles = 200.0 * 150.0;

    /// <summary>原版每格期望祭坛数；Count 与世界面积同比缩放，故与具体世界尺寸无关。</summary>
    private const double PatchesPerTile = 3.3e-06;

    /// <summary>祭坛是 3 宽 2 高，跨 chunk 时需要把相邻 chunk 的落点也重放一遍。</summary>
    private const int AltarWidth = 3;
    private const int AltarHeight = 2;
    private const int AltarReach = AltarWidth + AltarHeight;

    /// <summary>从地表向下最多找这么多格才放弃（原版靠重试，这里靠上限）。</summary>
    private const int GroundSearchDepth = 40;

    private const int SaltCenterJitter = 9501;
    private const int SaltDepth = 9502;
    private const int SaltStyle = 9503;
    private const int SaltSeed = 9504;

    private readonly int _regionalVersion;

    public AltarsPass() : this(0)
    {
    }

    public AltarsPass(int regionalVersion)
        : base("Altars", 0.7f,
            category: regionalVersion > 0 ? PassCategory.TerrainShape : PassCategory.ResourceAndObject,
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
        int surfaceBase = (int)ctx.WorldSurfaceBase;
        int rockBase = (int)ctx.RockLayerBase;
        int maxTilesY = ctx.MaxTilesY;
        if (surfaceBase <= 0 || rockBase <= surfaceBase || maxTilesY < 400)
        {
            return;
        }

        double patchesPerChunk = PatchesPerTile * ChunkTiles;
        if (patchesPerChunk <= 0.0 || ctx.Geometry.Width <= 0)
        {
            return;
        }

        int bandSpacing = Math.Max(8, (int)Math.Round(ctx.Geometry.Width / patchesPerChunk));
        long chunkStartX = ctx.ChunkStartX;
        long chunkEndX = chunkStartX + ctx.Geometry.Width;

        long firstBand = ChunkGeometry.FloorDiv(chunkStartX - AltarReach, bandSpacing);
        long lastBand = ChunkGeometry.FloorDiv(chunkEndX + AltarReach, bandSpacing);

        int minY = (int)((surfaceBase * 2.0 + rockBase) / 3.0);
        int maxY = (int)((rockBase + (maxTilesY - 350) * 2.0) / 3.0);
        if (maxY <= minY)
        {
            return;
        }

        for (long band = firstBand; band <= lastBand; band++)
        {
            long centerX = band * bandSpacing + ctx.HashRange(band, SaltCenterJitter, 0, bandSpacing);

            // 原版会重试直到附近 26 格没有同种祭坛；区块版用固定间距天然满足「不重叠」。
            BiomeType biome = ctx.BiomeStream.GetBiomeAt(centerX, 0);
            if (biome == BiomeType.Ocean || biome == BiomeType.Beach)
            {
                continue;
            }

            int targetY = ctx.HashRange(band, SaltDepth, minY, maxY);

            // 祭坛要落在地下的实心格上：从目标深度向下找第一个实心块。
            int groundY = FindGround(ctx, centerX, targetY);
            if (groundY <= 0)
            {
                continue;
            }

            // 原版 style 只由 crimson 决定；drunk 世界的「左右两侧不同」依赖 GenVars.crimsonLeft，
            // 无限世界没有世界中心，因此统一沿用 crimson，不再分左右。
            bool crimsonStyle = WorldGen.crimson;

            PlaceAltar(ctx, centerX, groundY, crimsonStyle, band);
        }
    }

    /// <summary>
    /// 从给定深度向下找第一个实心格。原版用 Place3x2 直接覆盖地形，
    /// 这里要求落到实心块上，避免祭坛浮空。
    /// </summary>
    private static int FindGround(ChunkGenContext ctx, long globalX, int startY)
    {
        int limit = Math.Min(ctx.MaxTilesY - 1, startY + GroundSearchDepth);
        long localX = globalX - ctx.ChunkStartX;
        if (localX < 0 || localX >= ctx.Geometry.Width)
        {
            return 0;
        }

        for (int globalY = startY; globalY <= limit; globalY++)
        {
            if (!ctx.IsInChunkY(globalY))
            {
                // 目标列不在本 chunk 的高度范围内时无法判定实心性，放弃这一团。
                return 0;
            }

            TileSnapshot tile = ctx.Chunk[(int)localX, globalY - ctx.ChunkStartY];
            if (tile.HasTile && RegionalTerrain.IsJunglePassSolid(tile.TileType))
            {
                return globalY;
            }
        }

        return 0;
    }

    /// <summary>
    /// 对应原版 Place3x2(x, y, 26, style)：写一个 3×2 的祭坛物件。
    /// TileID 26 的 frame 布局是 style*54 + dx*18 与 dy*18。
    /// </summary>
    private static void PlaceAltar(ChunkGenContext ctx, long globalX, int globalY, bool crimsonStyle, long band)
    {
        int styleOffset = crimsonStyle ? 54 : 0;
        int localBaseX = (int)(globalX - ctx.ChunkStartX);
        int localBaseY = globalY - ctx.ChunkStartY;

        for (int dx = 0; dx < AltarWidth; dx++)
        {
            int localX = localBaseX + dx;
            if (localX < 0 || localX >= ctx.Geometry.Width)
            {
                continue;
            }

            for (int dy = 0; dy < AltarHeight; dy++)
            {
                int localY = localBaseY + dy;
                if (localY < 0 || localY >= ctx.Geometry.Height)
                {
                    continue;
                }

                TileSnapshot tile = ctx.Chunk[localX, localY];
                tile.HasTile = true;
                tile.TileType = TileID.DemonAltar;
                tile.FrameX = (short)(styleOffset + dx * 18);
                tile.FrameY = (short)(dy * 18);
                tile.Slope = 0;
                tile.HalfBlock = false;
                tile.LiquidAmount = 0;
                ctx.Chunk[localX, localY] = tile;
            }
        }
    }
}
