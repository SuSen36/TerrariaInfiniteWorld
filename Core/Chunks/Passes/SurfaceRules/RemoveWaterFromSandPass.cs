using System;
using System.Collections.Generic;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

public sealed class RemoveWaterFromSandPass : ChunkGenPass
{
    public RemoveWaterFromSandPass()
        : base("Remove Water From Sand", 0.4f,
            category: PassCategory.LiquidAndPhysics,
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
            IRegionalPassContext input = region.FeatureInput(ctx, ChunkGenerator.RegionalRemoveWaterFromSandVersion);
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
        int top = RegionalTerrain.SandDrainTop;
        int bottom = input.Region.WorldLayers.Surface - 1;
        List<int> wetRows = new();
        foreach (int x in input.Region.SandDrainColumns)
        {
            wetRows.Clear();
            bool drains = false;
            int y = top;
            while (y < bottom)
            {
                ReadOnlySpan<TileSnapshot> column = input.ReadStoneColumn(x, y, bottom - y);
                int offset = 0;
                for (; offset < column.Length && !column[offset].HasTile; offset++)
                {
                    if (column[offset].LiquidAmount != 0) wetRows.Add(y + offset);
                }
                y += offset;
                if (offset == column.Length) continue;

                drains = column[offset].TileType is TileID.Sand or TileID.SandstoneBrick or TileID.Sandstone
                    or TileID.HardenedSand or TileID.DesertFossil or TileID.FossilOre;
                break;
            }

            if (!drains) continue;
            // 保留原来的降序写入，避免回扫上方的干格。
            for (int i = wetRows.Count - 1; i >= 0; i--)
                input.Cell(x, wetRows[i], true).LiquidAmount = 0;
        }
    }
}
