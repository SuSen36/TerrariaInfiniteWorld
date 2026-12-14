using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

public sealed class GemsInIceBiomePass : ChunkGenPass
{
    private const ushort GemTile = 178;
    private const double AttemptDensity = 0.25;
    private const int MinReach = 1;
    private const int ReachEnd = 4;
    private const int StyleRollCount = 12;

    public GemsInIceBiomePass()
        : base("Gems In Ice Biome", 0.5f,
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
            input = (ILateGrowthContext)region.FeatureInput(ctx, ChunkGenerator.RegionalGemsInIceBiomeVersion);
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
        RegionalTerrain region = input.Region;
        RegionalTerrain.RegionalSnow snow = region.Snow;
        Random random = input.Random;
        double attemptLimit = region.Settings.Width * AttemptDensity;
        for (int attempt = 0; attempt < attemptLimit; attempt++)
        {
            int y = random.Next(snow.GemMinY, snow.GemEndY);
            (int left, int right) = snow.Row(y);
            int x = random.Next(left, right);
            if (input.Cell(x, y) is not { HasTile: true, TileType: TileID.SnowBlock or TileID.IceBlock or TileID.BreakableIce or TileID.Slush })
                continue;

            int minX = x - random.Next(MinReach, ReachEnd);
            int maxX = x + random.Next(MinReach, ReachEnd);
            int minY = y - random.Next(MinReach, ReachEnd);
            int maxY = y + random.Next(MinReach, ReachEnd);
            int style = random.Next(StyleRollCount) switch { < 3 => 0, < 6 => 1, < 8 => 2, < 10 => 3, 10 => 4, _ => 5 };
            for (int col = minX; col < maxX; col++)
            for (int row = minY; row < maxY;)
            {
                // 列片段引用当前层图格，后续候选能读到前一次摆放和刷帧的结果。
                ReadOnlySpan<TileSnapshot> column = input.ReadStoneColumn(col, row, maxY - row);
                for (int offset = 0; offset < column.Length; offset++)
                    if (!column[offset].HasTile) input.PlaceLateGrowth((col, row + offset), GemTile, style);
                row += column.Length;
            }
        }
    }
}
