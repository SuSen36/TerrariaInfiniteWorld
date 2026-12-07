using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 地表向日葵。对应原版 "Sunflowers"（AddGenPasses 第 75 项，WorldGen.cs:15382）。
///
/// 原版：数量 = maxTilesX * 0.002；每次随机取 x，在其左右 [x - 17, x + 17] 范围内，
/// 从 y = 0 向下找第一块草(2)，若草上方为空就把上方一格放成向日葵(27)，随后跳出该列。
///
/// 无限世界：密度折算为每 chunk 6 次（0.002 * 30000 = 60 次/世界宽度的等价比例），
/// 位置由 Hash(chunkStartX, index) 派生；只播种在草原/森林类群系，避免沙漠/雪地长出向日葵。
/// </summary>
public sealed class SunflowersPass : ChunkGenPass
{
    private const double ChunkTiles = 200.0 * 150.0;

    /// <summary>原版每株向日葵影响的半宽（x ± 17）。</summary>
    private const int SpreadHalfWidth = 17;

    private const int SaltX = 8601;
    private const int SaltSeed = 8602;

    private readonly int _regionalVersion;

    public SunflowersPass() : this(0)
    {
    }

    internal SunflowersPass(int regionalVersion)
        : base("Sunflowers", 0.5f,
            category: PassCategory.SurfaceDecoration,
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

        int attempts = Math.Max(1, (int)(0.002 * ChunkTiles));
        for (int i = 0; i < attempts; i++)
        {
            int localX = ctx.HashRange(ctx.ChunkStartX + i, SaltX, SpreadHalfWidth, Math.Max(SpreadHalfWidth + 1, width - SpreadHalfWidth));
            if (localX <= 0 || localX >= width)
            {
                continue;
            }

            long globalX = ctx.ChunkStartX + localX;
            BiomeType biome = ctx.BiomeStream.GetBiomeAt(globalX, 0);
            if (biome != BiomeType.Forest && biome != BiomeType.Jungle)
            {
                continue;
            }

            // 原版从 y = 0 向下扫到地表，找第一块草并把上方一格换成向日葵。
            int surfaceY = ctx.SurfaceYInt[localX];
            int localSurface = surfaceY - ctx.ChunkStartY;
            if (localSurface <= 0 || localSurface >= height)
            {
                continue;
            }

            TileSnapshot grass = ctx.Chunk[localX, localSurface];
            if (!grass.HasTile || grass.TileType != TileID.Grass)
            {
                continue;
            }

            TileSnapshot above = ctx.Chunk[localX, localSurface - 1];
            if (above.HasTile)
            {
                continue;
            }

            above.HasTile = true;
            above.TileType = TileID.Sunflower;
            above.FrameX = 0;
            above.FrameY = 0;
            ctx.Chunk[localX, localSurface - 1] = above;
        }
    }
}
