using System;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

public sealed class WaterfallsPass : ChunkGenPass
{
    private const int Margin = 20;

    public WaterfallsPass()
        : base("Waterfalls", 0.5f,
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
            input = region.FeatureInput(ctx, ChunkGenerator.RegionalWaterfallsVersion);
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
        ushort crackedType = input.Region.DungeonState!.Value.CrackedType;
        int right = settings.Width - Margin, end = settings.Height - Margin;
        foreach ((int x, int y) in input.CurrentWetCells(distance: 1))
        {
            if (x < Margin || x >= right || y < Margin || y >= end) continue;
            if (!WaterfallSolid(x, y) || input.Cell(x - 1, y).HasTile || !WaterfallSolid(x, y + 1) || input.Cell(x + 1, y).HasTile) continue;
            int top = y - random.Next(8, 20), bottom = y + random.Next(8, 20);
            bool clear = true;
            for (int row = top; row <= bottom; row++)
            {
                if (!input.Cell(x, row).HalfBlock) continue;
                clear = false;
                break;
            }
            if (input.Cell(x, y).TileType is 75 or 76 && random.Next(10) != 0) clear = false;
            if (clear) PoundWaterfall(x, y);
        }
        foreach ((int x, int y) in input.CurrentWetCells(distance: 2))
        {
            if (x < Margin || x >= right || y < Margin || y >= end) continue;
            if (input.Cell(x, y).TileType is 48 or 232 || !WaterfallSolid(x, y) || !WaterfallSolid(x, y + 1)) continue;
            if (!WaterfallSolid(x + 1, y) && input.Cell(x - 1, y).HalfBlock && input.Cell(x - 2, y).LiquidAmount > 0) PoundWaterfall(x, y);
            if (!WaterfallSolid(x - 1, y) && input.Cell(x + 1, y).HalfBlock && input.Cell(x + 2, y).LiquidAmount > 0) PoundWaterfall(x, y);
        }

        bool WaterfallSolid(int x, int y)
        {
            ref readonly TileSnapshot tile = ref input.Cell(x, y);
            return tile.HasTile && !tile.Inactive && !tile.HalfBlock && tile.Slope == 0 && tile.TileType is not (190 or 191 or 192) &&
                tile.TileType != crackedType && RegionalTerrain.SolidGenerationMaterial(tile.TileType);
        }

        void PoundWaterfall(int x, int y)
        {
            TileSnapshot tile = input.Cell(x, y), above = input.Cell(x, y - 1);
            bool allowed = tile.TileType is not (10 or 30 or 48 or 137 or 138 or 190 or 232 or 380 or 387 or 388 or 476 or 484 or 664 or 665);
            if (above.HasTile)
            {
                ushort type = above.TileType;
                if (type is 21 or 26 or 77 or 88 or 235 or 237 or 441 or 467 or 468 or 470 or 475 or 488 or 597) allowed = false;
                else if (tile.TileType != type && type is 5 or 72 or 583 or 584 or 585 or 586 or 587 or 588 or 589 or 596 or 616 or 634)
                    allowed &= type != 72 && (above.FrameY >= 198 || above.FrameX == 66 && above.FrameY is >= 0 and <= 44 || above.FrameX == 88 && above.FrameY is >= 66 and <= 110);
                else if (type == 323 && tile.TileType != type && above.FrameX is 66 or 220) allowed = false;
                else if (type == 80 && tile.TileType != type && above.FrameX / 18 is 0 or 1 or 4 or 5) allowed = false;
            }
            if (allowed && tile.TileType == 235)
            {
                int left = x - tile.FrameX % 54 / 18;
                for (int col = left; col < left + 3; col++)
                    if (input.Cell(col, y - 1).HasTile && input.Cell(col, y - 1).TileType is 21 or 88 or 441 or 467 or 468 or 470 or 475) allowed = false;
            }
            if (allowed) input.Cell(x, y, true).HalfBlock = !tile.HalfBlock;
        }
    }
}
