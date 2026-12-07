using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Shared;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>地下沙团。新版按区域重放选点和沙团轨迹，旧存档保留既有生成版本。</summary>
public sealed class SandPatchesPass : ChunkGenPass
{
    /// <summary>沙团平均间距（格）。原版 8400 宽世界约 109 个，即每 77 格一个。</summary>
    private const int PatchSpacing = 77;

    private const int MinStrength = 15;
    private const int MaxStrength = 70;
    private const int MinSteps = 20;
    private const int MaxSteps = 130;

    private const int SaltCenterJitter = 7301;
    private const int SaltDepth = 7302;
    private const int SaltStrength = 7303;
    private const int SaltSteps = 7304;
    private const int SaltRunnerSeed = 7305;

    public SandPatchesPass()
        : base("Sand Patches", 0.8f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.CoordinateSeeded)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (ctx.Chunk.GeneratorVersion >= ChunkGenerator.RegionalSandPatchesVersion)
        {
            ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplySandPatches(ctx);
        }
        else
        {
            long chunkStartX = ctx.ChunkStartX;
            long chunkEndX = chunkStartX + ctx.Geometry.Width;

            // 沙团半径最大 35，因此只有中心落在 [chunkStart - 35, chunkEnd + 35) 的沙团会影响本 chunk。
            long firstPatch = ChunkGeometry.FloorDiv(chunkStartX - MaxStrength / 2 - 2, PatchSpacing);
            long lastPatch = ChunkGeometry.FloorDiv(chunkEndX + MaxStrength / 2 + 2, PatchSpacing);

            for (long patch = firstPatch; patch <= lastPatch; patch++)
            {
                long centerX = patch * PatchSpacing + ctx.HashRange(patch, SaltCenterJitter, 0, PatchSpacing);

                int surfaceY = (int)ctx.WorldSurfaceBase;
                int rockY = (int)ctx.RockLayerBase;
                if (rockY <= surfaceY + 8)
                {
                    continue;
                }

                int centerY = surfaceY + ctx.HashRange(patch, SaltDepth, 0, rockY - surfaceY);
                int strength = ctx.HashRange(patch, SaltStrength, MinStrength, MaxStrength);
                int steps = ctx.HashRange(patch, SaltSteps, MinSteps, MaxSteps);
                int runnerSeed = ctx.Hash(patch, SaltRunnerSeed);

                TileRunnerChunk.Run(ctx, centerX, centerY, strength, steps, TileID.Sand, runnerSeed);
            }
        }
    }
}
