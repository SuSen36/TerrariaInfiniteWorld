using System;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

public sealed class JunglePlantsPass : ChunkGenPass
{
    public JunglePlantsPass()
        : base("Jungle Plants", 0.6f,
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
            input = (ILateGrowthContext)region.FeatureInput(ctx, ChunkGenerator.RegionalJunglePlantsVersion);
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
        int bottom = settings.Height - 300;
        for (int i = 0; i < settings.Width * 100; i++)
        {
            int x = random.Next(40, settings.Width / 2 - 40);
            if (settings.DungeonSide < 0) x += settings.Width / 2;
            int y = random.Next(bottom);
            while (y < bottom)
            {
                ReadOnlySpan<TileSnapshot> column = input.ReadStoneColumn(x, y, bottom - y);
                int offset = 0;
                while (offset < column.Length && !column[offset].HasTile) offset++;
                y += offset;
                if (offset < column.Length) break;
            }
            ref readonly TileSnapshot ground = ref input.Cell(x, y);
            if (!ground.HasTile || ground.TileType != 60) continue;
            y--;
            PlaceJunglePlant((x, y), (random.Next(8), 0));
            if (input.Cell(x, y).TileType != 233) PlaceJunglePlant((x, y), (random.Next(12), 1));
        }

        void PlaceJunglePlant((int X, int Y) anchor, (int X, int Y) style)
        {
            (int x, int y) = anchor;
            int width = style.Y == 0 ? 3 : 2;
            bool valid = x >= 5 && y >= 5 && x <= settings.Width - 5 && y <= settings.Height - 5;
            for (int col = x - 1; valid && col < x - 1 + width; col++)
            {
                valid = input.DecorationSolid(col, y + 1) && input.Cell(col, y + 1).TileType == 60;
                for (int row = y - 1; row <= y; row++)
                {
                    ref readonly TileSnapshot tile = ref input.Cell(col, row);
                    valid &= !tile.HasTile || tile.TileType is 61 or 62 or 655 or 69 or 74 || tile.TileType == 185 && tile.FrameY == 0;
                }
            }
            if (valid)
            {
                for (int col = x - 1; col < x - 1 + width; col++)
                for (int row = y - 1; row <= y; row++)
                {
                    if (!input.Cell(col, row).HasTile) continue;
                    ref TileSnapshot old = ref input.Cell(col, row, true);
                    old.HasTile = old.HalfBlock = old.InvisibleBlock = old.FullbrightBlock = false;
                    old.FrameX = old.FrameY = -1;
                    old.TileType = old.TileFrameNumber = old.TileColor = 0;
                    old.Inactive = false;
                    input.FrameDecorationSquare(col, row);
                }
                for (int col = 0; col < width; col++)
                for (int row = 0; row < 2; row++)
                {
                    ref TileSnapshot plant = ref input.Cell(x - 1 + col, y - 1 + row, true);
                    plant.HasTile = true;
                    plant.TileType = 233;
                    plant.FrameX = (short)(18 * (width * style.X + col));
                    plant.FrameY = (short)(36 * style.Y + 18 * row);
                }
            }
        }
    }
}
