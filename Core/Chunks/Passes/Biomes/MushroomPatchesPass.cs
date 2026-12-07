using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Shared;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Biomes;

/// <summary>
/// 地下蘑菇地。v31按区域重放母本选址及六次菌斑生成，早期版本保留等距锚点。
/// </summary>
public sealed class MushroomPatchesPass : ChunkGenPass
{
    private const int MushroomSpacing = 700;
    private const int MinYOffsetFromRock = 50;
    private const int MaxYOffsetFromBottom = 300;
    private const int CompanionCount = 5;
    private const int CompanionRadius = 40;

    private const int SaltCenterJitter = 8501;
    private const int SaltY = 8502;
    private const int SaltSeed = 8503;
    private const int SaltCompanionX = 8504;
    private const int SaltCompanionY = 8505;
    private const int SaltCompanionSeed = 8506;

    /// <summary>ShroomPatch 初始半径上限（100 * scale），用于筛选需要处理的分带。</summary>
    private const int MaxPatchRadius = 260;

    private readonly bool _regional;

    public MushroomPatchesPass(bool regional = false)
        : base("Mushroom Patches", 0.9f,
            category: regional ? PassCategory.TerrainShape : PassCategory.BiomeMaterial,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: regional ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
    {
        _regional = regional;
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (_regional) ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyMushroomPatches(ctx);
        else ApplyLegacy(ctx);
    }

    private static void ApplyLegacy(ChunkGenContext ctx)
    {
        long chunkStartX = ctx.ChunkStartX;
        long chunkEndX = chunkStartX + ctx.Geometry.Width;

        long firstAnchor = ChunkGeometry.FloorDiv(chunkStartX - MaxPatchRadius, MushroomSpacing);
        long lastAnchor = ChunkGeometry.FloorDiv(chunkEndX + MaxPatchRadius, MushroomSpacing);

        int rockBase = (int)ctx.RockLayerBase;
        int minY = rockBase + MinYOffsetFromRock;
        int maxY = ctx.MaxTilesY - MaxYOffsetFromBottom;
        if (maxY > minY)
        {
            for (long anchor = firstAnchor; anchor <= lastAnchor; anchor++)
            {
                long centerX = anchor * MushroomSpacing + ctx.HashRange(anchor, SaltCenterJitter, 0, MushroomSpacing);
                int centerY = ctx.HashRange(anchor, SaltY, minY, maxY);

                if (!IsAllowedBiome(ctx, centerX))
                {
                    continue;
                }

                ShroomPatchChunk.Run(ctx, centerX, centerY, ctx.Hash(anchor, SaltSeed));

                for (int i = 0; i < CompanionCount; i++)
                {
                    long companionX = centerX + ctx.HashRange(anchor, SaltCompanionX + i, -CompanionRadius, CompanionRadius + 1);
                    int companionY = centerY + ctx.HashRange(anchor, SaltCompanionY + i, -CompanionRadius, CompanionRadius + 1);
                    ShroomPatchChunk.Run(ctx, companionX, companionY, ctx.Hash(anchor * 17 + i, SaltCompanionSeed));
                }
            }
        }

        ConvertMudToMushroomGrass(ctx);
    }

    private static bool IsAllowedBiome(ChunkGenContext ctx, long globalX)
    {
        BiomeType biome = ctx.BiomeStream.GetBiomeAt(globalX, 0);
        return biome != BiomeType.Jungle
            && biome != BiomeType.Snow
            && biome != BiomeType.Desert
            && biome != BiomeType.Beach
            && biome != BiomeType.Ocean;
    }

    /// <summary>
    /// 原版第三步：全图把泥(59) 暴露在空气中的格改成蘑菇草(70)，且不递归。
    /// </summary>
    private static void ConvertMudToMushroomGrass(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;
        int surfaceBase = (int)ctx.WorldSurfaceBase;

        for (int x = 0; x < width; x++)
        {
            int startY = Math.Max(0, surfaceBase - ctx.ChunkStartY);
            for (int y = startY; y < height; y++)
            {
                TileSnapshot tile = ctx.Chunk[x, y];
                if (!tile.HasTile || tile.TileType != TileID.Mud)
                {
                    continue;
                }

                if (!HasAirNeighbour(ctx, x, y))
                {
                    continue;
                }

                tile.TileType = TileID.MushroomGrass;
                ctx.Chunk[x, y] = tile;
            }
        }
    }

    private static bool HasAirNeighbour(ChunkGenContext ctx, int localX, int localY)
    {
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                if (dx == 0 && dy == 0)
                {
                    continue;
                }

                int x = localX + dx;
                int y = localY + dy;
                if (x < 0 || x >= width || y < 0 || y >= height)
                {
                    continue;
                }

                if (!ctx.Chunk[x, y].HasTile)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
