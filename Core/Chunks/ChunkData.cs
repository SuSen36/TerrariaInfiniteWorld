using System;
using System.Collections.Generic;
using TerrariaInfiniteWorld.Core.Persistence;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

/// <summary>
/// Chunk-local snapshot of Terraria tiles plus sidecar state that vanilla keeps in global arrays.
/// </summary>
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

    /// <summary>
    /// True once this chunk has been captured from the source world or synthesized by a generator.
    /// </summary>
    public bool Generated { get; set; }

    /// <summary>
    /// Tracks whether the chunk should be written back to sidecar storage.
    /// </summary>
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

    public List<StoredChest> Chests { get; } = new();

    public List<StoredSign> Signs { get; } = new();

    public List<StoredTileEntity> TileEntities { get; } = new();

    public List<StoredPressurePlate> PressurePlates { get; } = new();

    public List<StoredNpc> Npcs { get; } = new();

    public List<StoredMapTile> MapTiles { get; } = new();

    public List<StoredModTileData> ModTiles { get; } = new();

    public List<StoredModContainerData> ModContainers { get; } = new();

    public List<StoredLiquid> Liquids { get; } = new();

    public List<StoredLiquidBuffer> LiquidBuffers { get; } = new();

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
        clone.Chests.AddRange(Chests);
        clone.Signs.AddRange(Signs);
        clone.TileEntities.AddRange(TileEntities);
        clone.PressurePlates.AddRange(PressurePlates);
        clone.Npcs.AddRange(Npcs);
        clone.MapTiles.AddRange(MapTiles);
        clone.ModTiles.AddRange(ModTiles);
        clone.ModContainers.AddRange(ModContainers);
        clone.Liquids.AddRange(Liquids);
        clone.LiquidBuffers.AddRange(LiquidBuffers);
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
