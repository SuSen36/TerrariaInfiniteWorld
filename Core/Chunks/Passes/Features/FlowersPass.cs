using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 地表花与草。对应原版 "Flowers"（AddGenPasses 第 78 项，WorldGen.cs:15875）。
///
/// 原版非 remix 分支：数量 = maxTilesX * 0.004；每次随机取 x 与半宽/半高（各 15..30），
/// 从 y = 半高 向下扫到 worldSurface - 半高 - 1，遇到第一个实心格后：
///   取一个花样式基数 num7 ∈ {21,24,27,30,33,36,39,42}；
///   扫 [x ± 半宽] × [l ± 半高]：
///     已有草/花(3) → frameX = (num7 + rand(3)) * 18，1/3 概率改 type 73；
///     下方是草(2)（或黏土/石/矿先改成草）且本格可放 → 清格、放 (3)、同规则设 frameX。
///
/// 无限世界：按每 chunk 期望次数（0.004 * 30000 = 120）撒候选，中心由 Hash 派生，
/// 只处理落在本 chunk 内的格；「改 frameX」等价于原版的花朵样式随机。
/// </summary>
public sealed class FlowersPass : ChunkGenPass
{
    private const double ChunkTiles = ChunkGeometry.DefaultWidth * ChunkGeometry.DefaultHeight;

    /// <summary>原版花朵样式的 frameX 基数表。</summary>
    private static readonly int[] FlowerStyles = { 21, 24, 27, 30, 33, 36, 39, 42 };

    private const int SaltX = 8901;
    private const int SaltHalfWidth = 8902;
    private const int SaltHalfHeight = 8903;
    private const int SaltStyle = 8904;
    private const int SaltFrame = 8905;
    private const int SaltType = 8906;

    private readonly int _regionalVersion;

    public FlowersPass() : this(0)
    {
    }

    internal FlowersPass(int regionalVersion)
        : base("Flowers", 0.7f,
            category: PassCategory.SurfaceDecoration,
            readScope: regionalVersion > 0 ? PassReadScope.GlobalLogicalWorld : PassReadScope.TargetChunkOnly,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: regionalVersion > 0 ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
    {
        _regionalVersion = regionalVersion;
    }

    public override void Apply(ChunkGenContext ctx)
    {
        ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyBatch(ctx, _regionalVersion);
    }

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;
        if (width < 40 || height < 40)
        {
            return;
        }

        int attempts = Math.Max(1, (int)(0.004 * ChunkTiles));
        for (int i = 0; i < attempts; i++)
        {
            long key = ctx.ChunkStartX * 131L + i;
            int centerX = ctx.HashRange(key, SaltX, 0, width);
            int halfWidth = ctx.HashRange(key, SaltHalfWidth, 15, 31);
            int halfHeight = ctx.HashRange(key, SaltHalfHeight, 15, 31);
            int styleIndex = ctx.HashRange(key, SaltStyle, 0, FlowerStyles.Length);
            int style = FlowerStyles[styleIndex];

            long globalCenterX = ctx.ChunkStartX + centerX;
            BiomeType biome = ctx.BiomeStream.GetBiomeAt(globalCenterX, 0);
            if (biome != BiomeType.Forest && biome != BiomeType.Jungle && biome != BiomeType.Corruption && biome != BiomeType.Crimson)
            {
                continue;
            }

            int surfaceY = ctx.SurfaceYInt[centerX];
            int localSurface = surfaceY - ctx.ChunkStartY;
            if (localSurface <= halfHeight || localSurface >= height)
            {
                continue;
            }

            int startY = Math.Max(0, localSurface - halfHeight);
            int endY = Math.Min(height - 1, localSurface + halfHeight);
            int startX = Math.Max(0, centerX - halfWidth);
            int endX = Math.Min(width - 1, centerX + halfWidth);

            for (int x = startX; x <= endX; x++)
            {
                for (int y = startY; y <= endY; y++)
                {
                    TileSnapshot tile = ctx.Chunk[x, y];
                    long globalX = ctx.ChunkStartX + x;
                    int globalY = ctx.ChunkStartY + y;
                    int frameBase = ctx.HashRange(globalX * 31L + globalY, SaltFrame, 0, 3);

                    if (tile.HasTile && tile.TileType == TileID.Plants)
                    {
                        tile.FrameX = (short)((style + frameBase) * 18);
                        if (ctx.Hash(globalX * 31L + globalY, SaltType) % 3 != 0)
                        {
                            tile.TileType = 73;
                        }

                        ctx.Chunk[x, y] = tile;
                        continue;
                    }

                    if (tile.HasTile || y + 1 >= height)
                    {
                        continue;
                    }

                    TileSnapshot below = ctx.Chunk[x, y + 1];
                    if (!below.HasTile || below.WallType != 0)
                    {
                        continue;
                    }

                    bool groundIsGrass = below.TileType == TileID.Grass;
                    if (!groundIsGrass)
                    {
                        bool convertible = below.TileType == TileID.ClayBlock
                            || below.TileType == TileID.Stone
                            || TileID.Sets.Ore[below.TileType];
                        if (!convertible)
                        {
                            continue;
                        }

                        below.TileType = TileID.Grass;
                        ctx.Chunk[x, y + 1] = below;
                    }

                    tile.HasTile = true;
                    tile.TileType = TileID.Plants;
                    tile.FrameX = (short)((style + frameBase) * 18);
                    tile.FrameY = 0;
                    if (ctx.Hash(globalX * 31L + globalY, SaltType) % 3 != 0)
                    {
                        tile.TileType = 73;
                    }

                    ctx.Chunk[x, y] = tile;
                }
            }
        }
    }
}
