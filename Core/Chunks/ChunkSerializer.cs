using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader.IO;
using TerrariaInfiniteWorld.Core.Persistence;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

/// <summary>
/// 将 <see cref="ChunkData"/> 与 `.twld` 中的 <see cref="TagCompound"/> 互相转换。
/// </summary>
public static class ChunkSerializer
{
    private const int ChunkFormatVersion = 3;
    private const string ChunkChecksumKey = "checksum";

    public static TagCompound SaveTag(ChunkData chunk)
    {
        List<TagCompound> chests = new(chunk.Chests.Count);
        foreach (StoredChest chest in chunk.Chests)
        {
            List<TagCompound> items = new(chest.Items.Length);
            for (int i = 0; i < chest.Items.Length; i++)
            {
                StoredItem item = chest.Items[i];
                if (item?.Tag == null || item.Tag.Count == 0)
                {
                    continue;
                }

                TagCompound itemTag = (TagCompound)item.Tag.Clone();
                itemTag["slot"] = (short)i;
                items.Add(itemTag);
            }

            TagCompound chestTag = new()
            {
                ["globalX"] = chest.GlobalX,
                ["y"] = chest.Y,
                ["name"] = chest.Name
            };
            if (items.Count != 0)
            {
                chestTag["items"] = items;
            }

            chests.Add(chestTag);
        }

        List<TagCompound> signs = new(chunk.Signs.Count);
        foreach (StoredSign sign in chunk.Signs)
        {
            signs.Add(new TagCompound
            {
                ["globalX"] = sign.GlobalX,
                ["y"] = sign.Y,
                ["text"] = sign.Text
            });
        }

        List<TagCompound> pressurePlates = new(chunk.PressurePlates.Count);
        foreach (StoredPressurePlate pressurePlate in chunk.PressurePlates)
        {
            pressurePlates.Add(new TagCompound
            {
                ["globalX"] = pressurePlate.GlobalX,
                ["y"] = pressurePlate.Y
            });
        }

        List<TagCompound> npcs = new(chunk.Npcs.Count);
        foreach (StoredNpc npc in chunk.Npcs)
        {
            npcs.Add(npc.Tag);
        }

        byte[] mapTileData;
        if (chunk.MapTiles.Count == 0)
        {
            mapTileData = [];
        }
        else
        {
            using MemoryStream stream = new();
            using BinaryWriter writer = new(stream, Encoding.UTF8, leaveOpen: true);
            long chunkStartX = chunk.Coord.X * chunk.Width;
            int chunkStartY = chunk.Coord.Y * chunk.Height;
            writer.Write(chunk.MapTiles.Count);
            foreach (StoredMapTile mapTile in chunk.MapTiles)
            {
                WriteChunkPosition(writer, chunk, chunkStartX, chunkStartY, mapTile.GlobalX, mapTile.Y);
                writer.Write(mapTile.Type);
                writer.Write(mapTile.Light);
                writer.Write(mapTile.Color);
            }

            mapTileData = stream.ToArray();
        }

        byte[] modTileData;
        if (chunk.ModTiles.Count == 0)
        {
            modTileData = [];
        }
        else
        {
            using MemoryStream stream = new();
            using BinaryWriter writer = new(stream, Encoding.UTF8, leaveOpen: true);
            long chunkStartX = chunk.Coord.X * chunk.Width;
            int chunkStartY = chunk.Coord.Y * chunk.Height;
            writer.Write(chunk.ModTiles.Count);
            foreach (StoredModTileData modTile in chunk.ModTiles)
            {
                WriteChunkPosition(writer, chunk, chunkStartX, chunkStartY, modTile.GlobalX, modTile.Y);
                TagIO.Write(modTile.Tag, writer);
            }

            modTileData = stream.ToArray();
        }

        byte[] liquidData;
        if (chunk.Liquids.Count == 0)
        {
            liquidData = [];
        }
        else
        {
            using MemoryStream stream = new();
            using BinaryWriter writer = new(stream, Encoding.UTF8, leaveOpen: true);
            long chunkStartX = chunk.Coord.X * chunk.Width;
            int chunkStartY = chunk.Coord.Y * chunk.Height;
            writer.Write(chunk.Liquids.Count);
            foreach (StoredLiquid liquid in chunk.Liquids)
            {
                WriteChunkPosition(writer, chunk, chunkStartX, chunkStartY, liquid.GlobalX, liquid.Y);
                if (liquid.Kill < short.MinValue || liquid.Kill > short.MaxValue)
                {
                    throw new InvalidDataException("Stored liquid kill value is out of range.");
                }

                if (liquid.Delay < byte.MinValue || liquid.Delay > byte.MaxValue)
                {
                    throw new InvalidDataException("Stored liquid delay value is out of range.");
                }

                writer.Write((short)liquid.Kill);
                writer.Write((byte)liquid.Delay);
                writer.Write(liquid.Deferred);
            }

            liquidData = stream.ToArray();
        }

        byte[] liquidBufferData;
        if (chunk.LiquidBuffers.Count == 0)
        {
            liquidBufferData = [];
        }
        else
        {
            using MemoryStream stream = new();
            using BinaryWriter writer = new(stream, Encoding.UTF8, leaveOpen: true);
            long chunkStartX = chunk.Coord.X * chunk.Width;
            int chunkStartY = chunk.Coord.Y * chunk.Height;
            writer.Write(chunk.LiquidBuffers.Count);
            foreach (StoredLiquidBuffer liquidBuffer in chunk.LiquidBuffers)
            {
                WriteChunkPosition(writer, chunk, chunkStartX, chunkStartY, liquidBuffer.GlobalX, liquidBuffer.Y);
            }

            liquidBufferData = stream.ToArray();
        }

        byte[] tileEntityData;
        if (chunk.TileEntities.Count == 0)
        {
            tileEntityData = [];
        }
        else
        {
            using MemoryStream stream = new();
            using BinaryWriter writer = new(stream, Encoding.UTF8, leaveOpen: true);
            long chunkStartX = chunk.Coord.X * chunk.Width;
            int chunkStartY = chunk.Coord.Y * chunk.Height;
            writer.Write(chunk.TileEntities.Count);
            foreach (StoredTileEntity tileEntity in chunk.TileEntities)
            {
                WriteChunkPosition(writer, chunk, chunkStartX, chunkStartY, tileEntity.GlobalX, tileEntity.Y);
                TagIO.Write(tileEntity.Tag, writer);
            }

            tileEntityData = stream.ToArray();
        }

        byte[] modContainerData;
        if (chunk.ModContainers.Count == 0)
        {
            modContainerData = [];
        }
        else
        {
            using MemoryStream stream = new();
            using BinaryWriter writer = new(stream, Encoding.UTF8, leaveOpen: true);
            long chunkStartX = chunk.Coord.X * chunk.Width;
            int chunkStartY = chunk.Coord.Y * chunk.Height;
            writer.Write(chunk.ModContainers.Count);
            foreach (StoredModContainerData modContainer in chunk.ModContainers)
            {
                WriteChunkPosition(writer, chunk, chunkStartX, chunkStartY, modContainer.GlobalX, modContainer.Y);
                TagIO.Write(modContainer.Tag, writer);
            }

            modContainerData = stream.ToArray();
        }

        TagCompound chunkTag = new()
        {
            ["coordX"] = chunk.Coord.X,
            ["coordY"] = chunk.Coord.Y,
            ["width"] = chunk.Width,
            ["height"] = chunk.Height,
            ["generated"] = chunk.Generated,
            ["chunkFormatVersion"] = ChunkFormatVersion,
            ["tiles"] = WriteTilesToBytes(chunk)
        };
        if (chests.Count != 0)
        {
            chunkTag["chests"] = chests;
        }

        if (signs.Count != 0)
        {
            chunkTag["signs"] = signs;
        }

        if (tileEntityData.Length != 0)
        {
            chunkTag["tileEntityData"] = tileEntityData;
        }

        if (pressurePlates.Count != 0)
        {
            chunkTag["pressurePlates"] = pressurePlates;
        }

        if (npcs.Count != 0)
        {
            chunkTag["npcs"] = npcs;
        }

        if (mapTileData.Length != 0)
        {
            chunkTag["mapTileData"] = mapTileData;
        }

        if (modTileData.Length != 0)
        {
            chunkTag["modTileData"] = modTileData;
        }

        if (modContainerData.Length != 0)
        {
            chunkTag["modContainerData"] = modContainerData;
        }

        if (liquidData.Length != 0)
        {
            chunkTag["liquidData"] = liquidData;
        }

        if (liquidBufferData.Length != 0)
        {
            chunkTag["liquidBufferData"] = liquidBufferData;
        }

        chunkTag[ChunkChecksumKey] = ComputeTagChecksum(chunkTag);
        return chunkTag;
    }

    public static ChunkData LoadTag(TagCompound tag)
    {
        if (!tag.ContainsKey("chunkFormatVersion") || tag.GetInt("chunkFormatVersion") != ChunkFormatVersion)
        {
            throw new InvalidDataException("Unsupported chunk format version.");
        }

        if (!tag.ContainsKey(ChunkChecksumKey) || tag.GetInt(ChunkChecksumKey) != ComputeTagChecksum(tag))
        {
            throw new InvalidDataException("Stored chunk checksum does not match its payload.");
        }

        ChunkData chunk = new(new ChunkCoord(tag.GetLong("coordX"), tag.GetInt("coordY")), tag.GetInt("width"), tag.GetInt("height"))
        {
            Generated = tag.GetBool("generated")
        };

        ReadTilesFromBytes(chunk, tag.GetByteArray("tiles"));

        foreach (TagCompound chestTag in GetTagList(tag, "chests"))
        {
            List<TagCompound> itemTags = GetTagList(chestTag, "items");
            StoredItem[] items = new StoredItem[Chest.maxItems];
            for (int i = 0; i < itemTags.Count; i++)
            {
                int slot = itemTags[i].ContainsKey("slot") ? itemTags[i].GetShort("slot") : i;
                if (slot < 0 || slot >= items.Length)
                {
                    continue;
                }

                TagCompound itemTag = itemTags[i];
                itemTag.Remove("slot");
                items[slot] = new StoredItem
                {
                    Tag = itemTag
                };
            }

            chunk.Chests.Add(new StoredChest
            {
                GlobalX = chestTag.GetLong("globalX"),
                Y = chestTag.GetInt("y"),
                Name = chestTag.GetString("name"),
                Items = items
            });
        }

        foreach (TagCompound signTag in GetTagList(tag, "signs"))
        {
            chunk.Signs.Add(new StoredSign
            {
                GlobalX = signTag.GetLong("globalX"),
                Y = signTag.GetInt("y"),
                Text = signTag.GetString("text")
            });
        }

        if (tag.ContainsKey("tileEntityData"))
        {
            using MemoryStream stream = new(tag.GetByteArray("tileEntityData"), writable: false);
            using BinaryReader reader = new(stream, Encoding.UTF8, leaveOpen: true);
            long chunkStartX = chunk.Coord.X * chunk.Width;
            int chunkStartY = chunk.Coord.Y * chunk.Height;
            int count = reader.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                ReadChunkPosition(reader, chunk, chunkStartX, chunkStartY, out long globalX, out int y);
                chunk.TileEntities.Add(new StoredTileEntity
                {
                    HasPosition = true,
                    GlobalX = globalX,
                    Y = y,
                    Tag = TagIO.Read(reader)
                });
            }
        }

        foreach (TagCompound pressurePlateTag in GetTagList(tag, "pressurePlates"))
        {
            chunk.PressurePlates.Add(new StoredPressurePlate
            {
                GlobalX = pressurePlateTag.GetLong("globalX"),
                Y = pressurePlateTag.GetInt("y")
            });
        }

        foreach (TagCompound npcTag in GetTagList(tag, "npcs"))
        {
            chunk.Npcs.Add(new StoredNpc
            {
                Tag = npcTag
            });
        }

        if (tag.ContainsKey("mapTileData"))
        {
            using MemoryStream stream = new(tag.GetByteArray("mapTileData"), writable: false);
            using BinaryReader reader = new(stream, Encoding.UTF8, leaveOpen: true);
            long chunkStartX = chunk.Coord.X * chunk.Width;
            int chunkStartY = chunk.Coord.Y * chunk.Height;
            int count = reader.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                ReadChunkPosition(reader, chunk, chunkStartX, chunkStartY, out long globalX, out int y);
                chunk.MapTiles.Add(new StoredMapTile
                {
                    GlobalX = globalX,
                    Y = y,
                    Type = reader.ReadUInt16(),
                    Light = reader.ReadByte(),
                    Color = reader.ReadByte(),
                    Tag = new TagCompound()
                });
            }
        }

        if (tag.ContainsKey("modTileData"))
        {
            using MemoryStream stream = new(tag.GetByteArray("modTileData"), writable: false);
            using BinaryReader reader = new(stream, Encoding.UTF8, leaveOpen: true);
            long chunkStartX = chunk.Coord.X * chunk.Width;
            int chunkStartY = chunk.Coord.Y * chunk.Height;
            int count = reader.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                ReadChunkPosition(reader, chunk, chunkStartX, chunkStartY, out long globalX, out int y);
                chunk.ModTiles.Add(new StoredModTileData
                {
                    GlobalX = globalX,
                    Y = y,
                    Tag = TagIO.Read(reader)
                });
            }
        }

        if (tag.ContainsKey("modContainerData"))
        {
            using MemoryStream stream = new(tag.GetByteArray("modContainerData"), writable: false);
            using BinaryReader reader = new(stream, Encoding.UTF8, leaveOpen: true);
            long chunkStartX = chunk.Coord.X * chunk.Width;
            int chunkStartY = chunk.Coord.Y * chunk.Height;
            int count = reader.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                ReadChunkPosition(reader, chunk, chunkStartX, chunkStartY, out long globalX, out int y);
                chunk.ModContainers.Add(new StoredModContainerData
                {
                    HasPosition = true,
                    GlobalX = globalX,
                    Y = y,
                    Tag = TagIO.Read(reader)
                });
            }
        }

        if (tag.ContainsKey("liquidData"))
        {
            using MemoryStream stream = new(tag.GetByteArray("liquidData"), writable: false);
            using BinaryReader reader = new(stream, Encoding.UTF8, leaveOpen: true);
            long chunkStartX = chunk.Coord.X * chunk.Width;
            int chunkStartY = chunk.Coord.Y * chunk.Height;
            int count = reader.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                ReadChunkPosition(reader, chunk, chunkStartX, chunkStartY, out long globalX, out int y);
                if (reader.BaseStream.Length - reader.BaseStream.Position < 4)
                {
                    throw new InvalidDataException("Stored liquid data is truncated.");
                }

                short kill = reader.ReadInt16();
                byte delay = reader.ReadByte();
                chunk.Liquids.Add(new StoredLiquid
                {
                    GlobalX = globalX,
                    Y = y,
                    Kill = kill,
                    Delay = delay,
                    Deferred = reader.ReadBoolean()
                });
            }
        }

        if (tag.ContainsKey("liquidBufferData"))
        {
            using MemoryStream stream = new(tag.GetByteArray("liquidBufferData"), writable: false);
            using BinaryReader reader = new(stream, Encoding.UTF8, leaveOpen: true);
            long chunkStartX = chunk.Coord.X * chunk.Width;
            int chunkStartY = chunk.Coord.Y * chunk.Height;
            int count = reader.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                ReadChunkPosition(reader, chunk, chunkStartX, chunkStartY, out long globalX, out int y);
                chunk.LiquidBuffers.Add(new StoredLiquidBuffer
                {
                    GlobalX = globalX,
                    Y = y
                });
            }
        }

        chunk.Dirty = false;
        return chunk;
    }

    private static uint ComputeChecksum(ReadOnlySpan<byte> data)
    {
        uint checksum = 2166136261;
        foreach (byte value in data)
        {
            checksum ^= value;
            checksum *= 16777619;
        }

        return checksum;
    }

    private static int ComputeTagChecksum(TagCompound tag)
    {
        TagCompound tagWithoutChecksum = (TagCompound)tag.Clone();
        tagWithoutChecksum.Remove(ChunkChecksumKey);
        using MemoryStream stream = new();
        TagIO.ToStream(tagWithoutChecksum, stream, compress: false);
        return unchecked((int)ComputeChecksum(stream.GetBuffer().AsSpan(0, (int)stream.Length)));
    }

    private static byte[] WriteTilesToBytes(ChunkData chunk)
    {
        using MemoryStream stream = new();
        using BinaryWriter writer = new(stream, Encoding.UTF8, leaveOpen: true);
        byte[] buffer = new byte[16];
        for (int x = 0; x < chunk.Width; x++)
        {
            for (int y = 0; y < chunk.Height; y++)
            {
                TileSnapshot tile = chunk[x, y];
                int length = WriteTile(buffer, tile);
                short repeatCount = 0;
                int nextY = y + 1;
                int remaining = chunk.Height - y - 1;
                bool allowsSaveCompressionBatching = !tile.HasTile
                    || (tile.TileType < TileID.Sets.AllowsSaveCompressionBatching.Length
                        && TileID.Sets.AllowsSaveCompressionBatching[tile.TileType]);
                while (remaining > 0 && allowsSaveCompressionBatching)
                {
                    TileSnapshot nextTile = chunk[x, nextY];
                    if (tile.HasTile != nextTile.HasTile
                        || tile.TileType != nextTile.TileType
                        || tile.WallType != nextTile.WallType
                        || tile.FrameX != nextTile.FrameX
                        || tile.FrameY != nextTile.FrameY
                        || tile.TileColor != nextTile.TileColor
                        || tile.WallColor != nextTile.WallColor
                        || tile.LiquidAmount != nextTile.LiquidAmount
                        || tile.LiquidKind != nextTile.LiquidKind
                        || tile.Slope != nextTile.Slope
                        || tile.HalfBlock != nextTile.HalfBlock
                        || tile.WireRed != nextTile.WireRed
                        || tile.WireBlue != nextTile.WireBlue
                        || tile.WireGreen != nextTile.WireGreen
                        || tile.WireYellow != nextTile.WireYellow
                        || tile.Actuator != nextTile.Actuator
                        || tile.Inactive != nextTile.Inactive
                        || tile.InvisibleBlock != nextTile.InvisibleBlock
                        || tile.InvisibleWall != nextTile.InvisibleWall
                        || tile.FullbrightBlock != nextTile.FullbrightBlock
                        || tile.FullbrightWall != nextTile.FullbrightWall)
                    {
                        break;
                    }

                    repeatCount++;
                    remaining--;
                    nextY++;
                }

                y += repeatCount;
                if (repeatCount > 0)
                {
                    buffer[length] = (byte)(repeatCount & 0xFF);
                    length++;
                    if (repeatCount > byte.MaxValue)
                    {
                        buffer[0] |= 0x80;
                        buffer[length] = (byte)((repeatCount & 0xFF00) >> 8);
                        length++;
                    }
                    else
                    {
                        buffer[0] |= 0x40;
                    }
                }

                writer.Write(buffer, 0, length);
            }
        }

        return stream.ToArray();
    }

    private static void ReadTilesFromBytes(ChunkData chunk, byte[] data)
    {
        using MemoryStream stream = new(data, writable: false);
        using BinaryReader reader = new(stream, Encoding.UTF8, leaveOpen: true);
        for (int x = 0; x < chunk.Width; x++)
        {
            for (int y = 0; y < chunk.Height; y++)
            {
                TileSnapshot tile = ReadTile(reader, out int repeatCount);
                chunk.SetTileWithoutDirty(x, y, tile);
                while (repeatCount > 0)
                {
                    y++;
                    repeatCount--;
                    chunk.SetTileWithoutDirty(x, y, tile);
                }
            }
        }
    }

    private static void WriteChunkPosition(BinaryWriter writer, ChunkData chunk, long chunkStartX, int chunkStartY, long globalX, int y)
    {
        long localX = globalX - chunkStartX;
        int localY = y - chunkStartY;
        if (localX < 0 || localX >= chunk.Width || localY < 0 || localY >= chunk.Height)
        {
            throw new InvalidDataException("Stored chunk object position is out of bounds.");
        }

        writer.Write((ushort)localX);
        writer.Write((ushort)localY);
    }

    private static void ReadChunkPosition(BinaryReader reader, ChunkData chunk, long chunkStartX, int chunkStartY, out long globalX, out int y)
    {
        int localX = reader.ReadUInt16();
        int localY = reader.ReadUInt16();
        if (localX < 0 || localX >= chunk.Width || localY < 0 || localY >= chunk.Height)
        {
            throw new InvalidDataException("Stored chunk object position is out of bounds.");
        }

        globalX = chunkStartX + localX;
        y = chunkStartY + localY;
    }

    private static int WriteTile(byte[] buffer, TileSnapshot tile)
    {
        int length = 4;
        byte flags3 = 0;
        byte flags2 = 0;
        byte flags1 = 0;
        byte header = 0;
        if (tile.HasTile)
        {
            header |= 2;
            buffer[length] = (byte)tile.TileType;
            length++;
            if (tile.TileType > byte.MaxValue)
            {
                buffer[length] = (byte)(tile.TileType >> 8);
                length++;
                header |= 0x20;
            }

            bool frameImportant = tile.TileType < Main.tileFrameImportant.Length && Main.tileFrameImportant[tile.TileType];
            if (frameImportant)
            {
                short frameX = tile.FrameX;
                if (tile.TileType == TileID.Mannequin || tile.TileType == TileID.Womannequin)
                {
                    int slot = frameX / 100;
                    int position = tile.FrameY / 18;
                    bool hasModArmor = position switch
                    {
                        0 => slot >= ArmorIDs.Head.Count,
                        1 => slot >= ArmorIDs.Body.Count,
                        2 => slot >= ArmorIDs.Legs.Count,
                        _ => false
                    };
                    if (hasModArmor)
                    {
                        frameX = (short)(frameX % 100);
                    }
                }

                buffer[length] = (byte)(frameX & 0xFF);
                length++;
                buffer[length] = (byte)((frameX & 0xFF00) >> 8);
                length++;
                buffer[length] = (byte)(tile.FrameY & 0xFF);
                length++;
                buffer[length] = (byte)((tile.FrameY & 0xFF00) >> 8);
                length++;
            }

            if (tile.TileColor != 0)
            {
                flags2 |= 8;
                buffer[length] = tile.TileColor;
                length++;
            }
        }

        if (tile.WallType != 0)
        {
            header |= 4;
            buffer[length] = (byte)tile.WallType;
            length++;
            if (tile.WallColor != 0)
            {
                flags2 |= 0x10;
                buffer[length] = tile.WallColor;
                length++;
            }
        }

        if (tile.LiquidAmount != 0)
        {
            if (tile.LiquidKind == LiquidKind.Shimmer)
            {
                flags2 |= 0x80;
                header |= 8;
            }
            else
            {
                header |= tile.LiquidKind switch
                {
                    LiquidKind.Lava => (byte)0x10,
                    LiquidKind.Honey => (byte)0x18,
                    _ => (byte)8
                };
            }

            buffer[length] = tile.LiquidAmount;
            length++;
        }

        if (tile.WireRed)
        {
            flags1 |= 2;
        }

        if (tile.WireBlue)
        {
            flags1 |= 4;
        }

        if (tile.WireGreen)
        {
            flags1 |= 8;
        }

        int blockType = tile.HalfBlock ? 16 : (tile.Slope != 0 ? (tile.Slope + 1) << 4 : 0);
        flags1 |= (byte)blockType;
        if (tile.Actuator)
        {
            flags2 |= 2;
        }

        if (tile.Inactive)
        {
            flags2 |= 4;
        }

        if (tile.WireYellow)
        {
            flags2 |= 0x20;
        }

        if (tile.WallType > byte.MaxValue)
        {
            buffer[length] = (byte)(tile.WallType >> 8);
            length++;
            flags2 |= 0x40;
        }

        if (tile.InvisibleBlock)
        {
            flags3 |= 2;
        }

        if (tile.InvisibleWall)
        {
            flags3 |= 4;
        }

        if (tile.FullbrightBlock)
        {
            flags3 |= 8;
        }

        if (tile.FullbrightWall)
        {
            flags3 |= 0x10;
        }

        int headerIndex = 3;
        if (flags3 != 0)
        {
            flags2 |= 1;
            buffer[headerIndex] = flags3;
            headerIndex--;
        }

        if (flags2 != 0)
        {
            flags1 |= 1;
            buffer[headerIndex] = flags2;
            headerIndex--;
        }

        if (flags1 != 0)
        {
            header |= 1;
            buffer[headerIndex] = flags1;
            headerIndex--;
        }

        buffer[headerIndex] = header;
        if (headerIndex != 0)
        {
            Array.Copy(buffer, headerIndex, buffer, 0, length - headerIndex);
            length -= headerIndex;
        }

        return length;
    }

    private static TileSnapshot ReadTile(BinaryReader reader, out int repeatCount)
    {
        byte flags2 = 0;
        byte flags3 = 0;
        byte flags1 = reader.ReadByte();
        if ((flags1 & 1) == 1)
        {
            flags2 = reader.ReadByte();
            if ((flags2 & 1) == 1)
            {
                flags3 = reader.ReadByte();
            }
        }

        TileSnapshot tile = default;
        if ((flags1 & 2) == 2)
        {
            tile.HasTile = true;
            tile.TileType = (flags1 & 0x20) == 0x20
                ? (ushort)(reader.ReadByte() | (reader.ReadByte() << 8))
                : reader.ReadByte();
            bool frameImportant = tile.TileType < Main.tileFrameImportant.Length && Main.tileFrameImportant[tile.TileType];
            if (frameImportant)
            {
                tile.FrameX = reader.ReadInt16();
                tile.FrameY = reader.ReadInt16();
                if (tile.TileType == TileID.ChristmasTree)
                {
                    tile.FrameY = 0;
                }
            }
            else
            {
                tile.FrameX = -1;
                tile.FrameY = -1;
            }

            if ((flags2 & 8) == 8)
            {
                tile.TileColor = reader.ReadByte();
            }
        }

        if ((flags1 & 4) == 4)
        {
            tile.WallType = reader.ReadByte();
            if (tile.WallType >= WallID.Count)
            {
                tile.WallType = 0;
            }

            if ((flags2 & 0x10) == 0x10)
            {
                tile.WallColor = reader.ReadByte();
            }
        }

        byte liquidType = (byte)((flags1 & 0x18) >> 3);
        if (liquidType != 0)
        {
            tile.LiquidAmount = reader.ReadByte();
            tile.LiquidKind = (flags2 & 0x80) == 0x80
                ? LiquidKind.Shimmer
                : liquidType switch
                {
                    2 => LiquidKind.Lava,
                    3 => LiquidKind.Honey,
                    _ => LiquidKind.Water
                };
        }

        if (flags2 > 1)
        {
            tile.Actuator = (flags2 & 2) == 2;
            tile.Inactive = (flags2 & 4) == 4;
            tile.WireYellow = (flags2 & 0x20) == 0x20;
            if ((flags2 & 0x40) == 0x40)
            {
                tile.WallType = (ushort)((reader.ReadByte() << 8) | tile.WallType);
            }
        }

        if (flags3 > 1)
        {
            tile.InvisibleBlock = (flags3 & 2) == 2;
            tile.InvisibleWall = (flags3 & 4) == 4;
            tile.FullbrightBlock = (flags3 & 8) == 8;
            tile.FullbrightWall = (flags3 & 0x10) == 0x10;
        }

        if (flags1 > 1)
        {
            tile.WireRed = (flags1 & 2) == 2;
            tile.WireBlue = (flags1 & 4) == 4;
            tile.WireGreen = (flags1 & 8) == 8;
            byte blockType = (byte)((flags1 & 0x70) >> 4);
            bool allowsSavedSlopes = tile.TileType < Main.tileSolid.Length && Main.tileSolid[tile.TileType];
            if (!allowsSavedSlopes && tile.TileType < TileID.Sets.NonSolidSaveSlopes.Length)
            {
                allowsSavedSlopes = TileID.Sets.NonSolidSaveSlopes[tile.TileType];
            }

            if (blockType == 1 && allowsSavedSlopes)
            {
                tile.HalfBlock = true;
            }
            else if (blockType > 1 && allowsSavedSlopes)
            {
                tile.Slope = (byte)(blockType - 1);
            }
        }

        repeatCount = (byte)((flags1 & 0xC0) >> 6) switch
        {
            0 => 0,
            1 => reader.ReadByte(),
            _ => reader.ReadInt16()
        };
        return tile;
    }

    private static List<TagCompound> GetTagList(TagCompound tag, string key)
    {
        return tag.ContainsKey(key) ? new List<TagCompound>(tag.GetList<TagCompound>(key)) : new List<TagCompound>();
    }
}
