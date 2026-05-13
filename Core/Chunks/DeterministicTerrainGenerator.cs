using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

public sealed class DeterministicTerrainGenerator : IChunkGenerator
{
    private const ushort SandTileType = TileID.Sand;
    private const ushort SandstoneTileType = TileID.Sandstone;
    private const ushort HardenedSandTileType = TileID.HardenedSand;
    private const ushort HardenedSandWallType = WallID.HardenedSand;
    private const ushort SandstoneWallType = WallID.Sandstone;
    private const int BeachCellWidth = 1200;
    private const int BeachMinWidth = 260;
    private const int BeachWidthRange = 180;
    private const int BeachBlendWidth = 90;

    private readonly int _seed;
    private readonly int _surfaceY;
    private readonly int _rockY;
    private readonly ushort _dirtTileType;
    private readonly ushort _stoneTileType;

    public DeterministicTerrainGenerator(int seed, int surfaceY, int rockY, ushort dirtTileType, ushort stoneTileType)
    {
        _seed = seed;
        _surfaceY = surfaceY;
        _rockY = Math.Max(rockY, surfaceY + 1);
        _dirtTileType = dirtTileType;
        _stoneTileType = stoneTileType;
    }

    public ChunkData Generate(ChunkCoord coord, ChunkGeometry geometry)
    {
        ChunkData chunk = new(coord, geometry.Width, geometry.Height)
        {
            Generated = true
        };

        int chunkStartY = geometry.GetChunkStartY(coord);
        long chunkStartX = geometry.GetChunkStartX(coord);
        for (int x = 0; x < geometry.Width; x++)
        {
            long globalX = chunkStartX + x;
            BeachInfo beach = GetBeachInfo(globalX);
            int surface = GetSurfaceY(globalX, beach);
            int dirtDepth = GetDirtDepth(globalX);
            for (int y = 0; y < geometry.Height; y++)
            {
                int globalY = chunkStartY + y;
                if (globalY < surface)
                {
                    continue;
                }

                TileSnapshot tile = GetTile(globalX, globalY, surface, dirtDepth, beach);
                chunk.SetTileWithoutDirty(x, y, tile);
            }
        }

        chunk.Dirty = true;
        return chunk;
    }

    private TileSnapshot GetTile(long globalX, int globalY, int surface, int dirtDepth, BeachInfo beach)
    {
        if (beach.IsActive)
        {
            int hardenedDepth = surface + 7 + PositiveHash(globalX, 71) % 5;
            int sandstoneDepth = surface + 24 + PositiveHash(globalX, 73) % 8;
            ushort tileType = SandTileType;
            ushort wallType = 0;
            if (globalY >= sandstoneDepth)
            {
                tileType = SandstoneTileType;
                wallType = SandstoneWallType;
            }
            else if (globalY >= hardenedDepth)
            {
                tileType = HardenedSandTileType;
                wallType = HardenedSandWallType;
            }

            return new TileSnapshot
            {
                HasTile = true,
                TileType = tileType,
                WallType = wallType,
                FrameX = -1,
                FrameY = -1
            };
        }

        bool stone = globalY >= _rockY || globalY >= surface + dirtDepth;
        return new TileSnapshot
        {
            HasTile = true,
            TileType = stone ? _stoneTileType : _dirtTileType,
            FrameX = -1,
            FrameY = -1
        };
    }

    private int GetSurfaceY(long globalX, BeachInfo beach)
    {
        double lowFrequency = ValueNoise(globalX, 512, 11) * 34.0;
        double midFrequency = ValueNoise(globalX, 163, 13) * 14.0;
        double highFrequency = ValueNoise(globalX, 43, 17) * 4.0;
        int surface = _surfaceY + (int)Math.Round(lowFrequency + midFrequency + highFrequency);
        if (!beach.IsActive)
        {
            return surface;
        }

        double beachSurface = _surfaceY + 10.0 + ValueNoise(globalX, 180, 23) * 3.0;
        return (int)Math.Round(Lerp(surface, beachSurface, beach.Strength));
    }

    private int GetDirtDepth(long globalX)
    {
        return 12 + (int)Math.Round((ValueNoise(globalX, 97, 19) + 1.0) * 6.0);
    }

    private BeachInfo GetBeachInfo(long globalX)
    {
        long cell = FloorDiv(globalX, BeachCellWidth);
        double strength = 0.0;
        for (long candidateCell = cell - 1; candidateCell <= cell + 1; candidateCell++)
        {
            strength = Math.Max(strength, GetBeachStrength(globalX, candidateCell));
        }

        return strength > 0.0 ? new BeachInfo(strength) : BeachInfo.Inactive;
    }

    private double GetBeachStrength(long globalX, long cell)
    {
        int offset = 220 + PositiveHash(cell, 31) % (BeachCellWidth - 440);
        int width = BeachMinWidth + PositiveHash(cell, 37) % BeachWidthRange;
        long center = cell * BeachCellWidth + offset;
        double distance = Math.Abs(globalX - center);
        double halfWidth = width * 0.5;
        if (distance >= halfWidth + BeachBlendWidth)
        {
            return 0.0;
        }

        double strength = 1.0;
        if (distance > halfWidth)
        {
            strength = 1.0 - (distance - halfWidth) / BeachBlendWidth;
        }

        return Math.Clamp(strength, 0.0, 1.0);
    }

    private double ValueNoise(long globalX, int period, int salt)
    {
        long left = FloorDiv(globalX, period);
        long local = globalX - left * period;
        double t = (double)local / period;
        double a = HashUnit(left, salt);
        double b = HashUnit(left + 1, salt);
        return Lerp(a, b, SmoothStep(t));
    }

    private double HashUnit(long value, int salt)
    {
        return PositiveHash(value, salt) / (double)int.MaxValue * 2.0 - 1.0;
    }

    private static double SmoothStep(double value)
    {
        return value * value * (3.0 - 2.0 * value);
    }

    private static double Lerp(double a, double b, double amount)
    {
        return a + (b - a) * amount;
    }

    private static long FloorDiv(long value, int divisor)
    {
        long result = value / divisor;
        if (value < 0 && value % divisor != 0)
        {
            result--;
        }

        return result;
    }

    private int PositiveHash(long value, int salt)
    {
        unchecked
        {
            value ^= _seed * 1103515245L;
            value ^= salt * 2147483647L;
            value = (value ^ (value >> 30)) * -4658895280553007687L;
            value = (value ^ (value >> 27)) * -7723592293110705685L;
            value ^= value >> 31;
            return (int)(value & int.MaxValue);
        }
    }

    private readonly struct BeachInfo
    {
        public BeachInfo(double strength)
        {
            Strength = strength;
        }

        public static BeachInfo Inactive => new(0.0);

        public double Strength { get; }

        public bool IsActive => Strength > 0.0;
    }
}
