using System.IO;
using System.Text;
using TerrariaInfiniteWorld.Core.Persistence;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

public static class ChunkSerializer
{
    private const string Magic = "TIWC";
    private const int FormatVersion = 2;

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
    }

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
            ReadTileEntities(reader, chunk.TileEntities);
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
            writer.Write(tileEntity.GlobalX);
            writer.Write(tileEntity.Y);
            writer.Write(tileEntity.Data.Length);
            writer.Write(tileEntity.Data);
        }
    }

    private static void ReadTileEntities(BinaryReader reader, List<StoredTileEntity> tileEntities)
    {
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            tileEntities.Add(new StoredTileEntity
            {
                GlobalX = reader.ReadInt64(),
                Y = reader.ReadInt32(),
                Data = reader.ReadBytes(reader.ReadInt32())
            });
        }
    }

    private static void WriteItem(BinaryWriter writer, StoredItem item)
    {
        writer.Write(item.NetId);
        writer.Write(item.Stack);
        writer.Write(item.Prefix);
        writer.Write(item.ModData.Length);
        writer.Write(item.ModData);
    }

    private static StoredItem ReadItem(BinaryReader reader)
    {
        return new StoredItem
        {
            NetId = reader.ReadInt32(),
            Stack = reader.ReadInt32(),
            Prefix = reader.ReadInt32(),
            ModData = reader.ReadBytes(reader.ReadInt32())
        };
    }
}
