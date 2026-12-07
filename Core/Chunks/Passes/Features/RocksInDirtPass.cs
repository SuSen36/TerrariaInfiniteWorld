using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Shared;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>按区域地形的三段高度范围生成石块。</summary>
public sealed class RocksInDirtPass : ChunkGenPass
{
    private const double ChunkTiles = 200.0 * 150.0;

    /// <summary>原版 y 段之间的过渡宽度，用于近似 worldSurfaceLow / worldSurfaceHigh 的跨度。</summary>
    private const int SurfaceBand = 20;

    private const int SaltUpper = 7701;
    private const int SaltSurface = 7702;
    private const int SaltDeep = 7703;

    public RocksInDirtPass()
        : base("Rocks In Dirt", 0.9f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.CoordinateSeeded)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (ctx.Chunk.GeneratorVersion >= ChunkGenerator.RegionalRocksInDirtVersion)
        {
            ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyRocksInDirt(ctx);
        }
        else
        {
            ApplyLegacy(ctx);
        }
    }

    private static void ApplyLegacy(ChunkGenContext ctx)
    {
        int surfaceY = (int)ctx.WorldSurfaceBase;
        int rockY = (int)ctx.RockLayerBase;
        if (surfaceY > 0)
        {
            PatchScatterChunk.Run(
                ctx, SaltUpper, 0.00015 * ChunkTiles, searchRadius: 32,
                minY: 0, maxY: surfaceY,
                minStrength: 4, maxStrength: 15,
                minSteps: 5, maxSteps: 40,
                type: TileID.Stone);

            PatchScatterChunk.Run(
                ctx, SaltSurface, 0.0002 * ChunkTiles, searchRadius: 32,
                minY: Math.Max(1, surfaceY - SurfaceBand), maxY: surfaceY + SurfaceBand,
                minStrength: 4, maxStrength: 10,
                minSteps: 5, maxSteps: 30,
                type: TileID.Stone);

            PatchScatterChunk.Run(
                ctx, SaltDeep, 0.0045 * ChunkTiles, searchRadius: 32,
                minY: surfaceY, maxY: Math.Max(surfaceY + 1, rockY),
                minStrength: 2, maxStrength: 7,
                minSteps: 2, maxSteps: 23,
                type: TileID.Stone);
        }
    }
}
