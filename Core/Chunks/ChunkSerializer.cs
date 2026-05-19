using System.Collections.Generic;
using System.IO;
using System.Text;
using TerrariaInfiniteWorld.Core.Persistence;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

/// <summary>
/// 将 <see cref="ChunkData"/> 序列化/反序列化为二进制流。
/// 格式以 "TIWC" 魔数开头，后跟版本号，支持向前兼容的版本化读取。
/// </summary>
// TODO: 考虑使用压缩（如 GZip/Brotli）减小 chunk 文件体积
// TODO: 当 chunk 中大量空气图格时，可引入 RLE 编码减少 I/O
public static class ChunkSerializer
{
    /// <summary>文件魔数，用于校验文件格式。</summary>
    private const string Magic = "TIWC";
    /// <summary>当前序列化格式版本号。</summary>
    private const int FormatVersion = 6;

    /// <summary>将 chunk 数据写入流：魔数→版本→坐标→尺寸→图格→持久化对象。</summary>
    public static void Write(Stream stream, ChunkData chunk)
    {
        using BinaryWriter writer = new(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write(Magic);
        writer.Write(FormatVersion);
        writer.Write(chunk.Coord.X);
        writer.Write(chunk.Coord.Y);
        writer.Write(chunk.Width);
        writer.Write(chunk.Height);
        writer.Write(chunk.Generated);
        int tileCount = checked(chunk.Width * chunk.Height);
        writer.Write(tileCount);
        foreach (TileSnapshot tile in chunk.Tiles)
        {
            WriteTile(writer, tile);
        }

        WriteChests(writer, chunk.Chests);
        WriteSigns(writer, chunk.Signs);
        WriteTileEntities(writer, chunk.TileEntities);
        WritePressurePlates(writer, chunk.PressurePlates);
        WriteNpcs(writer, chunk.Npcs);
        WriteMapTiles(writer, chunk.MapTiles);
        WriteModTiles(writer, chunk.ModTiles);
        WriteModContainers(writer, chunk.ModContainers);
        WriteLiquids(writer, chunk.Liquids);
        WriteLiquidBuffers(writer, chunk.LiquidBuffers);
    }

    /// <summary>从流中读取 chunk 数据，支持版本 1–6 的格式。</summary>
    public static ChunkData Read(Stream stream)
    {
        using BinaryReader reader = new(stream, Encoding.UTF8, leaveOpen: true);
        string magic = reader.ReadString();
        if (magic != Magic)
        {
            throw new InvalidDataException($"Invalid chunk magic '{magic}'.");
        }

        int version = reader.ReadInt32();
        if (version < 1 || version > FormatVersion)
        {
            throw new InvalidDataException($"Unsupported chunk version {version}.");
        }

        ChunkCoord coord = new(reader.ReadInt64(), reader.ReadInt32());
        int width = reader.ReadInt32();
        int height = reader.ReadInt32();
        ChunkData chunk = new(coord, width, height)
        {
            Generated = reader.ReadBoolean()
        };

        int tileCount = reader.ReadInt32();
        if (tileCount != width * height)
        {
            throw new InvalidDataException($"Chunk tile count {tileCount} does not match {width}x{height}.");
        }

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                chunk.SetTileWithoutDirty(x, y, ReadTile(reader));
            }
        }

        if (version >= 2)
        {
            ReadChests(reader, chunk.Chests);
            ReadSigns(reader, chunk.Signs);
            ReadTileEntities(reader, chunk.TileEntities, version);
        }

        if (version >= 3)
        {
            ReadPressurePlates(reader, chunk.PressurePlates);
            ReadNpcs(reader, chunk.Npcs);
            ReadMapTiles(reader, chunk.MapTiles);
            ReadModTiles(reader, chunk.ModTiles);
            if (version >= 4)
            {
                ReadModContainers(reader, chunk.ModContainers, version);
            }

            ReadLiquids(reader, chunk.Liquids, version);
            ReadLiquidBuffers(reader, chunk.LiquidBuffers);
        }

        chunk.Dirty = false;
        return chunk;
    }

    private static void WriteTile(BinaryWriter writer, TileSnapshot tile)
    {
        writer.Write(tile.HasTile);
        writer.Write(tile.TileType);
        writer.Write(tile.WallType);
        writer.Write(tile.FrameX);
        writer.Write(tile.FrameY);
        writer.Write(tile.TileColor);
        writer.Write(tile.WallColor);
        writer.Write(tile.LiquidAmount);
        writer.Write((byte)tile.LiquidKind);
        writer.Write(tile.Slope);
        writer.Write(PackFlags(tile));
    }

    private static TileSnapshot ReadTile(BinaryReader reader)
    {
        TileSnapshot tile = new()
        {
            HasTile = reader.ReadBoolean(),
            TileType = reader.ReadUInt16(),
            WallType = reader.ReadUInt16(),
            FrameX = reader.ReadInt16(),
            FrameY = reader.ReadInt16(),
            TileColor = reader.ReadByte(),
            WallColor = reader.ReadByte(),
            LiquidAmount = reader.ReadByte(),
            LiquidKind = (LiquidKind)reader.ReadByte(),
            Slope = reader.ReadByte()
        };
        UnpackFlags(reader.ReadUInt32(), ref tile);
        return tile;
    }

    /// <summary>将图格的布尔属性打包为 uint 位标志。</summary>
    private static uint PackFlags(TileSnapshot tile)
    {
        uint flags = 0;
        SetFlag(ref flags, 0, tile.HalfBlock);
        SetFlag(ref flags, 1, tile.WireRed);
        SetFlag(ref flags, 2, tile.WireBlue);
        SetFlag(ref flags, 3, tile.WireGreen);
        SetFlag(ref flags, 4, tile.WireYellow);
        SetFlag(ref flags, 5, tile.Actuator);
        SetFlag(ref flags, 6, tile.Inactive);
        SetFlag(ref flags, 7, tile.InvisibleBlock);
        SetFlag(ref flags, 8, tile.InvisibleWall);
        SetFlag(ref flags, 9, tile.FullbrightBlock);
        SetFlag(ref flags, 10, tile.FullbrightWall);
        return flags;
    }

    /// <summary>从 uint 位标志解包还原图格布尔属性。</summary>
    private static void UnpackFlags(uint flags, ref TileSnapshot tile)
    {
        tile.HalfBlock = HasFlag(flags, 0);
        tile.WireRed = HasFlag(flags, 1);
        tile.WireBlue = HasFlag(flags, 2);
        tile.WireGreen = HasFlag(flags, 3);
        tile.WireYellow = HasFlag(flags, 4);
        tile.Actuator = HasFlag(flags, 5);
        tile.Inactive = HasFlag(flags, 6);
        tile.InvisibleBlock = HasFlag(flags, 7);
        tile.InvisibleWall = HasFlag(flags, 8);
        tile.FullbrightBlock = HasFlag(flags, 9);
        tile.FullbrightWall = HasFlag(flags, 10);
    }

    private static void SetFlag(ref uint flags, int bit, bool value)
    {
        if (value)
        {
            flags |= 1u << bit;
        }
    }

    private static bool HasFlag(uint flags, int bit)
    {
        return (flags & (1u << bit)) != 0;
    }

    private static void WriteChests(BinaryWriter writer, IReadOnlyCollection<StoredChest> chests)
    {
        writer.Write(chests.Count);
        foreach (StoredChest chest in chests)
        {
            writer.Write(chest.GlobalX);
            writer.Write(chest.Y);
            writer.Write(chest.Name);
            writer.Write(chest.Items.Length);
            foreach (StoredItem item in chest.Items)
            {
                WriteItem(writer, item);
            }
        }
    }

    private static void ReadChests(BinaryReader reader, List<StoredChest> chests)
    {
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            StoredChest chest = new()
            {
                GlobalX = reader.ReadInt64(),
                Y = reader.ReadInt32(),
                Name = reader.ReadString()
            };
            int itemCount = reader.ReadInt32();
            chest.Items = new StoredItem[itemCount];
            for (int itemIndex = 0; itemIndex < itemCount; itemIndex++)
            {
                chest.Items[itemIndex] = ReadItem(reader);
            }

            chests.Add(chest);
        }
    }

    private static void WriteSigns(BinaryWriter writer, IReadOnlyCollection<StoredSign> signs)
    {
        writer.Write(signs.Count);
        foreach (StoredSign sign in signs)
        {
            writer.Write(sign.GlobalX);
            writer.Write(sign.Y);
            writer.Write(sign.Text);
        }
    }

    private static void ReadSigns(BinaryReader reader, List<StoredSign> signs)
    {
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            signs.Add(new StoredSign
            {
                GlobalX = reader.ReadInt64(),
                Y = reader.ReadInt32(),
                Text = reader.ReadString()
            });
        }
    }

    private static void WriteTileEntities(BinaryWriter writer, IReadOnlyCollection<StoredTileEntity> tileEntities)
    {
        writer.Write(tileEntities.Count);
        foreach (StoredTileEntity tileEntity in tileEntities)
        {
            writer.Write(tileEntity.HasPosition);
            writer.Write(tileEntity.GlobalX);
            writer.Write(tileEntity.Y);
            writer.Write(tileEntity.Data.Length);
            writer.Write(tileEntity.Data);
        }
    }

    private static void ReadTileEntities(BinaryReader reader, List<StoredTileEntity> tileEntities, int version)
    {
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            bool hasPosition = false;
            long globalX = 0L;
            int y = 0;
            if (version >= 5)
            {
                hasPosition = reader.ReadBoolean();
                globalX = reader.ReadInt64();
                y = reader.ReadInt32();
            }

            tileEntities.Add(new StoredTileEntity
            {
                HasPosition = hasPosition,
                GlobalX = globalX,
                Y = y,
                Data = reader.ReadBytes(reader.ReadInt32())
            });
        }
    }

    private static void WritePressurePlates(BinaryWriter writer, IReadOnlyCollection<StoredPressurePlate> pressurePlates)
    {
        writer.Write(pressurePlates.Count);
        foreach (StoredPressurePlate pressurePlate in pressurePlates)
        {
            writer.Write(pressurePlate.GlobalX);
            writer.Write(pressurePlate.Y);
        }
    }

    private static void ReadPressurePlates(BinaryReader reader, List<StoredPressurePlate> pressurePlates)
    {
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            pressurePlates.Add(new StoredPressurePlate
            {
                GlobalX = reader.ReadInt64(),
                Y = reader.ReadInt32()
            });
        }
    }

    private static void WriteNpcs(BinaryWriter writer, IReadOnlyCollection<StoredNpc> npcs)
    {
        writer.Write(npcs.Count);
        foreach (StoredNpc npc in npcs)
        {
            writer.Write(npc.Data.Length);
            writer.Write(npc.Data);
        }
    }

    private static void ReadNpcs(BinaryReader reader, List<StoredNpc> npcs)
    {
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            npcs.Add(new StoredNpc
            {
                Data = reader.ReadBytes(reader.ReadInt32())
            });
        }
    }

    private static void WriteMapTiles(BinaryWriter writer, IReadOnlyCollection<StoredMapTile> mapTiles)
    {
        writer.Write(mapTiles.Count);
        foreach (StoredMapTile mapTile in mapTiles)
        {
            writer.Write(mapTile.GlobalX);
            writer.Write(mapTile.Y);
            writer.Write(mapTile.Type);
            writer.Write(mapTile.Light);
            writer.Write(mapTile.Color);
            writer.Write(mapTile.Data.Length);
            writer.Write(mapTile.Data);
        }
    }

    private static void ReadMapTiles(BinaryReader reader, List<StoredMapTile> mapTiles)
    {
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            mapTiles.Add(new StoredMapTile
            {
                GlobalX = reader.ReadInt64(),
                Y = reader.ReadInt32(),
                Type = reader.ReadUInt16(),
                Light = reader.ReadByte(),
                Color = reader.ReadByte(),
                Data = reader.ReadBytes(reader.ReadInt32())
            });
        }
    }

    private static void WriteModTiles(BinaryWriter writer, IReadOnlyCollection<StoredModTileData> modTiles)
    {
        writer.Write(modTiles.Count);
        foreach (StoredModTileData modTile in modTiles)
        {
            writer.Write(modTile.GlobalX);
            writer.Write(modTile.Y);
            writer.Write(modTile.Data.Length);
            writer.Write(modTile.Data);
        }
    }

    private static void WriteModContainers(BinaryWriter writer, IReadOnlyCollection<StoredModContainerData> modContainers)
    {
        writer.Write(modContainers.Count);
        foreach (StoredModContainerData modContainer in modContainers)
        {
            writer.Write(modContainer.HasPosition);
            writer.Write(modContainer.GlobalX);
            writer.Write(modContainer.Y);
            writer.Write(modContainer.Data.Length);
            writer.Write(modContainer.Data);
        }
    }

    private static void ReadModContainers(BinaryReader reader, List<StoredModContainerData> modContainers, int version)
    {
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            bool hasPosition = false;
            long globalX = 0L;
            int y = 0;
            if (version >= 5)
            {
                hasPosition = reader.ReadBoolean();
                globalX = reader.ReadInt64();
                y = reader.ReadInt32();
            }

            modContainers.Add(new StoredModContainerData
            {
                HasPosition = hasPosition,
                GlobalX = globalX,
                Y = y,
                Data = reader.ReadBytes(reader.ReadInt32())
            });
        }
    }

    private static void ReadModTiles(BinaryReader reader, List<StoredModTileData> modTiles)
    {
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            modTiles.Add(new StoredModTileData
            {
                GlobalX = reader.ReadInt64(),
                Y = reader.ReadInt32(),
                Data = reader.ReadBytes(reader.ReadInt32())
            });
        }
    }

    private static void WriteLiquids(BinaryWriter writer, IReadOnlyCollection<StoredLiquid> liquids)
    {
        writer.Write(liquids.Count);
        foreach (StoredLiquid liquid in liquids)
        {
            writer.Write(liquid.GlobalX);
            writer.Write(liquid.Y);
            writer.Write(liquid.Kill);
            writer.Write(liquid.Delay);
            writer.Write(liquid.Deferred);
        }
    }

    private static void ReadLiquids(BinaryReader reader, List<StoredLiquid> liquids, int version)
    {
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            liquids.Add(new StoredLiquid
            {
                GlobalX = reader.ReadInt64(),
                Y = reader.ReadInt32(),
                Kill = reader.ReadInt32(),
                Delay = reader.ReadInt32(),
                Deferred = ReadStoredLiquidDeferred(reader, version)
            });
        }
    }

    private static bool ReadStoredLiquidDeferred(BinaryReader reader, int version)
    {
        return version >= 6 && reader.ReadBoolean();
    }

    private static void WriteLiquidBuffers(BinaryWriter writer, IReadOnlyCollection<StoredLiquidBuffer> liquidBuffers)
    {
        writer.Write(liquidBuffers.Count);
        foreach (StoredLiquidBuffer liquidBuffer in liquidBuffers)
        {
            writer.Write(liquidBuffer.GlobalX);
            writer.Write(liquidBuffer.Y);
        }
    }

    private static void ReadLiquidBuffers(BinaryReader reader, List<StoredLiquidBuffer> liquidBuffers)
    {
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            liquidBuffers.Add(new StoredLiquidBuffer
            {
                GlobalX = reader.ReadInt64(),
                Y = reader.ReadInt32()
            });
        }
    }

    private static void WriteItem(BinaryWriter writer, StoredItem item)
    {
        writer.Write(item.Data.Length);
        writer.Write(item.Data);
    }

    private static StoredItem ReadItem(BinaryReader reader)
    {
        return new StoredItem
        {
            Data = reader.ReadBytes(reader.ReadInt32())
        };
    }
}
