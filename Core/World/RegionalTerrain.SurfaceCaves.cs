using System;
using System.Collections.Generic;
using System.Linq;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private enum SurfaceCut : byte { Runner, Tunnel, WetTunnel }
    private readonly Lazy<ILookup<ChunkCoord, KeyValuePair<(int X, int Y), SurfaceCut>>> _surfaceCaves;

    private ILookup<ChunkCoord, KeyValuePair<(int X, int Y), SurfaceCut>> BuildSurfaceCaves()
    {
        Random random = new(_regionSeed);
        SurfaceTileReader terrain = new(this, includeMountains: true);
        Dictionary<(int X, int Y), SurfaceCut> cuts = new();
        RegionalTileRunner runner = new(Settings, random, (x, y, _) => cuts.TryAdd((x, y), SurfaceCut.Runner));
        (double Density, double Left, double Right)[] stages =
        [
            (0.002, 0.45, 0.55), (0.0007, 0.43, 0.5700000000000001),
            (0.0003, 0.4, 0.6), (0.0004, 0.4, 0.6)
        ];
        for (int stage = 0; stage < stages.Length; stage++)
        {
            (double density, double left, double right) = stages[stage];
            int attempts = (int)(Settings.Width * density);
            if (Settings.Remix && stage < 3) attempts *= 3;
            for (int i = 0; i < attempts; i++) RunFromSurface(stage, (left, right));
        }

        int bottom = Settings.Height - 400;
        int top = Math.Min(_rockLayer, bottom - 1);
        double tunnelCount = 5.0 * ((double)Settings.Width / 4200.0);
        for (int i = 0; i < tunnelCount; i++)
        {
            int x = random.Next(SmallHolesBeachAvoidance, Settings.Width - SmallHolesBeachAvoidance);
            int y = random.Next(top, bottom);
            Caverer((x, y));
        }
        ChunkGeometry geometry = new();
        return cuts.ToLookup(edit => geometry.GetChunkCoord(edit.Key.X, edit.Key.Y));

        void RunFromSurface(int stage, (double Left, double Right) excluded)
        {
            int x;
            do x = random.Next(Settings.Width);
            while ((x > Settings.Width * excluded.Left && x < Settings.Width * excluded.Right) ||
                x < Settings.LeftBeach + 20 || x > Settings.RightBeach - 20);

            // 起点读取本轮已有切口。候选列在世界地表线以上，前三个材质 Pass 保留该带的沙。
            byte[] small = _smallHoles.Value[x], dirt = _dirtLayerCaves.Value[x], rock = _rockLayerCaves.Value[x];
            for (int y = 0; y < _holeSurfaceHigh; y++)
            {
                (bool active, bool sand) = terrain.Read(x, y);
                int index = y / 4, mask = 3 << ((y & 3) * 2);
                int hit = (small?[index] ?? 0) | (dirt?[index] ?? 0) | (rock?[index] ?? 0);
                if (!active || (!sand && ((hit & mask) != 0 || cuts.ContainsKey((x, y))))) continue;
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

        (double, double) DigTunnel((double X, double Y) origin, (double Vx, double Vy, int Steps, int Size, bool Wet) path)
        {
            double radius = path.Size;
            double x = Math.Clamp(origin.X, radius + 1, Settings.Width - radius - 1);
            double y = Math.Clamp(origin.Y, radius + 1, Settings.Height - radius - 1);
            double driftX = 0, driftY = 0;
            for (int step = 0; step < path.Steps; step++)
            {
                for (int col = (int)(x - radius); col <= x + radius; col++)
                {
                    for (int row = (int)(y - radius); row <= y + radius; row++)
                    {
                        double limit = radius * (1.0 + random.Next(-10, 11) * 0.005);
                        if (Math.Abs(col - x) + Math.Abs(row - y) >= limit || col < 0 || col >= Settings.Width || row < 0 || row >= Settings.Height) continue;
                        // 干隧道也可挖沙，但不会清除先前灌入的液体。
                        if (path.Wet) cuts[(col, row)] = SurfaceCut.WetTunnel;
                        else if (cuts.GetValueOrDefault((col, row)) != SurfaceCut.WetTunnel) cuts[(col, row)] = SurfaceCut.Tunnel;
                    }
                }
                radius = Math.Clamp(radius + random.Next(-50, 51) * 0.03, path.Size * 0.6, path.Size * 2.0);
                driftX = Math.Clamp(driftX + random.Next(-20, 21) * 0.01, -1.0, 1.0);
                driftY = Math.Clamp(driftY + random.Next(-20, 21) * 0.01, -1.0, 1.0);
                x += (path.Vx + driftX) * 0.6;
                y += (path.Vy + driftY) * 0.6;
            }
            return (x, y);
        }
    }

    internal void ApplySurfaceCaves(ChunkGenContext ctx)
    {
        int start = ChunkGeometry.FloorMod(ctx.ChunkStartX, Settings.Width);
        ChunkCoord owner = ctx.Geometry.GetChunkCoord(start, ctx.ChunkStartY);
        foreach (((int column, int row), SurfaceCut cut) in _surfaceCaves.Value[owner])
        {
            int x = column - start, y = ctx.LocalY(row);
            TileSnapshot tile = ctx.Chunk[x, y];
            if (cut == SurfaceCut.Runner && tile.TileType == Sand) continue;
            tile.HasTile = false;
            if (cut == SurfaceCut.WetTunnel)
            {
                tile.LiquidAmount = byte.MaxValue;
                if (tile.LiquidKind == LiquidKind.None) tile.LiquidKind = LiquidKind.Water;
            }
            ctx.Chunk[x, y] = tile;
        }
    }
}
