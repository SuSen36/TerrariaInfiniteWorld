using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>将区域地表带内首个实块为丛林草的列灌湿。</summary>
public sealed class WetJunglePass : ChunkGenPass
{
    private const int WetDepth = 2;

    public WetJunglePass()
        : base("Wet Jungle", 0.5f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.CoordinateSeeded)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        RegionalTerrain region = ctx.Region;
        lock (region.GenerationLock)
        {
            IRegionalPassContext input = region.FeatureInput(ctx, ChunkGenerator.RegionalWetJungleVersion);
            if (!input.Published)
            {
                Generate(input);
                input.Publish();
            }
            foreach ((int index, TileSnapshot tile) in input.ChangesFor(ctx.RegionOwner))
                ctx.Chunk.SetTileWithoutDirty(index / ctx.Geometry.Height, index % ctx.Geometry.Height, tile);
        }
    }

    internal static void Generate(IRegionalPassContext input)
    {
        int width = input.Region.Settings.Width;
        int top = input.Region.WetJungleTop;
        int bottom = input.Region.WorldLayers.Surface - 1;
        for (int x = 0; x < width && top < bottom; x++)
        {
            int y = top;
            while (y < bottom)
            {
                ReadOnlySpan<TileSnapshot> column = input.ReadStoneColumn(x, y, bottom - y);
                int offset = 0;
                while (offset < column.Length && !column[offset].HasTile) offset++;
                y += offset;
                if (offset == column.Length) continue;

                if (column[offset].TileType == TileID.JungleGrass)
                {
                    for (int row = y - 1; row >= y - WetDepth; row--)
                    {
                        if (input.Cell(x, row).LiquidAmount == byte.MaxValue) continue;
                        input.Cell(x, row, true).LiquidAmount = byte.MaxValue;
                    }
                }
                break;
            }
        }
    }
}
