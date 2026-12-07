using System;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Shared;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>按区域选址并生成地表土山，旧存档沿用早期生成版本。</summary>
public sealed class MountCavesPass : ChunkGenPass
{
    /// <summary>山体平均间距（格）。原版 8400 宽世界约 8 座。</summary>
    private const int MountainSpacing = 1000;

    /// <summary>Mountinater 的初始半径上限（80..120），用于筛选需要处理的锚点。</summary>
    private const int MaxMountainRadius = 120;

    private const int SaltCenterJitter = 7501;
    private const int SaltSeed = 7502;

    public MountCavesPass()
        : base("Mount Caves", 0.7f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.CoordinateSeeded)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (ctx.Chunk.GeneratorVersion >= ChunkGenerator.RegionalMountCavesVersion)
        {
            ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyMountains(ctx);
        }
        else
        {
            long chunkStartX = ctx.ChunkStartX;
            long chunkEndX = chunkStartX + ctx.Geometry.Width;

            long firstMountain = ChunkGeometry.FloorDiv(chunkStartX - MaxMountainRadius, MountainSpacing);
            long lastMountain = ChunkGeometry.FloorDiv(chunkEndX + MaxMountainRadius, MountainSpacing);

            for (long mountain = firstMountain; mountain <= lastMountain; mountain++)
            {
                long centerX = mountain * MountainSpacing + ctx.HashRange(mountain, SaltCenterJitter, 0, MountainSpacing);
                if (centerX < chunkStartX - MaxMountainRadius || centerX > chunkEndX + MaxMountainRadius)
                {
                    continue;
                }

                int surfaceY = SurfaceAt(ctx, centerX);
                if (surfaceY <= 0)
                {
                    continue;
                }

                BiomeType biome = ctx.BiomeStream.GetBiomeAt(centerX, 0);
                if (biome == BiomeType.Desert || biome == BiomeType.Beach || biome == BiomeType.Ocean)
                {
                    continue;
                }

                MountainChunk.Run(ctx, centerX, surfaceY, ctx.Hash(mountain, SaltSeed));
            }
        }
    }

    private static int SurfaceAt(ChunkGenContext ctx, long globalX)
    {
        long local = globalX - ctx.ChunkStartX;
        if (local >= 0 && local < ctx.Geometry.Width)
        {
            return ctx.SurfaceYInt[(int)local];
        }

        return ctx.SurfaceYInt[local < 0 ? 0 : ctx.Geometry.Width - 1];
    }
}
