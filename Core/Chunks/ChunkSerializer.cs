using System.IO;
using System.Text;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

public static class ChunkSerializer
{
    private const string Magic = "TIWC";
    private const int FormatVersion = 1;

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
        if (version != FormatVersion)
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
}
