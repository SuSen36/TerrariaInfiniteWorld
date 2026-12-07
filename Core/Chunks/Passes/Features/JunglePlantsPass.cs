using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 丛林植物。对应原版 "Jungle Plants"（AddGenPasses 第 83 项，WorldGen.cs:15610）。
///
/// 原版：数量 = maxTilesX * 100；每次随机取 x（偏向世界某一侧，dungeonSide 决定），
/// 从 rand(maxTilesY - 300) 向下找第一个实心块，若是丛林草(60) 就在上方
/// 调用 PlaceJunglePlant(x, y-1, 233, rand(8), 0)；若第一样式没放下，
/// 再用 rand(12) 与 style 1 试一次。
///
/// 无限世界：没有「世界某一侧」，改为在本 chunk 的丛林列上撒点；
/// 密度按 100 次/列折算为每 chunk 200 次，位置由 Hash 派生。
/// 233 的 frameX 用 style * 18 表示不同的丛林植物样式。
/// </summary>
public sealed class JunglePlantsPass : ChunkGenPass
{
    private const ushort JunglePlantTile = 233;
    private const int AttemptsPerChunk = 200;

    private const int SaltX = 9401;
    private const int SaltY = 9402;
    private const int SaltStyle = 9403;
    private const int SaltFallback = 9404;

    private readonly int _regionalVersion;

    public JunglePlantsPass() : this(0)
    {
    }

    internal JunglePlantsPass(int regionalVersion)
        : base("Jungle Plants", 0.6f,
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
        if (width < 80 || height < 40)
        {
            return;
        }

        for (int i = 0; i < AttemptsPerChunk; i++)
        {
            long key = ctx.ChunkStartX * 131L + i;
            int localX = ctx.HashRange(key, SaltX, 0, width);
            int startY = ctx.HashRange(key, SaltY, 1, Math.Max(2, height - 1));

            long globalX = ctx.ChunkStartX + localX;
            if (ctx.BiomeStream.GetBiomeAt(globalX, 0) != BiomeType.Jungle)
            {
                continue;
            }

            int groundY = -1;
            for (int y = startY; y < height; y++)
            {
                if (ctx.Chunk[localX, y].HasTile)
                {
                    groundY = y;
                    break;
                }
            }

            if (groundY <= 0)
            {
                continue;
            }

            TileSnapshot ground = ctx.Chunk[localX, groundY];
            if (ground.TileType != TileID.JungleGrass)
            {
                continue;
            }

            int style = ctx.HashRange(key, SaltStyle, 0, 8) * 18;
            bool placed = TryPlacePlant(ctx, localX, groundY - 1, style);
            if (!placed)
            {
                int fallbackStyle = ctx.HashRange(key, SaltFallback, 0, 12) * 18;
                TryPlacePlant(ctx, localX, groundY - 1, fallbackStyle);
            }
        }
    }

    private static bool TryPlacePlant(ChunkGenContext ctx, int localX, int localY, int frameX)
    {
        if (localY <= 0 || localY >= ctx.Geometry.Height)
        {
            return false;
        }

        TileSnapshot above = ctx.Chunk[localX, localY];
        if (above.HasTile)
        {
            return false;
        }

        above.HasTile = true;
        above.TileType = JunglePlantTile;
        above.FrameX = (short)frameX;
        above.FrameY = 0;
        ctx.Chunk[localX, localY] = above;
        return true;
    }
}
