using System;
using Terraria.ID;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 发光蘑菇与丛林植物。对应原版 "Glowing Mushrooms and Jungle Plants"（AddGenPasses 第 82 项，WorldGen.cs:15577）。
///
/// 原版逐格：
///   该格是蘑菇草(70) 且位于地表以下、上方为空 → 连续尝试 GrowTree 最多三次，
///   仍长不出来才在正上方放 71（发光蘑菇）；
///   该格是丛林草(60) 且上方为空 → 在正上方放 61（丛林植物）。
///
/// 无限世界：直接遍历本 chunk；GrowTree 的「长成大树」由 PlantingTreesPass 负责，
/// 这里只承担「长不出树时补一株发光蘑菇」的收尾语义，因此直接尝试放 71。
/// </summary>
public sealed class GlowingMushroomsPass : ChunkGenPass
{
    private const ushort GlowingMushroomTile = 71;
    private const ushort JunglePlantTile = 61;

    private readonly int _regionalVersion;

    public GlowingMushroomsPass() : this(0)
    {
    }

    internal GlowingMushroomsPass(int regionalVersion)
        : base("Glowing Mushrooms and Jungle Plants", 0.5f,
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
        int surfaceBase = (int)ctx.WorldSurfaceBase;

        for (int x = 0; x < width; x++)
        {
            for (int y = 1; y < height; y++)
            {
                TileSnapshot tile = ctx.Chunk[x, y];
                if (!tile.HasTile)
                {
                    continue;
                }

                TileSnapshot above = ctx.Chunk[x, y - 1];
                if (above.HasTile)
                {
                    continue;
                }

                int globalY = ctx.ChunkStartY + y;

                if (tile.TileType == TileID.MushroomGrass && globalY >= surfaceBase)
                {
                    above.HasTile = true;
                    above.TileType = GlowingMushroomTile;
                    above.FrameX = 0;
                    above.FrameY = 0;
                    ctx.Chunk[x, y - 1] = above;
                    continue;
                }

                if (tile.TileType == TileID.JungleGrass)
                {
                    above.HasTile = true;
                    above.TileType = JunglePlantTile;
                    above.FrameX = 0;
                    above.FrameY = 0;
                    ctx.Chunk[x, y - 1] = above;
                }
            }
        }
    }
}
