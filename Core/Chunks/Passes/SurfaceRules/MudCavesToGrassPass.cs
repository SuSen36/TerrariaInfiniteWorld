using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Shared;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

public sealed class MudCavesToGrassPass : ChunkGenPass
{
    public MudCavesToGrassPass(bool regional = false)
        : base("Mud Caves To Grass", 0.8f,
            category: regional ? PassCategory.TerrainShape : PassCategory.BiomeMaterial,
            readScope: regional ? PassReadScope.TargetPlusLocalNeighbor : PassReadScope.TargetChunkOnly,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: regional ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (ctx.Chunk.GeneratorVersion >= ChunkGenerator.RegionalMudGrassVersion)
            ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyMudCavesToGrass(ctx);
        else ApplyLegacy(ctx);
    }

    private static void ApplyLegacy(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;

        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                TileSnapshot tile = ctx.Chunk[x, y];
                if (!tile.HasTile || tile.TileType != TileID.Mud)
                {
                    continue;
                }

                GrassSpreadChunk.Spread(ctx, x, y, TileID.Mud, TileID.JungleGrass);
            }
        }
    }
}
