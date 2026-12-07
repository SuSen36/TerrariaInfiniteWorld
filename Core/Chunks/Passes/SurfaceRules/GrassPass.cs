using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>
/// 初始种草按母本尝试顺序读取四邻泥土，当前区块只提交自己的草种。
/// </summary>
public sealed class GrassPass : ChunkGenPass
{
    private const double ChunkTiles = 200.0 * 150.0;

    /// <summary>worldSurfaceLow / worldSurfaceHigh 相对基准地表的跨度。</summary>
    private const int SurfaceBand = 20;

    private const int SaltX1 = 8401;
    private const int SaltY1 = 8402;
    private const int SaltX2 = 8403;
    private const int SaltY2 = 8404;
    private const int SaltKey = 8405;

    public GrassPass(bool regional = false)
        : base("Grass", 0.8f,
            category: regional ? PassCategory.TerrainShape : PassCategory.BiomeMaterial,
            readScope: regional ? PassReadScope.GlobalLogicalWorld : PassReadScope.TargetChunkOnly,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: regional ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (ctx.Chunk.GeneratorVersion >= ChunkGenerator.RegionalGrassVersion)
        {
            ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyGrass(ctx);
        }
        else ApplyLegacy(ctx);
    }

    private static void ApplyLegacy(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        if (width < 4)
        {
            return;
        }

        int surfaceBase = (int)ctx.WorldSurfaceBase;
        int maxY = ctx.MaxTilesY - 1;
        int surfaceLow = Math.Max(1, surfaceBase - SurfaceBand);
        int surfaceHigh = Math.Min(maxY, surfaceBase + SurfaceBand);
        if (surfaceLow >= surfaceHigh)
        {
            return;
        }

        int attempts = (int)(0.002 * ChunkTiles);
        long chunkKey = ctx.Hash(ctx.ChunkStartX, SaltKey);

        for (int i = 0; i < attempts; i++)
        {
            long key = chunkKey * 131L + i;

            int localX1 = ctx.HashRange(key, SaltX1, 1, width - 1);
            int globalY1 = ctx.HashRange(key, SaltY1, surfaceLow, surfaceHigh);
            TrySeedGrass(ctx, localX1, globalY1);

            int localX2 = ctx.HashRange(key, SaltX2, 1, width - 1);
            int globalY2 = ctx.HashRange(key, SaltY2, 1, surfaceLow);
            TrySeedGrass(ctx, localX2, globalY2);
        }
    }

    /// <summary>
    /// 原版单点判定：四邻域都是泥土时把中心设为草。
    /// </summary>
    private static void TrySeedGrass(ChunkGenContext ctx, int localX, int globalY)
    {
        int localY = globalY - ctx.ChunkStartY;
        if (localY <= 0 || localY >= ctx.Geometry.Height - 1)
        {
            return;
        }

        if (!IsDirt(ctx, localX - 1, localY)
            || !IsDirt(ctx, localX + 1, localY)
            || !IsDirt(ctx, localX, localY - 1)
            || !IsDirt(ctx, localX, localY + 1))
        {
            return;
        }

        TileSnapshot tile = ctx.Chunk[localX, localY];
        tile.HasTile = true;
        tile.TileType = TileID.Grass;
        tile.FrameX = 0;
        tile.FrameY = 0;
        ctx.Chunk[localX, localY] = tile;
    }

    private static bool IsDirt(ChunkGenContext ctx, int localX, int localY)
    {
        if (localX < 0 || localX >= ctx.Geometry.Width || localY < 0 || localY >= ctx.Geometry.Height)
        {
            return false;
        }

        TileSnapshot tile = ctx.Chunk[localX, localY];
        return tile.HasTile && tile.TileType == TileID.Dirt;
    }
}
