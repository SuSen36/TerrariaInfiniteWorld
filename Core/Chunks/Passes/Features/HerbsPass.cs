using System;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

public sealed class HerbsPass : ChunkGenPass
{
    private const int MaxHerbsNearby = 5;

    public HerbsPass()
        : base("Herbs", 0.6f,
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
            input = region.FeatureInput(ctx, ChunkGenerator.RegionalHerbsVersion);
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
        double attempts = settings.Width * 1.7;
        if (settings.Remix) attempts *= 5;
        int radius = (int)(15 * (settings.Width / 4200.0));
        int bottom = settings.Height - 20;
        for (int i = 0; i < attempts; i++)
        {
            int x = random.Next(20, settings.Width - 20);
            int y;
            if (settings.Remix) y = random.Next(20, bottom);
            else if (random.Next(40) == 0) y = random.Next((rock + settings.Height) / 2, bottom);
            else if (random.Next(10) != 0) y = random.Next(surface, bottom);
            else y = random.Next(20, bottom);
            while (y < bottom && !input.Cell(x, y).HasTile) y++;
            ref readonly TileSnapshot ground = ref input.Cell(x, y);
            ref readonly TileSnapshot air = ref input.Cell(x, y - 1);
            if (!ground.HasTile || ground.Inactive || ground.HalfBlock || ground.Slope != 0 || air.HasTile || air.LiquidAmount > 0) continue;
            int style = ground.TileType switch
            {
                2 or 109 => 0, 60 => 1, 0 or 59 => 2, 23 or 661 or 25 or 203 or 199 or 662 => 3,
                53 or 116 when x >= RegionalTerrain.BeachDistance && x <= settings.Width - RegionalTerrain.BeachDistance => 4,
                57 or 633 => 5, 147 or 163 or 164 or 161 or 200 => 6, _ => -1
            };
            if (style < 0) continue;
            int count = 0;
            int right = Math.Min(settings.Width - 4, x + radius);
            int top = Math.Max(4, y - radius), end = Math.Min(settings.Height - 4, y + radius) + 1;
            for (int col = Math.Max(4, x - radius); col <= right && count < MaxHerbsNearby; col++)
            for (int row = top; row < end && count < MaxHerbsNearby;)
            {
                ReadOnlySpan<TileSnapshot> column = input.ReadStoneColumn(col, row, end - row);
                foreach (ref readonly TileSnapshot tile in column)
                {
                    if (tile.TileType is < 82 or > 84) continue;
                    count++;
                    if (count == MaxHerbsNearby) break;
                }
                row += column.Length;
            }
            if (count == MaxHerbsNearby) continue;
            ref TileSnapshot herb = ref input.Cell(x, y - 1, true);
            herb.TileType = 82;
            herb.HasTile = true;
            herb.FrameX = (short)(18 * style);
            herb.FrameY = 0;
        }
    }
}
