using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

public sealed class WeedsPass : ChunkGenPass
{
    private const int PumpkinMargin = 40;
    private const int PumpkinTop = 50;

    public WeedsPass()
        : base("Weeds", 0.5f,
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
            input = (ILateGrowthContext)region.FeatureInput(ctx, ChunkGenerator.RegionalWeedsVersion);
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
        if (settings.Halloween)
        {
            Random random = input.Random;
            int surface = input.Region.WorldLayers.Surface;
            for (int x = PumpkinMargin; x < settings.Width - PumpkinMargin; x++)
            for (int y = PumpkinTop; y < surface; y++)
            {
                if (input.Cell(x, y) is not { HasTile: true, TileType: TileID.Grass } || random.Next(15) != 0) continue;
                input.PlacePumpkin(x, y - 1);
                int growth = random.Next(5);
                for (int step = 0; step < growth; step++) input.GrowPumpkin(x, y - 1, TileID.Pumpkins);
            }
        }

        // 列片段直接引用当前层。放置和刷帧后，下一行仍能读到刚改过的植被。
        for (int x = 0; x < settings.Width; x++)
        for (int y = 1; y < settings.Height;)
        {
            ReadOnlySpan<TileSnapshot> column = input.ReadStoneColumn(x, y, settings.Height - y);
            for (int index = 0; index < column.Length; index++)
            {
                ref readonly TileSnapshot ground = ref column[index];
                if (!ground.HasTile || ground.Inactive) continue;
                ushort plant = ground.TileType switch { 2 => 3, 23 => 24, 199 => 201, 633 => 637, _ => 0 };
                int above = y + index - 1;
                if (plant == 0 || input.Cell(x, above).HasTile) continue;
                input.PlaceGroundPlant((x, above), plant);
                if (plant != 3) continue;
                ref TileSnapshot target = ref input.Cell(x, above, true);
                target.TileColor = ground.TileColor;
                target.FullbrightBlock = ground.FullbrightBlock;
                target.InvisibleBlock = ground.InvisibleBlock;
            }
            y += column.Length;
        }
    }
}
