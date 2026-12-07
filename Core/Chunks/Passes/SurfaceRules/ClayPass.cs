using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Shared;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>按区域地层高度生成黏土团，并还原首个实块起五格内的黏土。</summary>
public sealed class ClayPass : ChunkGenPass
{
    private const double ChunkTiles = 200.0 * 150.0;
    private const int SurfaceBand = 20;

    private const int SaltUpper = 7901;
    private const int SaltSurface = 7902;
    private const int SaltDeep = 7903;

    public ClayPass()
        : base("Clay", 0.7f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.CoordinateSeeded)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (ctx.Chunk.GeneratorVersion >= ChunkGenerator.RegionalClayVersion)
        {
            ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyClay(ctx);
        }
        else if ((int)ctx.WorldSurfaceBase > 0)
        {
            int surfaceY = (int)ctx.WorldSurfaceBase;
            int rockY = (int)ctx.RockLayerBase;
            PatchScatterChunk.Run(
                ctx, SaltUpper, 2e-05 * ChunkTiles, searchRadius: 32,
                minY: 0, maxY: surfaceY,
                minStrength: 4, maxStrength: 14,
                minSteps: 10, maxSteps: 50,
                type: TileID.ClayBlock);

            PatchScatterChunk.Run(
                ctx, SaltSurface, 5e-05 * ChunkTiles, searchRadius: 32,
                minY: Math.Max(1, surfaceY - SurfaceBand), maxY: surfaceY + SurfaceBand,
                minStrength: 8, maxStrength: 14,
                minSteps: 15, maxSteps: 45,
                type: TileID.ClayBlock);

            PatchScatterChunk.Run(
                ctx, SaltDeep, 2e-05 * ChunkTiles, searchRadius: 32,
                minY: surfaceY, maxY: Math.Max(surfaceY + 1, rockY),
                minStrength: 8, maxStrength: 15,
                minSteps: 5, maxSteps: 50,
                type: TileID.ClayBlock);

            CleanSurfaceClay(ctx);
        }
    }

    /// <summary>
    /// 原版末段：逐列从地表向下 5 格内把黏土改回泥土，避免地表出现黏土。
    /// </summary>
    private static void CleanSurfaceClay(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        for (int x = 0; x < width; x++)
        {
            int surfaceY = ctx.SurfaceYInt[x];
            if (surfaceY <= 0)
            {
                continue;
            }

            int limit = surfaceY + 5;
            for (int globalY = surfaceY; globalY < limit; globalY++)
            {
                if (!ctx.IsInChunkY(globalY))
                {
                    break;
                }

                int localY = globalY - ctx.ChunkStartY;
                TileSnapshot tile = ctx.Chunk[x, localY];
                if (tile.HasTile && tile.TileType == TileID.ClayBlock)
                {
                    tile.TileType = TileID.Dirt;
                    ctx.Chunk[x, localY] = tile;
                }
            }
        }
    }
}
