using System;
using System.Linq;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private readonly int _surfaceLow, _surfaceHigh, _rockHigh;
    private readonly Lazy<ILookup<ChunkCoord, (int X, int Y)>> _rocksInDirt;

    internal void ApplyRocksInDirt(ChunkGenContext ctx)
    {
        int start = ChunkGeometry.FloorMod(ctx.ChunkStartX, Settings.Width);
        ChunkCoord owner = ctx.Geometry.GetChunkCoord(start, ctx.ChunkStartY);
        foreach ((int column, int row) in _rocksInDirt.Value[owner])
        {
            int x = column - start;
            int y = row - ctx.ChunkStartY;
            TileSnapshot tile = ctx.Chunk[x, y];
            // 该前缀只生成泥、石、沙。地表以上的沙受保护，空气也保留底层材料。
            if (tile.TileType == TileID.Dirt || (tile.TileType == Sand && row >= _worldSurface))
            {
                tile.TileType = TileID.Stone;
                ctx.Chunk[x, y] = tile;
            }
        }
    }

    private ILookup<ChunkCoord, (int X, int Y)> BuildRocksInDirt()
    {
        Random random = new(_regionSeed);
        RegionalTileRunner runner = new(Settings, random);
        SurfaceTileReader tiles = new(this, includeMountains: true);
        ChunkGeometry geometry = new();
        double area = (double)Settings.Width * Settings.Height;
        for (int i = 0; i < area * 0.00015; i++)
        {
            int x = random.Next(Settings.Width);
            int y = random.Next(_surfaceLow + 1);
            runner.Run((x, y), (random.Next(4, 15), random.Next(5, 40), 0, 0));
        }
        for (int i = 0; i < area * 0.0002; i++)
        {
            int x = random.Next(Settings.Width);
            int y = random.Next(_surfaceLow, _surfaceHigh + 1);
            // 此步只改类型，判断 active 可以复用前序地形。
            if (!tiles.Read(x, y - 10).Active) y = random.Next(_surfaceLow, _surfaceHigh + 1);
            runner.Run((x, y), (random.Next(4, 10), random.Next(5, 30), 0, 0));
        }
        for (int i = 0; i < area * 0.0045; i++)
        {
            int x = random.Next(Settings.Width);
            int y = random.Next(_surfaceHigh, _rockHigh + 1);
            runner.Run((x, y), (random.Next(2, 7), random.Next(2, 23), 0, 0));
        }
        BlendMaterialFootprintAtRegionEdges(runner.Touched, TileID.Stone);
        return runner.Touched.ToLookup(point => geometry.GetChunkCoord(point.X, point.Y));
    }
}
