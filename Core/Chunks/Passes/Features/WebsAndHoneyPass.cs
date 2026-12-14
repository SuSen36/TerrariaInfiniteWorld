using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

public sealed class WebsAndHoneyPass : ChunkGenPass
{
    private const int Margin = 100;

    public WebsAndHoneyPass()
        : base("Webs And Honey", 0.6f,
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
            input = (ILateGrowthContext)region.FeatureInput(ctx, ChunkGenerator.RegionalWebsAndHoneyVersion);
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
        int top = settings.DontStarve ? 50 : input.Region.WorldLayers.Surface;
        int end = settings.Height - Margin;
        for (int x = Margin; x < settings.Width - Margin; x++)
        for (int start = top; start < end;)
        {
            ReadOnlySpan<TileSnapshot> column = input.ReadStoneColumn(x, start, end - start);
            for (int offset = 0; offset < column.Length; offset++)
            {
                ref readonly TileSnapshot tile = ref column[offset];
                int y = start + offset;
                if (tile.WallType == WallID.HiveUnsafe)
                {
                    if (tile.LiquidAmount > 0) input.Cell(x, y, true).LiquidType = (ushort)LiquidID.Honey;
                    if (random.Next(3) == 0) input.PlaceTight(x, y);
                }
                if (tile.WallType != WallID.SpiderUnsafe) continue;
                ref TileSnapshot web = ref input.Cell(x, y, true);
                web.LiquidAmount = 0;
                web.LiquidType = (ushort)LiquidID.Water;
                if (web.HasTile || random.Next(10) == 0) continue;
                int radius = random.Next(2, 5);
                bool supported = false;
                for (int col = x - radius; col <= x + radius && !supported; col++)
                for (int row = y - radius; row <= y + radius; row++)
                {
                    if (!input.DecorationSolid(col, row)) continue;
                    supported = true;
                    break;
                }
                if (!supported) continue;
                if (input.PreparePlantPlacement((x, y), TileID.Cobweb))
                {
                    web.HasTile = true;
                    web.TileType = TileID.Cobweb;
                    input.FrameDecorationSquare(x, y);
                }
                input.FrameDecorationTile(x, y);
            }
            start += column.Length;
        }
    }
}
