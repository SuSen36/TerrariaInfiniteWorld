using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

public sealed class SunflowersPass : ChunkGenPass
{
    public SunflowersPass()
        : base("Sunflowers", 0.5f,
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
            input = (ILateGrowthContext)region.FeatureInput(ctx, ChunkGenerator.RegionalSunflowersVersion);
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
        Random random = input.Random;
        int surface = input.Region.WorldLayers.Surface;
        for (int attempt = 0; attempt < settings.Width * 0.002; attempt++)
        {
            int center = random.Next(settings.Width);
            int left = Math.Max(0, center - random.Next(10) - 7);
            int right = Math.Min(settings.Width - 1, center + random.Next(10) + 7);
            for (int x = left; x < right; x++)
            for (int y = 1; y < surface - 1; y++)
            {
                ref readonly TileSnapshot ground = ref input.Cell(x, y);
                if (!ground.HasTile) continue;
                if (ground.TileType == TileID.Grass && !input.Cell(x, y - 1).HasTile) Place(input, (x, y - 1));
                break;
            }
        }
    }

    internal static void Place(ILateGrowthContext input, (int X, int Y) anchor)
    {
        (int x, int y) = anchor;
        if (input.PreparePlantPlacement(anchor, TileID.Sunflower))
        {
            bool valid = true;
            for (int col = x; col <= x + 1; col++)
            {
                ref readonly TileSnapshot floor = ref input.Cell(col, y + 1);
                valid &= floor.HasTile && !floor.Inactive && !floor.HalfBlock && floor.Slope == 0 && floor.TileType is 2 or 109;
                for (int row = y - 3; row <= y; row++)
                    valid &= !input.Cell(col, row).HasTile && input.Cell(col, row).WallType == 0;
            }
            if (valid)
            {
                int head = input.Random.Next(3);
                for (int col = 0; col < 2; col++)
                for (int row = 0; row < 4; row++)
                {
                    int style = input.Random.Next(3);
                    ref TileSnapshot tile = ref input.Cell(x + col, y - 3 + row, true);
                    tile.TileType = TileID.Sunflower;
                    tile.HasTile = true;
                    tile.FrameX = (short)(18 * col + 36 * (row < 2 ? head : style));
                    tile.FrameY = (short)(18 * row);
                }
            }
            input.FrameDecorationSquare(x, y);
            if (input.Cell(x, y).HasTile) input.FrameDecorationSquare(x, y);
        }
    }
}
