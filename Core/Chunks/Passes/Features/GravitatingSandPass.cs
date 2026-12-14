using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>沿地表上方的下落材料查找下方支撑，按 ResetToType 填平空隙。</summary>
public sealed class GravitatingSandPass : ChunkGenPass
{
    public GravitatingSandPass()
        : base("Gravitating Sand", 1.0f,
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
            IRegionalPassContext input = region.FeatureInput(ctx, ChunkGenerator.RegionalGravitatingSandVersion);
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
        (int Top, int Bottom)[] rows = input.FindFallingRows(sandOnly: false);
        TerrainRegionSettings settings = input.Region.Settings;
        for (int x = 0; x < rows.Length; x++)
        {
            int bottom = Math.Min(rows[x].Bottom, input.Region.WorldLayers.Surface - 1);
            int top = Math.Max(1, rows[x].Top);
            for (int y = bottom; y >= top; y--)
            {
                TileSnapshot source = input.Cell(x, y);
                if (!source.HasTile || source.Inactive || !TileID.Sets.Falling[source.TileType] || !RegionalTerrain.SolidGenerationMaterial(source.TileType)) continue;
                int support = y + 1;
                while (support < settings.Height)
                {
                    TileSnapshot tile = input.Cell(x, support);
                    if (tile.HasTile && !tile.Inactive && RegionalTerrain.SolidGenerationMaterial(tile.TileType)) break;
                    support++;
                }
                if (support == settings.Height || support == y + 1) continue;
                // ResetToType 包括源格，清空帧、墙帧、线、液体等元数据，只保留墙类型。
                for (int row = y; row < support; row++)
                {
                    ref TileSnapshot tile = ref input.Cell(x, row, true);
                    tile = new TileSnapshot { TileType = source.TileType, HasTile = true, WallType = tile.WallType };
                }
            }
        }
    }
}
