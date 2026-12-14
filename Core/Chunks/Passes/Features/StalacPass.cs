using System;
using System.Numerics;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;
using FinalMask = TerrariaInfiniteWorld.Core.World.RegionalTerrain.FinalMask;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

internal interface IStalacContext : ILateGrowthContext
{
    bool TryGetEdit((int X, int Y) point, out TileSnapshot tile);
    bool GrowShimmerTree(ushort treeType, int checkedX, int checkedY);
    bool FramingStructureObjects { set; }
}

public sealed class StalacPass : ChunkGenPass
{
    public StalacPass()
        : base("Stalac", 0.5f,
            category: PassCategory.SurfaceDecoration,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.VanillaSequential)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        RegionalTerrain region = ctx.Region;
        IStalacContext input;
        lock (region.GenerationLock)
        {
            input = (IStalacContext)region.FeatureInput(ctx, ChunkGenerator.RegionalStalacVersion);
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

    internal static void Generate(IStalacContext input)
    {
        TerrainRegionSettings settings = input.Region.Settings;
        Random random = input.Random;
        input.PrepareCoastalFraming();
        input.FramingStructureObjects = true;
        RegionalTerrain.FinalPassIndex index = input.Region.FinalIndex;
        (int surface, int rock) = input.Region.WorldLayers;
        double oceanBottom = (surface + rock) / 2.0 + 40.0;
        bool alwaysTryTree = settings.Anniversary || settings.Drunk;
        for (int x = 20; x < settings.Width - 20; x++)
        {
            bool coast = x < RegionalTerrain.BeachDistance || x > settings.Width - RegionalTerrain.BeachDistance;
            // 空段仍按母本抽样。仅本层已写过的格需要覆盖索引值。
            for (int y = surface; y < settings.Height - 20; y++)
            {
                if ((alwaysTryTree || random.Next(5) == 0) && !Has(FinalMask.Water, (x, y - 1)))
                {
                    ushort tree = (ushort)(583 + random.Next(7));
                    if (Has(FinalMask.Sapling, (x, y)) || Has(FinalMask.GemGround, (x, y)))
                        input.GrowShimmerTree(tree, x, y);
                }
                if (coast && y <= oceanBottom || Has(FinalMask.Active, (x, y)) || random.Next(5) != 0) continue;
                if (Has(FinalMask.Typed, (x, y - 1)) || Has(FinalMask.Typed, (x, y + 1)) || Has(FinalMask.Typed, (x, y)))
                {
                    ref readonly TileSnapshot above = ref input.Cell(x, y - 1);
                    ref readonly TileSnapshot below = ref input.Cell(x, y + 1);
                    if (CanLevel(above.TileType) && !below.HasTile) input.Cell(x, y - 1, true).Slope = 0;
                    if (CanLevel(below.TileType) && !above.HasTile) input.Cell(x, y + 1, true).Slope = 0;
                    input.PlaceTight(x, y);
                }
                else if (!Has(FinalMask.Shimmer, (x, y)))
                {
                    random.Next(2);
                    random.Next(3);
                }
            }

            // 冰格向下移一行，邪恶石向上下各移一行，字边界保留进位。
            ReadOnlySpan<ulong> ice = index.Column(FinalMask.Ice, x);
            ReadOnlySpan<ulong> evil = index.Column(FinalMask.Evil, x);
            for (int word = 0; word * 64 < surface; word++)
            {
                ulong rows = ((ice[word] | evil[word]) << 1) | (evil[word] >> 1);
                if (word > 0) rows |= (ice[word - 1] | evil[word - 1]) >> 63;
                if (word + 1 < evil.Length) rows |= evil[word + 1] << 63;
                for (; rows != 0; rows &= rows - 1)
                {
                    int y = word * 64 + BitOperations.TrailingZeroCount(rows);
                    if (y < 5 || y >= surface) continue;
                    if (input.Cell(x, y - 1).TileType is 147 or 161 && random.Next(5) == 0)
                    {
                        if (!input.Cell(x, y).HasTile && !input.Cell(x, y + 1).HasTile) input.Cell(x, y - 1, true).Slope = 0;
                        input.PlaceTight(x, y);
                    }
                    if (input.Cell(x, y - 1).TileType is 25 or 203 && random.Next(5) == 0)
                    {
                        if (!input.Cell(x, y).HasTile && !input.Cell(x, y + 1).HasTile) input.Cell(x, y - 1, true).Slope = 0;
                        input.PlaceTight(x, y);
                    }
                    if (input.Cell(x, y + 1).TileType is 25 or 203 && random.Next(5) == 0)
                    {
                        if (!input.Cell(x, y).HasTile && !input.Cell(x, y - 1).HasTile) input.Cell(x, y + 1, true).Slope = 0;
                        input.PlaceTight(x, y);
                    }
                }
            }
        }

        bool Has(FinalMask mask, (int X, int Y) point)
        {
            bool edited = input.TryGetEdit(point, out TileSnapshot tile);
            return !edited ? index.Has(mask, point.X, point.Y) : mask switch
            {
                FinalMask.GemGround => tile.HasTile && settings.StructureRules.IsGemTreeGround(tile.TileType),
                FinalMask.Active => tile.HasTile,
                FinalMask.Water => tile.LiquidAmount != 0,
                FinalMask.Typed => tile.TileType != 0,
                FinalMask.Shimmer => tile.LiquidType == LiquidID.Shimmer,
                FinalMask.Sapling => tile.TileType == 590,
                _ => throw new ArgumentOutOfRangeException(nameof(mask))
            };
        }

        bool CanLevel(ushort type) => type is 1 or 147 or 161 or 25 or 203 or 130 or 131 or >= 63 and <= 68 or 566 || settings.DecorationRules.Moss[type];
    }
}
