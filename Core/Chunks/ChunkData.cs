using System;
using System.Collections.Generic;
using TerrariaInfiniteWorld.Core.Persistence;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

/// <summary>
/// 单个 chunk 的内存数据模型。
/// 每个 chunk 由一个 200×150 的图格快照数组和多组原版持久化对象组成。
/// </summary>
public sealed class ChunkData
{
    /// <summary>图格快照平铺数组，按行优先存储 (y * Width + x)。</summary>
    // TODO: 考虑将 _tiles 拆分为多个 Span/ArraySegment 以减少大对象堆分配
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

    /// <summary>chunk 在全局坐标系中的坐标 (X 为 long，Y 为 int)。</summary>
    public ChunkCoord Coord { get; }

    /// <summary>chunk 宽度（图格数），默认 200，与 Terraria 网络 section 对齐。</summary>
    public int Width { get; }

    /// <summary>chunk 高度（图格数），默认 150。</summary>
    public int Height { get; }

    /// <summary>标记该 chunk 是否已被生成器填充。</summary>
    public bool Generated { get; set; }

    /// <summary>标记该 chunk 是否有未保存的修改。</summary>
    public bool Dirty { get; set; }

    /// <summary>通过局部坐标 (x, y) 访问图格快照；setter 会自动标记 Dirty。</summary>
    public TileSnapshot this[int x, int y]
    {
        get => _tiles[GetIndex(x, y)];
        set
        {
            _tiles[GetIndex(x, y)] = value;
            Dirty = true;
        }
    }

    /// <summary>只读视图：所有图格快照的平铺数组。</summary>
    public IReadOnlyList<TileSnapshot> Tiles => _tiles;

    // ----- 原版持久化对象列表 -----

    /// <summary>该 chunk 范围内的箱子。</summary>
    public List<StoredChest> Chests { get; } = new();

    /// <summary>该 chunk 范围内的告示牌。</summary>
    public List<StoredSign> Signs { get; } = new();

    /// <summary>该 chunk 范围内的图格实体（如传感器、训练假人等）。</summary>
    public List<StoredTileEntity> TileEntities { get; } = new();

    /// <summary>该 chunk 范围内的加权压力板。</summary>
    public List<StoredPressurePlate> PressurePlates { get; } = new();

    /// <summary>该 chunk 范围内保存的 NPC（城镇 NPC 等）。</summary>
    public List<StoredNpc> Npcs { get; } = new();

    /// <summary>该 chunk 范围内已探索的地图图格。</summary>
    public List<StoredMapTile> MapTiles { get; } = new();

    /// <summary>该 chunk 范围内模组图格/墙的身份数据。</summary>
    public List<StoredModTileData> ModTiles { get; } = new();

    /// <summary>该 chunk 范围内 tModLoader 容器扩展数据（人体模型装备等）。</summary>
    public List<StoredModContainerData> ModContainers { get; } = new();

    /// <summary>该 chunk 范围内的液体更新队列。</summary>
    public List<StoredLiquid> Liquids { get; } = new();

    /// <summary>该 chunk 范围内的液体缓冲区条目。</summary>
    public List<StoredLiquidBuffer> LiquidBuffers { get; } = new();

    /// <summary>设置图格快照但不标记 Dirty，用于批量加载/生成。</summary>
    public void SetTileWithoutDirty(int x, int y, TileSnapshot value)
    {
        _tiles[GetIndex(x, y)] = value;
    }

    /// <summary>
    /// 创建一份 Dirty=false 的浅拷贝。
    /// 图格数组按值复制，持久化对象列表做浅拷贝。
    /// </summary>
    // TODO: 持久化对象列表是浅拷贝，如果后续需要独立修改副本中的对象，需改为深拷贝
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

    /// <summary>将局部坐标 (x, y) 转换为一维数组索引，并做边界检查。</summary>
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
