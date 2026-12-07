using System;
using Terraria;
using Terraria.ID;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 苔藓边缘的苔藓草。对应原版 "Moss Grass"（AddGenPasses 第 88 项，WorldGen.cs:16177）。
///
/// 原版逐格：若该格是苔藓类方块（Main.tileMoss[type]），就在其上下左右四个空格放 184
///（苔藓草）。作用是把苔藓的边缘过渡成草，避免苔藓方块直接贴空气。
///
/// 无限世界：只遍历本 chunk；邻格越界视为「不是空格」，因此 chunk 边界不会凭空长出苔藓草。
/// </summary>
public sealed class MossGrassPass : ChunkGenPass
{
    private const ushort MossGrassTile = 184;

    private readonly int _regionalVersion;

    public MossGrassPass() : this(0)
    {
    }

    internal MossGrassPass(int regionalVersion)
        : base("Moss Grass", 0.5f,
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

        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                TileSnapshot tile = ctx.Chunk[x, y];
                if (!tile.HasTile || !Main.tileMoss[tile.TileType])
                {
                    continue;
                }

                TryPlaceMossGrass(ctx, x - 1, y);
                TryPlaceMossGrass(ctx, x + 1, y);
                TryPlaceMossGrass(ctx, x, y - 1);
                TryPlaceMossGrass(ctx, x, y + 1);
            }
        }
    }

    private static void TryPlaceMossGrass(ChunkGenContext ctx, int localX, int localY)
    {
        if (localX < 0 || localX >= ctx.Geometry.Width || localY < 0 || localY >= ctx.Geometry.Height)
        {
            return;
        }

        TileSnapshot neighbour = ctx.Chunk[localX, localY];
        if (neighbour.HasTile)
        {
            return;
        }

        neighbour.HasTile = true;
        neighbour.TileType = MossGrassTile;
        neighbour.FrameX = 0;
        neighbour.FrameY = 0;
        ctx.Chunk[localX, localY] = neighbour;
    }
}
