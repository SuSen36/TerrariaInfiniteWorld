using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

public sealed class DirtRockWallRunnerPass : ChunkGenPass
{
    private const int Margin = 10;
    private const ushort RockWall = 59;

    public DirtRockWallRunnerPass()
        : base("Dirt Rock Wall Runner", 0.5f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.CoordinateSeeded)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        RegionalTerrain region = ctx.Region;
        IRegionalPassContext input;
        lock (region.GenerationLock)
        {
            input = region.FeatureInput(ctx, ChunkGenerator.RegionalDirtRockWallRunnerVersion);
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

    internal static void Generate(IRegionalPassContext input)
    {
        TerrainRegionSettings settings = input.Region.Settings;
        Random random = input.Random;
        int surface = input.Region.WorldLayers.Surface;
        for (int attempt = 0; attempt < settings.Width; attempt++)
        {
            int x = random.Next(Margin, settings.Width - Margin);
            int y = random.Next(Margin, surface);
            if (input.Cell(x, y).WallType != WallID.DirtUnsafe) continue;

            double halfStrength = random.Next(2, 6) * 0.5;
            double steps = random.Next(5, 50);
            double cx = x, cy = y;
            double vx = random.Next(-10, 11) * 0.1, vy = random.Next(-10, 11) * 0.1;
            for (double remaining = steps; remaining > 0; remaining--)
            {
                double radius = halfStrength * (remaining / steps);
                int right = Math.Min(settings.Width, (int)(cx + radius));
                int top = Math.Max(0, (int)(cy - radius));
                int bottom = Math.Min(settings.Height, (int)(cy + radius));
                for (int col = Math.Max(0, (int)(cx - radius)); col < right; col++)
                {
                    double dx = Math.Abs(col - cx);
                    for (int row = top; row < bottom; row++)
                    {
                        double limit = halfStrength * (1.0 + random.Next(-10, 11) * 0.015);
                        if (dx + Math.Abs(row - cy) < limit && input.Cell(col, row).WallType == WallID.DirtUnsafe)
                            input.Cell(col, row, true).WallType = RockWall;
                    }
                }
                cx += vx;
                cy += vy;
                vx = Math.Clamp(vx + random.Next(-10, 11) * 0.05, -1, 1);
                vy = Math.Clamp(vy + random.Next(-10, 11) * 0.05, -1, 1);
            }
        }
    }
}
