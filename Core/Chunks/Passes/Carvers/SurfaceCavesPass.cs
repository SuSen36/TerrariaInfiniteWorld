using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Carvers;

/// <summary>按区域重放地表洞穴与地下分支，只写本区块的命中。</summary>
public sealed class SurfaceCavesPass : ChunkGenPass
{
    private const int BeachPadding = 20;
    private const int TunnelBottomPadding = 400;
    private const double ReferenceWidth = 4200.0;
    private const double TunnelsPerReferenceWidth = 5.0;

    private static readonly (double Density, double Left, double Right)[] SurfaceStages =
    [
        (0.002, 0.45, 0.55), (0.0007, 0.43, 0.5700000000000001),
        (0.0003, 0.4, 0.6), (0.0004, 0.4, 0.6)
    ];

    public SurfaceCavesPass(bool earlyTerrain = false)
        : base("Surface Caves", 1.5f,
            category: earlyTerrain ? PassCategory.TerrainShape : PassCategory.CaveAndCarving,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.VanillaSequential)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        int start = ctx.RegionStartX;
        ChunkCoord owner = ctx.RegionOwner;
        ChunkData chunk = ctx.Chunk;
        TileSnapshot[] tiles = chunk.GenerationTiles;
        int stride = chunk.Width;
        foreach (((int column, int row), SurfaceCut cut) in ctx.Region.SurfaceCaves[owner])
        {
            int index = ctx.LocalY(row) * stride + column - start;
            ref TileSnapshot tile = ref tiles[index];
            if (cut == SurfaceCut.Runner && tile.TileType == TileID.Sand) continue;
            tile.HasTile = false;
            if (cut == SurfaceCut.WetTunnel) tile.LiquidAmount = byte.MaxValue;
            chunk.Dirty = true;
        }
    }

    internal static ILookup<ChunkCoord, KeyValuePair<(int X, int Y), SurfaceCut>> BuildPlan(RegionalTerrain region, int seed)
    {
        TerrainRegionSettings settings = region.Settings;
        int width = settings.Width, height = settings.Height;
        int leftBeach = settings.LeftBeach + BeachPadding, rightBeach = settings.RightBeach - BeachPadding;
        double surfaceHigh = region.TerrainPassLayers.SurfaceHigh;
        Random random = new(seed);
        SurfaceTileReader terrain = new(region, includeMountains: true);
        Dictionary<(int X, int Y), SurfaceCut> cuts = new();
        RegionalTileRunner runner = new(settings, random, (x, y, _) => cuts.TryAdd((x, y), SurfaceCut.Runner));
        for (int stage = 0; stage < SurfaceStages.Length; stage++)
        {
            (double density, double left, double right) = SurfaceStages[stage];
            int attempts = (int)(width * density);
            if (settings.Remix && stage < 3) attempts *= 3;
            double excludedLeft = width * left, excludedRight = width * right;
            for (int i = 0; i < attempts; i++) RunFromSurface(stage, (excludedLeft, excludedRight));
        }

        int bottom = height - TunnelBottomPadding;
        int top = Math.Min(region.WorldLayers.Rock, bottom - 1);
        double tunnelCount = TunnelsPerReferenceWidth * (width / ReferenceWidth);
        for (int i = 0; i < tunnelCount; i++)
        {
            int x = random.Next(HoleReplay.BeachAvoidance, width - HoleReplay.BeachAvoidance);
            int y = random.Next(top, bottom);
            Caverer((x, y));
        }
        ChunkGeometry geometry = new();
        return cuts.ToLookup(edit => geometry.GetChunkCoord(edit.Key.X, edit.Key.Y));

        void RunFromSurface(int stage, (double Left, double Right) excluded)
        {
            int x;
            do x = random.Next(width);
            while ((x > excluded.Left && x < excluded.Right) || x < leftBeach || x > rightBeach);

            // 起点读取本轮已有切口。候选列在世界地表线以上，前三个材质Pass保留该带的沙。
            byte[]? small = region.SmallHoleColumns[x], dirt = region.DirtLayerCaveColumns[x], rock = region.RockLayerCaveColumns[x];
            for (int y = 0; y < surfaceHigh; y++)
            {
                (bool active, bool sand) = terrain.Read(x, y);
                if (!active) continue;
                if (!sand)
                {
                    int index = y / 4, mask = 3 << ((y & 3) * 2);
                    int hit = (small?[index] ?? 0) | (dirt?[index] ?? 0) | (rock?[index] ?? 0);
                    if ((hit & mask) != 0 || cuts.ContainsKey((x, y))) continue;
                }
                switch (stage)
                {
                    case 0:
                        runner.Run((x, y), (random.Next(3, 6), random.Next(5, 50), random.Next(-10, 11) * 0.1, 1.0));
                        break;
                    case 1:
                        runner.Run((x, y), (random.Next(10, 15), random.Next(50, 130), random.Next(-10, 11) * 0.1, 2.0));
                        break;
                    case 2:
                        runner.Run((x, y), (random.Next(12, 25), random.Next(150, 500), random.Next(-10, 11) * 0.1, 4.0));
                        runner.Run((x, y), (random.Next(8, 17), random.Next(60, 200), random.Next(-10, 11) * 0.1, 2.0));
                        runner.Run((x, y), (random.Next(5, 13), random.Next(40, 170), random.Next(-10, 11) * 0.1, 2.0));
                        break;
                    case 3:
                        runner.Run((x, y), (random.Next(7, 12), random.Next(150, 250), 0.0, 1.0), noYChange: true);
                        break;
                }
                break;
            }
        }

        void Caverer((double X, double Y) center)
        {
            bool wet = random.Next(2) == 1;
            int count = wet ? random.Next(15, 30) : random.Next(7, 9);
            double vx = random.Next(100) * 0.01, vy = 1.0 - vx;
            if (random.Next(2) == 0) vx = -vx;
            if (random.Next(2) == 0) vy = -vy;
            for (int i = 0; i < count; i++)
            {
                int steps = wet ? random.Next(5, 15) : random.Next(6, 20);
                int size = wet ? random.Next(2, 6) : random.Next(4, 9);
                center = DigTunnel(center, (vx, vy, steps, size, wet));
                vx = Math.Clamp(vx + random.Next(-20, 21) * 0.1, -1.5, 1.5);
                vy = Math.Clamp(vy + random.Next(-20, 21) * 0.1, -1.5, 1.5);
                if (wet) continue;
                double branchX = random.Next(100) * 0.01, branchY = 1.0 - branchX;
                if (random.Next(2) == 0) branchX = -branchX;
                if (random.Next(2) == 0) branchY = -branchY;
                (double x, double y) = DigTunnel(center, (branchX, branchY, random.Next(30, 50), random.Next(3, 6), false));
                runner.Run(((int)x, (int)y), (random.Next(10, 20), random.Next(5, 10), 0, 0));
            }
        }

        (double X, double Y) DigTunnel((double X, double Y) origin, (double Vx, double Vy, int Steps, int Size, bool Wet) path)
        {
            double radius = path.Size;
            double x = Math.Clamp(origin.X, radius + 1, width - radius - 1);
            double y = Math.Clamp(origin.Y, radius + 1, height - radius - 1);
            double driftX = 0, driftY = 0;
            double minRadius = path.Size * 0.6, maxRadius = path.Size * 2.0;
            SurfaceCut kind = path.Wet ? SurfaceCut.WetTunnel : SurfaceCut.Tunnel;
            for (int step = 0; step < path.Steps; step++)
            {
                double endX = x + radius, endY = y + radius;
                int firstRow = (int)(y - radius);
                for (int col = (int)(x - radius); col <= endX; col++)
                {
                    double distanceX = Math.Abs(col - x);
                    bool inBoundsX = (uint)col < (uint)width;
                    for (int row = firstRow; row <= endY; row++)
                    {
                        // 越界格也消耗一次抽样，否则会改变同一隧道和后续洞穴的轨迹。
                        int jitter = random.Next(-10, 11);
                        if (!inBoundsX || (uint)row >= (uint)height) continue;
                        double limit = radius * (1.0 + jitter * 0.005);
                        if (distanceX + Math.Abs(row - y) >= limit) continue;
                        // 干隧道也可挖沙，但不会清除先前灌入的液体。
                        ref SurfaceCut cut = ref CollectionsMarshal.GetValueRefOrAddDefault(cuts, (col, row), out _);
                        if (cut != SurfaceCut.WetTunnel) cut = kind;
                    }
                }
                radius = Math.Clamp(radius + random.Next(-50, 51) * 0.03, minRadius, maxRadius);
                driftX = Math.Clamp(driftX + random.Next(-20, 21) * 0.01, -1.0, 1.0);
                driftY = Math.Clamp(driftY + random.Next(-20, 21) * 0.01, -1.0, 1.0);
                x += (path.Vx + driftX) * 0.6;
                y += (path.Vy + driftY) * 0.6;
            }
            return (x, y);
        }
    }
}
