using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Shared;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>按区域地层高度生成黏土团，并还原首个实块起五格内的黏土。</summary>
public sealed class ClayPass : ChunkGenPass
{
    internal const int SurfaceDepth = 5;
    private const int EdgeMargin = 5;

    public ClayPass()
        : base("Clay", 0.7f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.VanillaSequential)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        int start = ctx.RegionStartX;
        ChunkCoord owner = ctx.RegionOwner;
        (MaterialFootprint footprint, int[] firstActive) = ctx.Region.Clay.Value;
        foreach ((int column, int row) in footprint[owner])
        {
            int x = column - start;
            int y = ctx.LocalY(row);
            TileSnapshot tile = ctx.Chunk[x, y];
            if (tile.TileType != TileID.Dirt && tile.TileType != TileID.Stone) continue;
            int surface = firstActive[column];
            tile.TileType = row >= surface && row < surface + SurfaceDepth ? TileID.Dirt : TileID.ClayBlock;
            ctx.Chunk[x, y] = tile;
        }
    }

    internal static (MaterialFootprint Footprint, int[] FirstActive) BuildPlan(RegionalTerrain region, int seed)
    {
        TerrainRegionSettings settings = region.Settings;
        Random random = new(seed);
        MaterialFootprint hits = new(settings);
        RegionalTerrain.RegionalTileRunner runner = new(settings, random, (x, y, _) => hits.Add(x, y));
        double area = (double)settings.Width * settings.Height;
        for (int i = 0; i < (int)(area * 2e-5); i++)
        {
            int x = random.Next(settings.Width);
            int y = random.Next((int)region.TerrainPassLayers.SurfaceLow);
            runner.Run((x, y), (random.Next(4, 14), random.Next(10, 50), 0, 0));
        }
        if (settings.Remix)
        {
            // 母本在 GenVars.rockLayer 保存地形末列的原始岩层高度。
            int lower = (int)region.Rock[^1] - 25;
            for (int i = 0; i < (int)(area * 7e-5); i++)
            {
                int x = random.Next(settings.Width);
                int y = random.Next(lower, settings.Height - 350);
                runner.Run((x, y), (random.Next(8, 15), random.Next(5, 50), 0, 0));
            }
        }
        else
        {
            for (int i = 0; i < (int)(area * 5e-5); i++)
            {
                int x = random.Next(settings.Width);
                int y = random.Next((int)region.TerrainPassLayers.SurfaceLow, (int)region.TerrainPassLayers.SurfaceHigh + 1);
                runner.Run((x, y), (random.Next(8, 14), random.Next(15, 45), 0, 0));
            }
            for (int i = 0; i < (int)(area * 2e-5); i++)
            {
                int x = random.Next(settings.Width);
                int y = random.Next((int)region.TerrainPassLayers.SurfaceHigh, (int)region.TerrainPassLayers.RockHigh + 1);
                runner.Run((x, y), (random.Next(8, 15), random.Next(5, 50), 0, 0));
            }
        }

        hits.BlendEdges(region, TileID.ClayBlock);

        // 前两项只改类型。仅浅层有命中的列需要从前序地形查询首个实块。
        RegionalTerrain.SurfaceTileReader terrain = new(region, includeMountains: true);
        int[] firstActive = new int[settings.Width];
        Array.Fill(firstActive, settings.Height);
        int stop = region.WorldLayers.Surface - 1;
        for (int x = 0; x < settings.Width; x++)
        {
            if (!hits.HasHitAbove(x, stop + SurfaceDepth - 1)) continue;
            if (settings.ColumnMode != TerrainColumnMode.Continuous &&
                (x < EdgeMargin || x >= settings.Width - EdgeMargin)) continue;
            int y = 1;
            while (y < stop && !terrain.Read(x, y).Active) y++;
            if (y < stop) firstActive[x] = y;
        }
        return (hits, firstActive);
    }
}
