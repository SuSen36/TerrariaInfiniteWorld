using System;
using System.Collections.Generic;
using System.Linq;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>沿地表采样双向隧道，湖泊选址与图格共用同一组中心。</summary>
public sealed class TunnelsPass : ChunkGenPass
{
    private const int SampleCount = 10;
    private const double TunnelDensity = 0.0015;

    public TunnelsPass()
        : base("Tunnels", 0.6f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.VanillaSequential)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        int left = ctx.RegionStartX;
        int surface = ctx.Region.WorldLayers.Surface;
        TileSnapshot[] tiles = ctx.Chunk.GenerationTiles;
        foreach ((int column, int row) in ctx.Region.Tunnels[ctx.RegionOwner])
        {
            int index = ctx.LocalY(row) * ctx.Geometry.Width + column - left;
            ref TileSnapshot tile = ref tiles[index];
            if (tile.TileType != TileID.Sand || row >= surface) tile.TileType = TileID.Dirt;
            tile.HasTile = true;
            tile.LiquidAmount = 0;
            tile.LiquidType = (ushort)LiquidID.Water;
        }
    }

    internal sealed record TunnelPlan(ILookup<ChunkCoord, (int X, int Y)> Tiles, IReadOnlyList<int> Centers);

    internal static TunnelPlan BuildPlan(RegionalTerrain region, int seed)
    {
        TerrainRegionSettings settings = region.Settings;
        Random random = new(seed);
        RegionalTerrain.RegionalTileRunner runner = new(settings, random);
        ChunkGeometry geometry = new();
        RegionalTerrain.SurfaceTileReader tiles = new(region, runner.Touched);
        int count = (int)(settings.Width * TunnelDensity);
        if (settings.Remix) count = (int)(count * 1.5);
        List<int> centers = new();
        (int X, int Y)[] samples = new (int, int)[SampleCount];
        for (int tunnel = 0; tunnel < Math.Min(count, settings.TunnelCapacity); tunnel++)
        {
            int x = random.Next(450, settings.Width - 450);
            if (!settings.Remix && settings.Anniversary) x = random.Next((int)(settings.Width * 0.2), (int)(settings.Width * 0.8));
            else if (!settings.Remix)
            {
                while (x > settings.Width * 0.4 && x < settings.Width * 0.6) x = random.Next(450, settings.Width - 450);
            }
            // 母本保留整批十次采样间及重试时的游标高度。
            int y = 0;
            bool reject;
            do
            {
                reject = false;
                for (int i = 0; i < samples.Length; i++)
                {
                    x %= settings.Width;
                    (bool active, bool isSand) = tiles.Read(x, y);
                    while (!active) (active, isSand) = tiles.Read(x, ++y);
                    reject |= isSand;
                    samples[i] = (x, y - random.Next(11, 16));
                    x += random.Next(5, 11);
                }
            } while (reject);
            centers.Add(samples[SampleCount / 2].X);
            foreach ((int X, int Y) sample in samples)
            {
                runner.Run(sample, (random.Next(5, 8), random.Next(6, 9), -2.0, -0.3));
                runner.Run(sample, (random.Next(5, 8), random.Next(6, 9), 2.0, -0.3));
            }
        }
        return new TunnelPlan(runner.Touched.ToLookup(point => geometry.GetChunkCoord(point.X, point.Y)), centers);
    }
}
