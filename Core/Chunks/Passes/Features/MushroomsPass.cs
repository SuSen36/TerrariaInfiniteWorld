using System;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

public sealed class MushroomsPass : ChunkGenPass
{
    public MushroomsPass()
        : base("Mushrooms", 0.6f,
            category: PassCategory.SurfaceDecoration,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.VanillaSequential)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        RegionalTerrain region = ctx.Region;
        IRegionalPassContext input;
        lock (region.GenerationLock)
        {
            input = region.FeatureInput(ctx, ChunkGenerator.RegionalMushroomsVersion);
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
        (int surface, int rock) = input.Region.WorldLayers;
        int count = (int)(settings.Width * 0.002) * (settings.Remix ? 9 : 1);
        for (int attempt = 0; attempt < count; attempt++)
        {
            int x = random.Next(20, settings.Width - 20);
            int width = random.Next(4, 10), height = random.Next(15, 30);
            int y = 1;
            if (settings.Remix)
            {
                width = random.Next(8, 17);
                height = random.Next(8, 17);
                y = random.Next(rock, settings.Height - 350);
                if (!input.Cell(x, y).HasTile) continue;
            }
            else
            {
                while (y < surface - 1 && !input.Cell(x, y).HasTile) y++;
                if (y >= surface - 1) continue;
            }
            if (y < height) continue;
            int right = Math.Min(x + width, settings.Width - 9);
            int end = Math.Min(y + height, settings.Height - 9);
            for (int col = Math.Max(10, x - width); col < right; col++)
            for (int row = y - height; row < end;)
            {
                ReadOnlySpan<TileSnapshot> column = input.ReadStoneColumn(col, row, end - row);
                for (int offset = 0; offset < column.Length; offset++)
                {
                    ushort type = column[offset].TileType;
                    if (type is 3 or 24 or 201) input.Cell(col, row + offset, true).FrameX = (short)(type == 201 ? 270 : 144);
                }
                row += column.Length;
            }
        }
    }
}
