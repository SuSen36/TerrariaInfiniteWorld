using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 地表蘑菇样式修正。对应原版 "Mushrooms"（AddGenPasses 第 80 项，WorldGen.cs:16015）。
///
/// 原版非 remix 分支：数量 = maxTilesX * 0.002；每次随机取 x 与半宽 4..10、半高 15..30，
/// 从 y = 1 向下找第一个实心格，然后扫 [x ± 半宽] × [l ± 半高]：
///   格是草/植物(3) 或 24 → frameX = 144；
///   格是 201（发光蘑菇）→ frameX = 270。
/// 也就是说它不新建蘑菇，只把已长出的植物/蘑菇改成本地样式帧。
///
/// 无限世界：按每 chunk 期望次数（0.002 * 30000 = 60）撒候选，只改本 chunk 内的格。
/// </summary>
public sealed class MushroomsPass : ChunkGenPass
{
    private const double ChunkTiles = ChunkGeometry.DefaultWidth * ChunkGeometry.DefaultHeight;

    private const short PlantFrame = 144;
    private const short MushroomFrame = 270;

    private const int SaltX = 9001;
    private const int SaltHalfWidth = 9002;
    private const int SaltHalfHeight = 9003;

    private readonly int _regionalVersion;

    public MushroomsPass() : this(0)
    {
    }

    internal MushroomsPass(int regionalVersion)
        : base("Mushrooms", 0.6f,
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
        if (width < 24 || height < 40)
        {
            return;
        }

        int attempts = Math.Max(1, (int)(0.002 * ChunkTiles));
        for (int i = 0; i < attempts; i++)
        {
            long key = ctx.ChunkStartX * 131L + i;
            int centerX = ctx.HashRange(key, SaltX, 0, width);
            int halfWidth = ctx.HashRange(key, SaltHalfWidth, 4, 11);
            int halfHeight = ctx.HashRange(key, SaltHalfHeight, 15, 31);

            long globalCenterX = ctx.ChunkStartX + centerX;
            BiomeType biome = ctx.BiomeStream.GetBiomeAt(globalCenterX, 0);
            if (biome != BiomeType.Forest && biome != BiomeType.Jungle && biome != BiomeType.Mushroom)
            {
                continue;
            }

            int surfaceY = ctx.SurfaceYInt[centerX];
            int localSurface = surfaceY - ctx.ChunkStartY;
            if (localSurface <= 1 || localSurface >= height)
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
                    if (!tile.HasTile)
                    {
                        continue;
                    }

                    if (tile.TileType == TileID.Plants || tile.TileType == 24)
                    {
                        tile.FrameX = PlantFrame;
                        tile.FrameY = 0;
                        ctx.Chunk[x, y] = tile;
                    }
                    else if (tile.TileType == 201)
                    {
                        tile.FrameX = MushroomFrame;
                        tile.FrameY = 0;
                        ctx.Chunk[x, y] = tile;
                    }
                }
            }
        }
    }
}
