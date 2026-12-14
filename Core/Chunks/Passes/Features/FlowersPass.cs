using System;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

public sealed class FlowersPass : ChunkGenPass
{
    public FlowersPass()
        : base("Flowers", 0.7f,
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
            input = (ILateGrowthContext)region.FeatureInput(ctx, ChunkGenerator.RegionalFlowersVersion);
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
        (int surface, int rock) = input.Region.WorldLayers;
        ReadOnlySpan<bool> solid = input.GrowthSolidity;
        (int X, int Y) log = input.Region.InitialFallenLog;
        int count = (int)(settings.Width * 0.004) * (settings.Remix ? 6 : 1);
        for (int attempt = 0; attempt < count; attempt++)
        {
            int x = random.Next(100, settings.Width - 100);
            int width = random.Next(15, 30), height = random.Next(15, 30);
            int y = height;
            if (settings.Remix)
            {
                width = random.Next(15, 45);
                height = random.Next(15, 45);
                y = random.Next(rock, settings.Height - 350);
            }
            else
            {
                int end = surface - height - 1;
                while (y < end && !input.Cell(x, y).HasTile) y++;
                if (y >= end) continue;
            }
            if (log.X >= 0)
            {
                x = log.X;
                y = log.Y;
                log.X = -1;
            }
            int style = 21 + 3 * random.Next(8);
            for (int col = x - width; col < x + width; col++)
            for (int row = y - height; row < y + height; row++)
            {
                ref readonly TileSnapshot tile = ref input.Cell(col, row);
                if (tile.TileType == 488 || solid[tile.TileType]) continue;
                if (tile.TileType == 3)
                {
                    ref TileSnapshot flower = ref input.Cell(col, row, true);
                    flower.FrameX = (short)((style + random.Next(3)) * 18);
                    if (random.Next(3) != 0) flower.TileType = 73;
                    continue;
                }
                ref readonly TileSnapshot ground = ref input.Cell(col, row + 1);
                bool replaceable = !tile.HasTile || tile.TileType is 185 or 186 or 187 || tile.TileType == 5 && col < settings.Width * 0.48 || col > settings.Width * 0.52;
                if (!replaceable || ground.WallType != 0 || ground.TileType != 2 && (tile.HasTile || !OreOrStone(ground.TileType))) continue;
                if (OreOrStone(ground.TileType))
                {
                    input.Cell(col, row + 1, true).TileType = 2;
                    if (OreOrStone(input.Cell(col, row + 2).TileType)) input.Cell(col, row + 2, true).TileType = 2;
                }
                input.KillDecorationTile(col, row);
                if (random.Next(2) == 0)
                {
                    ref TileSnapshot floor = ref input.Cell(col, row + 1, true);
                    floor.Slope = 0;
                    floor.HalfBlock = false;
                }
                input.PlaceGroundPlant((col, row), 3);
                if (input.Cell(col, row) is { HasTile: true, TileType: 3 })
                {
                    ref TileSnapshot flower = ref input.Cell(col, row, true);
                    flower.FrameX = (short)((style + random.Next(3)) * 18);
                    if (random.Next(3) != 0) flower.TileType = 73;
                }
                if (OreOrStone(input.Cell(col, row + 2).TileType)) input.Cell(col, row + 2, true).TileType = 0;
            }
        }
        input.Region.RemainingLog = log;
        bool OreOrStone(ushort type) => type is 1 or 40 || settings.StructureRules.IsOre(type);
    }
}
