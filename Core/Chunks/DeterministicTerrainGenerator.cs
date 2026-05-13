using System;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

public sealed class DeterministicTerrainGenerator : IChunkGenerator
{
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
            int surface = GetSurfaceY(globalX);
            int dirtDepth = 12 + PositiveHash(globalX, 19) % 12;
            for (int y = 0; y < geometry.Height; y++)
            {
                int globalY = chunkStartY + y;
                if (globalY < surface)
                {
                    continue;
                }

                bool stone = globalY >= _rockY || globalY >= surface + dirtDepth;
                chunk.SetTileWithoutDirty(x, y, new TileSnapshot
                {
                    HasTile = true,
                    TileType = stone ? _stoneTileType : _dirtTileType,
                    FrameX = -1,
                    FrameY = -1
                });
            }
        }

        chunk.Dirty = true;
        return chunk;
    }

    private int GetSurfaceY(long globalX)
    {
        double lowFrequency = Math.Sin((globalX + _seed) * 0.0125) * 18.0;
        double highFrequency = Math.Sin((globalX * 3 + _seed) * 0.035) * 6.0;
        return _surfaceY + (int)Math.Round(lowFrequency + highFrequency);
    }

    private int PositiveHash(long globalX, int salt)
    {
        unchecked
        {
            long value = globalX;
            value ^= _seed * 1103515245L;
            value ^= salt * 2147483647L;
            value = (value ^ (value >> 30)) * -4658895280553007687L;
            value = (value ^ (value >> 27)) * -7723592293110705685L;
            value ^= value >> 31;
            return (int)(value & int.MaxValue);
        }
    }
}
