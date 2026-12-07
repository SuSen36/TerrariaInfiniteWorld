using System;
using System.Collections.Generic;
using System.Linq;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private readonly Lazy<ILookup<ChunkCoord, (int X, int Y)>> _tunnels;

    internal void ApplyTunnels(ChunkGenContext ctx)
    {
        int start = ChunkGeometry.FloorMod(ctx.ChunkStartX, Settings.Width);
        ChunkCoord owner = ctx.Geometry.GetChunkCoord(start, ctx.ChunkStartY);
        foreach ((int column, int row) in _tunnels.Value[owner])
        {
            int x = column - start;
            int y = row - ctx.ChunkStartY;
            TileSnapshot tile = ctx.Chunk[x, y];
            if (tile.TileType != Sand || row >= _worldSurface) tile.TileType = 0;
            tile.HasTile = true;
            tile.LiquidAmount = 0;
            tile.LiquidKind = LiquidKind.None;
            ctx.Chunk[x, y] = tile;
        }
    }

    private ILookup<ChunkCoord, (int X, int Y)> BuildTunnels()
    {
        Random random = new(_regionSeed);
        RegionalTileRunner runner = new(Settings, random);
        ChunkGeometry geometry = new();
        SurfaceTileReader tiles = new(this, runner.Touched);
        int count = (int)(Settings.Width * 0.0015);
        if (Settings.Remix) count = (int)(count * 1.5);
        (int X, int Y)[] samples = new (int, int)[10];
        for (int tunnel = 0; tunnel < Math.Min(count, Settings.TunnelCapacity); tunnel++)
        {
            int x = random.Next(450, Settings.Width - 450);
            if (!Settings.Remix && Settings.Anniversary) x = random.Next((int)(Settings.Width * 0.2), (int)(Settings.Width * 0.8));
            else if (!Settings.Remix)
            {
                while (x > Settings.Width * 0.4 && x < Settings.Width * 0.6) x = random.Next(450, Settings.Width - 450);
            }
            // 母本保留整批十次采样间及重试时的游标高度。
            int y = 0;
            bool reject;
            do
            {
                reject = false;
                for (int i = 0; i < samples.Length; i++)
                {
                    x %= Settings.Width;
                    (bool active, bool isSand) = tiles.Read(x, y);
                    while (!active) (active, isSand) = tiles.Read(x, ++y);
                    reject |= isSand;
                    samples[i] = (x, y - random.Next(11, 16));
                    x += random.Next(5, 11);
                }
            } while (reject);
            _lakeTunnelXs.Add(samples[5].X);
            foreach ((int X, int Y) sample in samples)
            {
                runner.Run(sample, (random.Next(5, 8), random.Next(6, 9), -2.0, -0.3));
                runner.Run(sample, (random.Next(5, 8), random.Next(6, 9), 2.0, -0.3));
            }
        }
        return runner.Touched.ToLookup(point => geometry.GetChunkCoord(point.X, point.Y));

    }
}
