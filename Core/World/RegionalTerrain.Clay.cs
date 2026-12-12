using System;
using System.Linq;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private const int ClaySurfaceDepth = 5;
    private const int ClayEdgeMargin = 5;
    private readonly Lazy<(ILookup<ChunkCoord, (int X, int Y)> Footprint, int[] FirstActive)> _clay;

    private (ILookup<ChunkCoord, (int X, int Y)> Footprint, int[] FirstActive) BuildClay()
    {
        Random random = new(_regionSeed);
        RegionalTileRunner runner = new(Settings, random);
        double area = (double)Settings.Width * Settings.Height;
        for (int i = 0; i < (int)(area * 2e-5); i++)
        {
            int x = random.Next(Settings.Width);
            int y = random.Next(_surfaceLow);
            runner.Run((x, y), (random.Next(4, 14), random.Next(10, 50), 0, 0));
        }
        if (Settings.Remix)
        {
            // 母本在 GenVars.rockLayer 保存地形末列的原始岩层高度。
            int lower = (int)Rock[^1] - 25;
            for (int i = 0; i < (int)(area * 7e-5); i++)
            {
                int x = random.Next(Settings.Width);
                int y = random.Next(lower, Settings.Height - 350);
                runner.Run((x, y), (random.Next(8, 15), random.Next(5, 50), 0, 0));
            }
        }
        else
        {
            for (int i = 0; i < (int)(area * 5e-5); i++)
            {
                int x = random.Next(Settings.Width);
                int y = random.Next(_surfaceLow, _surfaceHigh + 1);
                runner.Run((x, y), (random.Next(8, 14), random.Next(15, 45), 0, 0));
            }
            for (int i = 0; i < (int)(area * 2e-5); i++)
            {
                int x = random.Next(Settings.Width);
                int y = random.Next(_surfaceHigh, _rockHigh + 1);
                runner.Run((x, y), (random.Next(8, 15), random.Next(5, 50), 0, 0));
            }
        }

        BlendMaterialFootprintAtRegionEdges(runner.Touched, TileID.ClayBlock);

        // 前两项只改类型。仅浅层有命中的列需要从前序地形查询首个实块。
        SurfaceTileReader terrain = new(this, includeMountains: true);
        int[] firstActive = new int[Settings.Width];
        Array.Fill(firstActive, Settings.Height);
        int stop = _worldSurface - 1;
        foreach (int x in runner.Touched.Where(p => p.Y < stop + ClaySurfaceDepth - 1).Select(p => p.X).Distinct())
        {
            if (Settings.ColumnMode != TerrainColumnMode.Continuous &&
                (x < ClayEdgeMargin || x >= Settings.Width - ClayEdgeMargin)) continue;
            int y = 1;
            while (y < stop && !terrain.Read(x, y).Active) y++;
            if (y < stop) firstActive[x] = y;
        }
        ChunkGeometry geometry = new();
        return (runner.Touched.ToLookup(p => geometry.GetChunkCoord(p.X, p.Y)), firstActive);
    }

    internal void ApplyClay(ChunkGenContext ctx)
    {
        int start = ChunkGeometry.FloorMod(ctx.ChunkStartX, Settings.Width);
        ChunkCoord owner = ctx.Geometry.GetChunkCoord(start, ctx.ChunkStartY);
        (ILookup<ChunkCoord, (int X, int Y)> footprint, int[] firstActive) = _clay.Value;
        foreach ((int column, int row) in footprint[owner])
        {
            int x = column - start;
            int y = ctx.LocalY(row);
            TileSnapshot tile = ctx.Chunk[x, y];
            if (tile.TileType != TileID.Dirt && tile.TileType != TileID.Stone) continue;
            int surface = firstActive[column];
            tile.TileType = row >= surface && row < surface + ClaySurfaceDepth ? TileID.Dirt : TileID.ClayBlock;
            ctx.Chunk[x, y] = tile;
        }
    }
}
