using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>
/// 当前版本沿每个逻辑区域的两段海岸重放母本逐列沙深，区块只写自己的格子。
/// </summary>
public sealed class OceanSandPass : ChunkGenPass
{
    private const int MinSandDepth = 50;
    private const int MaxSandDepth = 200;

    /// <summary>深度取值的低频采样宽度（格），用来模拟原版的随机游走而不是逐列抖动。</summary>
    private const int DepthSampleStride = 16;

    private const int SaltDepth = 7201;
    private const int SaltJitter = 7202;

    public OceanSandPass()
        : base("Ocean Sand", 1.2f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.DeterministicHashApproximation)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (ctx.TerrainProfile.Regions != null)
        {
            ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyOceanSand(ctx);
            return;
        }
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;

        for (int x = 0; x < width; x++)
        {
            long globalX = ctx.ChunkStartX + x;
            BiomeType biome = ctx.BiomeStream.GetBiomeAt(globalX, 0);
            if (biome != BiomeType.Ocean && biome != BiomeType.Beach)
            {
                continue;
            }

            int surfaceY = ctx.SurfaceYInt[x];
            if (surfaceY <= 0 || surfaceY >= ctx.MaxTilesY)
            {
                continue;
            }

            int depth = SampleSandDepth(ctx, globalX);
            ApplySandColumn(ctx, x, surfaceY, depth, height);
        }
    }

    private static int SampleSandDepth(ChunkGenContext ctx, long globalX)
    {
        long strideIndex = ChunkGeometry.FloorDiv(globalX, DepthSampleStride);
        int baseDepth = ctx.HashRange(strideIndex, SaltDepth, MinSandDepth, MaxSandDepth);
        int jitter = ctx.HashRange(globalX, SaltJitter, -1, 2);
        return Math.Clamp(baseDepth + jitter, MinSandDepth, MaxSandDepth);
    }

    private static void ApplySandColumn(ChunkGenContext ctx, int localX, int surfaceGlobalY, int depth, int height)
    {
        int localStart = surfaceGlobalY - ctx.ChunkStartY;
        if (localStart >= height)
        {
            return;
        }

        if (localStart < 0)
        {
            localStart = 0;
        }

        int localEnd = Math.Min(height, localStart + depth);
        for (int y = localStart; y < localEnd; y++)
        {
            TileSnapshot tile = ctx.Chunk[localX, y];
            if (!tile.HasTile)
            {
                continue;
            }

            tile.TileType = TileID.Sand;
            tile.Slope = 0;
            tile.HalfBlock = false;
            ctx.Chunk[localX, y] = tile;
        }
    }
}
