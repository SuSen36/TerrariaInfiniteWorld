using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

public sealed class MossGrassPass : ChunkGenPass
{
    private const int Margin = 5;
    private const ushort MossPlant = 184;

    public MossGrassPass()
        : base("Moss Grass", 0.5f,
            category: PassCategory.SurfaceDecoration,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.VanillaSequential)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        RegionalTerrain region = ctx.Region;
        ILateGrowthContext input;
        lock (region.GenerationLock)
        {
            input = (ILateGrowthContext)region.FeatureInput(ctx, ChunkGenerator.RegionalMossGrassVersion);
            if (!input.Published)
            {
                Generate(input);
                input.Publish();
            }
        }

        foreach ((int index, TileSnapshot tile) in input.ChangesFor(ctx.RegionOwner))
            ctx.Chunk.SetTileWithoutDirty(index / ctx.Geometry.Height, index % ctx.Geometry.Height, tile);
        input.ProjectWater(ctx);
    }

    internal static void Generate(ILateGrowthContext input)
    {
        TerrainRegionSettings settings = input.Region.Settings;
        int right = settings.Width - Margin, bottom = settings.Height - Margin;
        foreach ((long globalX, ulong[]?[] groups) in input.Region.LateIndex.Columns)
        {
            int x = ChunkGeometry.FloorMod(globalX, settings.Width);
            if (x < Margin || x >= right) continue;
            foreach (int y in RegionalTerrain.LatePassIndex.Rows(groups[RegionalTerrain.LatePassIndex.MossGroup]))
            {
                if (y >= bottom) break;
                if (y < Margin || !input.Cell(x, y).HasTile) continue;
                if (!input.Cell(x - 1, y).HasTile) input.PlaceLateGrowth((x - 1, y), MossPlant, 0);
                if (!input.Cell(x + 1, y).HasTile) input.PlaceLateGrowth((x + 1, y), MossPlant, 0);
                if (!input.Cell(x, y - 1).HasTile) input.PlaceLateGrowth((x, y - 1), MossPlant, 0);
                if (!input.Cell(x, y + 1).HasTile) input.PlaceLateGrowth((x, y + 1), MossPlant, 0);
            }
        }
    }
}
