using System;
using System.Drawing;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

public sealed class AltarsPass : ChunkGenPass
{
    private const int AttemptLimit = 10000;
    private const int ShimmerRadius = 150;

    public AltarsPass()
        : base("Altars", 0.7f,
            category: PassCategory.TerrainShape,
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
            input = region.FeatureInput(ctx, ChunkGenerator.RegionalAltarsVersion);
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
        RegionalTerrain region = input.Region;
        TerrainRegionSettings settings = region.Settings;
        Random random = input.Random;
        int width = settings.Width, height = settings.Height;
        (int surface, int rock) = region.WorldLayers;
        int count = (int)((long)width * height * 3.3e-6) * (settings.Remix ? 3 : 1);
        int minY = (2 * surface + rock) / 3;
        int maxY = (rock + 2 * (height - 350)) / 3;
        double oceanLevel = (surface + rock) * 0.5 + 40;
        Point shimmer = region.ShimmerOrigin;
        for (int altar = 0; altar < count; altar++)
        for (int attempt = 0; attempt < AttemptLimit; attempt++)
        {
            int x, y;
            do
            {
                do x = random.Next(281, width - 283);
                while (x > width * 0.45 && x < width * 0.55);
                y = random.Next(minY, maxY);
                if (settings.Remix) y = random.Next(100, (int)(height * 0.9));
            } while (y <= oceanLevel && (x < RegionalTerrain.BeachDistance || x > width - RegionalTerrain.BeachDistance) ||
                (long)(x - shimmer.X) * (x - shimmer.X) + (long)(y - shimmer.Y) * (y - shimmer.Y) < ShimmerRadius * ShimmerRadius);
            ref readonly TileSnapshot anchor = ref input.Cell(x, y);
            if (!anchor.HasTile && input.Cell(x, y + 1).HasTile)
            {
                bool nearby = false;
                for (int col = x - 3; col <= x + 3 && !nearby; col++)
                for (int row = y - 3; row <= y + 3 && !nearby; row++)
                    nearby = input.Cell(col, row) is { HasTile: true, TileType: TileID.DemonAltar };
                bool crimson = settings.Drunk || settings.BothEvils ? settings.CrimsonLeft == (x < width / 2) : settings.Crimson;
                if (!nearby) Place(input, (x, y, crimson ? 1 : 0));
            }
            if (anchor.TileType == TileID.DemonAltar) break;
        }
    }

    // 神庙沿用负样式，支撑规则和图帧与普通祭坛共用。
    internal static void Place(IRegionalPassContext input, (int X, int Y, int Style) origin)
    {
        (int x, int y, int style) = origin;
        TerrainRegionSettings settings = input.Region.Settings;
        bool valid = x >= 5 && x <= settings.Width - 5 && y >= 5 && y <= settings.Height - 5;
        for (int col = x - 1; col <= x + 1 && valid; col++)
        {
            ref readonly TileSnapshot support = ref input.Cell(col, y + 1);
            bool platform = support.TileType is 19 or 427 or (>= 435 and <= 439);
            valid = !input.Cell(col, y - 1).HasTile && !input.Cell(col, y).HasTile && support.HasTile && !support.Inactive &&
                !support.HalfBlock && RegionalTerrain.IsJunglePassSolid(support.TileType) && (support.Slope == 0 || platform && support.Slope <= 2) &&
                (style < 0 || support.TileType is not (138 or 484 or 664 or 665));
        }
        if (valid)
        {
            for (int col = x - 1; col <= x + 1; col++)
                for (int row = y - 1; row <= y; row++)
                {
                    ref TileSnapshot tile = ref input.Cell(col, row, true);
                    tile.HasTile = true;
                    tile.TileType = style < 0 ? (ushort)237 : (ushort)26;
                    tile.FrameX = (short)((style > 0 ? 54 : 0) + (col - x + 1) * 18);
                    tile.FrameY = (short)((row - y + 1) * 18);
                }
        }
    }
}
