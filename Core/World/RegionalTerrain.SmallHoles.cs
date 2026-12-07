using System;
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
        bool flood = false;
        double oceanLevel = (_worldSurface + _rockLayer) / 2.0 + 40.0;
        RegionalTileRunner runner = new(Settings, random, (x, y, lava) =>
        {
            // 首个命中者挖空后，后来的 -2 已无实块可灌液。每格两位保留首次效果。
            byte[] column = columns[x] ??= new byte[(Settings.Height + 3) / 4];
            int shift = (y & 3) * 2;
            if (((column[y / 4] >> shift) & 3) == 0)
            {
                HoleHit effect = HoleHit.Dry;
                if (flood && (y < _holeWaterLine || y > _holeLavaLine))
                {
                    bool ocean = y <= oceanLevel && (x < BeachDistance || x > Settings.Width - BeachDistance);
                    bool deepLava = y > _holeLavaLine && (!Settings.Remix || (!ocean && (y < _rockLayer - 80 || y > Settings.Height - 350)));
                    effect = lava || deepLava ? HoleHit.Lava : HoleHit.Water;
                }
                column[y / 4] |= (byte)((int)effect << shift);
            }
        });
        double lastSurface = Surface[^1];
        if (cave == RegionalCave.DirtLayer)
        {
            int caves = (int)((double)Settings.Width * Settings.Height * 3E-05);
            if (Settings.Remix) caves *= 2;
            for (int i = 0; _rockHighInBounds && i < caves; i++) PlaceDirtLayerCave();
        }
        else if (cave == RegionalCave.RockLayer)
        {
            if (_rockHighInBounds) PlaceRockLayerCaves();
        }
        else
        {
            int pairs = (int)((double)Settings.Width * Settings.Height * 0.0015);
            for (int i = 0; i < pairs; i++)
            {
                flood = random.Next(5) == 0;
                PlaceRunner(false);
                PlaceRunner(true);
            }
        }
        return columns;

        void PlaceRockLayerCaves()
        {
            double density = (double)Settings.Width * Settings.Height * 0.00013;
            int count = (int)density;
            if (Settings.Remix) count = (int)(count * 1.1);
            for (int i = 0; i < count; i++)
            {
                flood = random.Next(10) == 0;
                int strength = random.Next(6, 20);
                int steps = random.Next(50, 300);
                if (Settings.Remix)
                {
                    strength = (int)(strength * 0.7);
                    steps = (int)(steps * 0.7);
                }
                int x = random.Next(Settings.Width);
                int y = random.Next(_rockHigh, Settings.Height);
                runner.Run((x, y), (strength, steps, 0, 0));
            }
            int horizontalCount = Settings.Remix ? (int)(density * 0.4) : 0;
            for (int i = 0; i < horizontalCount; i++)
            {
                flood = random.Next(10) == 0;
                int strength = random.Next(7, 26);
                int steps = random.Next(50, 200);
                double vx = random.Next(100, 221) * 0.1;
                double vy = random.Next(-10, 11) * 0.02;
                int x = random.Next(Settings.Width);
                int y = random.Next(_rockHigh, Settings.Height);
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
                x = random.Next(Settings.Width);
                y = random.Next(_surfaceLow, _rockHigh + 1);
            } while (((x < SmallHolesBeachAvoidance || x > Settings.Width - SmallHolesBeachAvoidance) && y < _holeSurfaceHigh) ||
                (x >= Settings.Width * 0.45 && x <= Settings.Width * 0.55 && y < _worldSurface));
            int strength = random.Next(5, 15);
            int steps = random.Next(30, 200);
            if (Settings.Remix)
            {
                strength = (int)(strength * 1.1);
                steps = (int)(steps * 1.9);
            }
            runner.Run((x, y), (strength, steps, 0, 0));
        }

        void PlaceRunner(bool large)
        {
            // 两个起点分别抽样。周年世界首个起点不受海岸和出生区筛选。
            int x, y;
            do
            {
                x = random.Next(Settings.Width);
                y = random.Next(_surfaceHigh, Settings.Height);
            } while ((large || Settings.Remix || !Settings.Anniversary) &&
                (((x < SmallHolesBeachAvoidance || x > Settings.Width - SmallHolesBeachAvoidance) && y < _holeSurfaceHigh) ||
                (x > Settings.Width * 0.45 && x < Settings.Width * 0.55 && y < lastSurface)));
            int strength = large ? random.Next(8, 15) : random.Next(2, 5);
            int steps = large ? random.Next(7, 30) : random.Next(2, 20);
            if (Settings.Remix && y > _rockLayer)
            {
                strength = (int)(strength * (large ? 0.7 : 0.8));
                steps = (int)(steps * 0.9);
            }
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
        for (int x = 0; x < ctx.Geometry.Width; x++)
        {
            byte[] column = columns[start + x];
            if (column == null) continue;
            int available = Math.Min(ctx.Geometry.Height, Settings.Height - ctx.ChunkStartY);
            for (int y = Math.Max(0, -ctx.ChunkStartY); y < available; y++)
            {
                int row = ctx.ChunkStartY + y;
                HoleHit effect = (HoleHit)((column[row / 4] >> ((row & 3) * 2)) & 3);
                if (effect == HoleHit.Untouched) continue;
                TileSnapshot tile = ctx.Chunk[x, y];
                if (!tile.HasTile || tile.TileType == Sand) continue;
                if (effect == HoleHit.Water || effect == HoleHit.Lava)
                {
                    tile.LiquidAmount = byte.MaxValue;
                    tile.LiquidKind = effect == HoleHit.Lava ? LiquidKind.Lava : LiquidKind.Water;
                }
                tile.HasTile = false;
                ctx.Chunk[x, y] = tile;
            }
        }
    }
}
