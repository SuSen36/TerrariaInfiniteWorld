using System;
using System.Collections.Generic;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

public sealed class ChunkData
{
    private readonly TileSnapshot[] _tiles;

    public ChunkData(ChunkCoord coord, int width, int height)
    {
        if (width <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width));
        }

        if (height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(height));
        }

        Coord = coord;
        Width = width;
        Height = height;
        _tiles = new TileSnapshot[checked(width * height)];
    }

    public ChunkCoord Coord { get; }

    public int Width { get; }

    public int Height { get; }

    public bool Generated { get; set; }

    public bool Dirty { get; set; }

    public TileSnapshot this[int x, int y]
    {
        get => _tiles[GetIndex(x, y)];
        set
        {
            _tiles[GetIndex(x, y)] = value;
            Dirty = true;
        }
    }

    public IReadOnlyList<TileSnapshot> Tiles => _tiles;

    public void SetTileWithoutDirty(int x, int y, TileSnapshot value)
    {
        _tiles[GetIndex(x, y)] = value;
    }

    public ChunkData CloneClean()
    {
        ChunkData clone = new(Coord, Width, Height)
        {
            Generated = Generated,
            Dirty = false
        };
        Array.Copy(_tiles, clone._tiles, _tiles.Length);
        return clone;
    }

    private int GetIndex(int x, int y)
    {
        if (x < 0 || x >= Width)
        {
            throw new ArgumentOutOfRangeException(nameof(x));
        }

        if (y < 0 || y >= Height)
        {
            throw new ArgumentOutOfRangeException(nameof(y));
        }

        return y * Width + x;
    }
}
