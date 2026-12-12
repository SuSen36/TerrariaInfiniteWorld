using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal enum RegionalCave { SmallHoles, DirtLayer, RockLayer }

internal sealed partial class RegionalTerrain
{
    private const int BeachDistance = 380;
    private const int SmallHolesBeachAvoidance = 340;
    private enum HoleHit : byte { Untouched, Dry, Water, Lava }
    private readonly Lazy<byte[][]> _smallHoles, _dirtLayerCaves, _rockLayerCaves;
    private readonly bool _rockHighInBounds;
    private readonly int _holeWaterLine, _holeLavaLine;
    private readonly double _holeSurfaceHigh;

    private byte[][] BuildHoleMask(RegionalCave cave)
    {
        Random random = new(_regionSeed);
        byte[][] columns = new byte[Settings.Width][];
        int reach = GetHoleEdgeReach(cave);
        bool flood = false;
        bool edge = false;
        bool write = true;
        int edgeColumn = 0;
        int minX = 0, maxX = Settings.Width;
        int surfaceLow = _surfaceLow, surfaceHigh = _surfaceHigh, rockHigh = _rockHigh;
        int firstColumn = 0, endColumn = Settings.Width;
        double oceanLevel = (_worldSurface + _rockLayer) / 2.0 + 40.0;
        RegionalTileRunner runner = new(Settings, random, Carve);
        double lastSurface = Surface[^1];
        PlaceCaves();
        if (reach > 0) PlaceEdgeCaves();
        return columns;

        void Carve(int x, int y, bool lava)
        {
            int columnX = x + edgeColumn;
            if (!write || columnX < firstColumn || columnX >= endColumn) return;

            // 首个命中者挖空后，后来的 -2 已无实块可灌液。每格两位保留首次效果。
            byte[] column = columns[columnX] ??= new byte[(Settings.Height + 3) / 4];
            int shift = (y & 3) * 2;
            if (((column[y / 4] >> shift) & 3) == 0)
            {
                HoleHit effect = HoleHit.Dry;
                if (flood && (y < _holeWaterLine || y > _holeLavaLine))
                {
                    bool ocean = y <= oceanLevel && (!edge && (x < BeachDistance || x > Settings.Width - BeachDistance));
                    bool deepLava = y > _holeLavaLine && (!Settings.Remix || (!ocean && (y < _rockLayer - 80 || y > Settings.Height - 350)));
                    effect = lava || deepLava ? HoleHit.Lava : HoleHit.Water;
                }
                column[y / 4] |= (byte)((int)effect << shift);
            }
        }

        void PlaceEdgeCaves()
        {
            Int128 startX = (Int128)RegionIndex * Settings.Width;
            firstColumn = (int)Int128.Max(0, (Int128)long.MinValue - startX);
            endColumn = (int)Int128.Min(Settings.Width, (Int128)long.MaxValue - startX + 1);
            edge = write = true;
            minX = -reach;
            maxX = reach;
            for (int side = 0; side < 2; side++)
            {
                edgeColumn = side * Settings.Width;
                Int128 boundary = startX + edgeColumn;
                if (boundary <= long.MinValue || boundary > long.MaxValue) continue;

                // 以右区编号派生两侧共用的候选流。各区只记录本区列，前缀读取者看到同一份掩码。
                ChunkRandomState state = new(Settings.Seed, RegionIndex + side);
                random = new Random(state.HashRange((int)cave, HoleEdgeSalt, 0, int.MaxValue));
                runner = new RegionalTileRunner(Settings, random, Carve, continuousEdge: true);
                (surfaceLow, surfaceHigh, rockHigh) = GetHoleEdgeLayers((long)boundary);
                PlaceCaves();
            }
        }

        void PlaceCaves()
        {
            double area = (double)(maxX - minX) * Settings.Height;
            if (cave == RegionalCave.DirtLayer)
            {
                int caves = (int)(area * 3E-05);
                if (Settings.Remix) caves *= 2;
                for (int i = 0; (edge || _rockHighInBounds) && i < caves; i++) PlaceDirtLayerCave();
            }
            else if (cave == RegionalCave.RockLayer)
            {
                if (edge || _rockHighInBounds) PlaceRockLayerCaves(area);
            }
            else
            {
                int pairs = (int)(area * 0.0015);
                for (int i = 0; i < pairs; i++)
                {
                    flood = random.Next(5) == 0;
                    PlaceRunner(false);
                    PlaceRunner(true);
                }
            }
        }

        void PlaceRockLayerCaves(double area)
        {
            double density = area * 0.00013;
            int count = (int)density;
            if (Settings.Remix) count = (int)(count * 1.1);
            for (int i = 0; i < count; i++)
            {
                flood = random.Next(10) == 0;
                int strength = random.Next(6, 20);
                int steps = random.Next(50, RockHoleStepLimit);
                if (Settings.Remix)
                {
                    strength = (int)(strength * 0.7);
                    steps = (int)(steps * 0.7);
                }
                int x = random.Next(minX, maxX);
                int y = random.Next(rockHigh, Settings.Height);
                write = edge || (x >= reach && x < Settings.Width - reach);
                runner.Run((x, y), (strength, steps, 0, 0));
            }
            int horizontalCount = Settings.Remix ? (int)(density * 0.4) : 0;
            for (int i = 0; i < horizontalCount; i++)
            {
                flood = random.Next(10) == 0;
                int strength = random.Next(7, 26);
                int steps = random.Next(50, DirtHoleStepLimit);
                double vx = random.Next(100, RemixRockInitialSpeedBound * 10 + 1) * 0.1;
                double vy = random.Next(-10, 11) * 0.02;
                int x = random.Next(minX, maxX);
                int y = random.Next(rockHigh, Settings.Height);
                write = edge || (x >= reach && x < Settings.Width - reach);
                runner.Run((x, y), (strength, steps, vx, vy), noYChange: true);
                runner.Run((x, y), (strength, steps, -vx, -vy), noYChange: true);
            }
        }

        void PlaceDirtLayerCave()
        {
            flood = random.Next(6) == 0;
            int x, y;
            do
            {
                x = random.Next(minX, maxX);
                y = random.Next(surfaceLow, rockHigh + 1);
            } while (!edge && (((x < SmallHolesBeachAvoidance || x > Settings.Width - SmallHolesBeachAvoidance) && y < _holeSurfaceHigh) ||
                (x >= Settings.Width * 0.45 && x <= Settings.Width * 0.55 && y < _worldSurface)));
            int strength = random.Next(5, 15);
            int steps = random.Next(30, DirtHoleStepLimit);
            if (Settings.Remix)
            {
                strength = (int)(strength * 1.1);
                steps = (int)(steps * 1.9);
            }
            write = edge || (x >= reach && x < Settings.Width - reach);
            runner.Run((x, y), (strength, steps, 0, 0));
        }

        void PlaceRunner(bool large)
        {
            // 两个起点分别抽样。周年世界首个起点不受海岸和出生区筛选。
            int x, y;
            do
            {
                x = random.Next(minX, maxX);
                y = random.Next(surfaceHigh, Settings.Height);
            } while (!edge && (large || Settings.Remix || !Settings.Anniversary) &&
                (((x < SmallHolesBeachAvoidance || x > Settings.Width - SmallHolesBeachAvoidance) && y < _holeSurfaceHigh) ||
                (x > Settings.Width * 0.45 && x < Settings.Width * 0.55 && y < lastSurface)));
            int strength = large ? random.Next(8, 15) : random.Next(2, 5);
            int steps = large ? random.Next(7, SmallHoleStepLimit) : random.Next(2, 20);
            if (Settings.Remix && y > _rockLayer)
            {
                strength = (int)(strength * (large ? 0.7 : 0.8));
                steps = (int)(steps * 0.9);
            }
            write = edge || (x >= reach && x < Settings.Width - reach);
            runner.Run((x, y), (strength, steps, 0, 0));
        }
    }

    internal void ApplyHoleMask(ChunkGenContext ctx, RegionalCave cave)
    {
        int start = ChunkGeometry.FloorMod(ctx.ChunkStartX, Settings.Width);
        byte[][] columns = cave switch
        {
            RegionalCave.SmallHoles => _smallHoles.Value,
            RegionalCave.DirtLayer => _dirtLayerCaves.Value,
            RegionalCave.RockLayer => _rockLayerCaves.Value,
            _ => throw new ArgumentOutOfRangeException(nameof(cave))
        };
        int first = Math.Max(0, -ctx.ChunkStartY);
        int available = Math.Min(ctx.Geometry.Height, Settings.Height - ctx.ChunkStartY);
        for (int x = 0; x < ctx.Geometry.Width; x++)
        {
            byte[] column = columns[start + x];
            if (column == null) continue;
            for (int y = first; y < available; y++)
            {
                int row = ctx.ChunkStartY + y;
                int packed = column[row / 4];
                if (packed == 0)
                {
                    y += 3 - (row & 3);
                    continue;
                }
                HoleHit effect = (HoleHit)((packed >> ((row & 3) * 2)) & 3);
                if (effect == HoleHit.Untouched) continue;
                TileSnapshot tile = ctx.Chunk[x, y];
                if (!tile.HasTile || tile.TileType == Sand) continue;
                if (effect == HoleHit.Water || effect == HoleHit.Lava)
                {
                    tile.LiquidAmount = byte.MaxValue;
                    tile.LiquidType = (ushort)(effect == HoleHit.Lava ? LiquidID.Lava : LiquidID.Water);
                }
                tile.HasTile = false;
                ctx.Chunk[x, y] = tile;
            }
        }
    }
}
