using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

public sealed class RandomGemsPass : ChunkGenPass
{
    private const int SideMargin = 20;
    private const int BottomMargin = 300;
    private const ushort GemTile = 178;
    private const int AmberStyle = 6;

    public RandomGemsPass()
        : base("Random Gems", 0.5f,
            category: PassCategory.ResourceAndObject,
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
            input = (ILateGrowthContext)region.FeatureInput(ctx, ChunkGenerator.RegionalRandomGemsVersion);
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
        (int surface, int rock) = input.Region.WorldLayers;
        Random random = input.Random;
        int right = settings.Width - SideMargin;
        int bottom = settings.Height - BottomMargin;

        for (int attempt = 0; attempt < settings.Width; attempt++)
        {
            int x = random.Next(SideMargin, right);
            int y = random.Next(rock, bottom);
            TileSnapshot tile = input.Cell(x, y);
            if (tile.HasTile || tile.LiquidType == LiquidID.Lava || tile.WallType == 27 || settings.StructureRules.IsDungeonWall(tile.WallType)) continue;

            int roll = random.Next(12);
            int style = roll switch { < 3 => 0, < 6 => 1, < 8 => 2, < 10 => 3, 10 => 4, _ => 5 };
            input.PlaceLateGrowth((x, y), GemTile, style);
        }

        for (int attempt = 0; attempt < settings.Width; attempt++)
        {
            int x = random.Next(SideMargin, right);
            int y = random.Next(surface, bottom);
            TileSnapshot tile = input.Cell(x, y);
            if (tile.HasTile || tile.LiquidType == LiquidID.Lava || tile.WallType is not (216 or 187)) continue;

            int minX = x - random.Next(1, 4);
            int maxX = x + random.Next(1, 4);
            int minY = y - random.Next(1, 4);
            int maxY = y + random.Next(1, 4);
            for (int col = minX; col < maxX; col++)
            {
                for (int row = minY; row < maxY; row++)
                {
                    if (input.Cell(col, row).HasTile) continue;
                    input.PlaceLateGrowth((col, row), GemTile, AmberStyle);
                }
            }
        }
    }
}
