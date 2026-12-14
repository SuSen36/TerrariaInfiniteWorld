using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Shared;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>按区域地形的三段高度范围生成石块。</summary>
public sealed class RocksInDirtPass : ChunkGenPass
{
    public RocksInDirtPass()
        : base("Rocks In Dirt", 0.9f,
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
        foreach ((int column, int row) in ctx.Region.RocksInDirt.Value[owner])
        {
            int x = column - start;
            int y = ctx.LocalY(row);
            TileSnapshot tile = ctx.Chunk[x, y];
            // 该前缀只生成泥、石、沙。地表以上的沙受保护，空气也保留底层材料。
            if (tile.TileType == TileID.Dirt || (tile.TileType == TileID.Sand && row >= ctx.Region.WorldLayers.Surface))
            {
                tile.TileType = TileID.Stone;
                ctx.Chunk[x, y] = tile;
            }
        }
    }

    internal static MaterialFootprint BuildPlan(RegionalTerrain region, int seed)
    {
        TerrainRegionSettings settings = region.Settings;
        Random random = new(seed);
        MaterialFootprint hits = new(settings);
        RegionalTerrain.RegionalTileRunner runner = new(settings, random, (x, y, _) => hits.Add(x, y));
        RegionalTerrain.SurfaceTileReader tiles = new(region, includeMountains: true);
        double area = (double)settings.Width * settings.Height;
        for (int i = 0; i < area * 0.00015; i++)
        {
            int x = random.Next(settings.Width);
            int y = random.Next((int)region.TerrainPassLayers.SurfaceLow + 1);
            runner.Run((x, y), (random.Next(4, 15), random.Next(5, 40), 0, 0));
        }
        for (int i = 0; i < area * 0.0002; i++)
        {
            int x = random.Next(settings.Width);
            int y = random.Next((int)region.TerrainPassLayers.SurfaceLow, (int)region.TerrainPassLayers.SurfaceHigh + 1);
            // 此步只改类型，判断 active 可以复用前序地形。
            if (!tiles.Read(x, y - 10).Active) y = random.Next((int)region.TerrainPassLayers.SurfaceLow, (int)region.TerrainPassLayers.SurfaceHigh + 1);
            runner.Run((x, y), (random.Next(4, 10), random.Next(5, 30), 0, 0));
        }
        for (int i = 0; i < area * 0.0045; i++)
        {
            int x = random.Next(settings.Width);
            int y = random.Next((int)region.TerrainPassLayers.SurfaceHigh, (int)region.TerrainPassLayers.RockHigh + 1);
            runner.Run((x, y), (random.Next(2, 7), random.Next(2, 23), 0, 0));
        }
        hits.BlendEdges(region, TileID.Stone);
        return hits;
    }
}
