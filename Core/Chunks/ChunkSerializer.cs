using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader.IO;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.Persistence;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

/// <summary>
/// 将 <see cref="ChunkData"/> 与 `.twld` 中的 <see cref="TagCompound"/> 互相转换。
/// </summary>
public static class ChunkSerializer
{
    private const int LegacyLiquidFormat = 7;
    private const int ChunkFormatVersion = 8;
    private const byte LiquidMask = 0x18;
    private const byte WaterPayload = 0x08;
    private const byte ByteLiquidPayload = 0x10;
    private const byte WideLiquidPayload = 0x18;
    private const byte LegacyShimmer = 0x80;
    private const string ChunkChecksumKey = "checksum";

    public static TagCompound SaveTag(ChunkData chunk)
    {
        List<TagCompound> chests = new(chunk.Chests.Count);
        foreach (StoredChest chest in chunk.Chests)
        {
            List<TagCompound> items = new(chest.Items.Length);
            for (int i = 0; i < chest.Items.Length; i++)
            {
                TagCompound? item = chest.Items[i];
                if (item == null || item.Count == 0)
                {
                    continue;
                }

                TagCompound itemTag = (TagCompound)item.Clone();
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
        foreach (GlobalTilePosition pressurePlate in chunk.PressurePlates)
        {
            pressurePlates.Add(new TagCompound
            {
                ["globalX"] = pressurePlate.X,
                ["y"] = pressurePlate.Y
            });
        }

        byte[] modTileData = WriteTileData(chunk, chunk.ModTiles);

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

        byte[] tileEntityData = WriteTileData(chunk, chunk.TileEntities);
        byte[] modContainerData = WriteTileData(chunk, chunk.ModContainers);

        TagCompound chunkTag = new()
        {
            ["coordX"] = chunk.Coord.X,
            ["coordY"] = chunk.Coord.Y,
            ["width"] = chunk.Width,
            ["height"] = chunk.Height,
            ["generated"] = chunk.Generated,
            ["generationStage"] = (int)chunk.GenerationStage,
            ["generatorVersion"] = chunk.GeneratorVersion,
            ["heightTopNonAir"] = WriteIntArray(chunk.HeightTopNonAir),
            ["heightTopSolid"] = WriteIntArray(chunk.HeightTopSolid),
            ["biomeMap"] = WriteBiomeMap(chunk.BiomeMap),
            ["chunkFormatVersion"] = ChunkFormatVersion,
            ["tiles"] = WriteTilesToBytes(chunk)
        };
        if (chunk.StructureOrigins.Count != 0)
        {
            List<TagCompound> origins = new(chunk.StructureOrigins.Count);
            foreach (var origin in chunk.StructureOrigins)
            {
                origins.Add(new TagCompound
                {
                    ["type"] = (int)origin.Type,
                    ["originX"] = origin.OriginX,
                    ["originY"] = origin.OriginY,
                    ["width"] = origin.Width,
                    ["height"] = origin.Height,
                    ["seedHash"] = origin.SeedHash
                });
            }
            chunkTag["structureOrigins"] = origins;
        }

        if (chunk.StructureReferences.Count != 0)
        {
            List<TagCompound> refs = new(chunk.StructureReferences.Count);
            foreach (var r in chunk.StructureReferences)
            {
                refs.Add(new TagCompound
                {
                    ["type"] = (int)r.Type,
                    ["originChunkX"] = r.OriginChunkX,
                    ["originX"] = r.OriginX
                });
            }
            chunkTag["structureReferences"] = refs;
        }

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

        if (chunk.Npcs.Count != 0)
        {
            chunkTag["npcs"] = new List<TagCompound>(chunk.Npcs);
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

        // 独立的可选平面保持 v7 主记录的 RLE 与字段语义。无墙的格子也可能有帧。
        byte[]? wallFrames = null;
        for (int x = 0; x < chunk.Width; x++)
        {
            for (int y = 0; y < chunk.Height; y++)
            {
                ushort bits = chunk[x, y].WallFrameBits;
                if (bits > 511) throw new InvalidDataException("Invalid packed wall frame.");
                if (bits == 0) continue;
                wallFrames ??= new byte[checked(chunk.Width * chunk.Height * 2)];
                int offset = (x * chunk.Height + y) * 2;
                wallFrames[offset] = (byte)bits;
                wallFrames[offset + 1] = (byte)(bits >> 8);
            }
        }
        if (wallFrames != null) chunkTag["wallFrames"] = wallFrames;
        // 主记录省略非重要帧与空格底层类型。附加平面只在该字段与解码缺省值不同时出现。
        byte[]? frameState = null;
        int[]? frameX = null, frameY = null;
        int[]? inactiveTypes = null;
        int count = checked(chunk.Width * chunk.Height);
        for (int x = 0; x < chunk.Width; x++)
        {
            for (int y = 0; y < chunk.Height; y++)
            {
                TileSnapshot tile = chunk[x, y];
                int index = x * chunk.Height + y;
                if (tile.TileFrameNumber > 3) throw new InvalidDataException("Invalid tile metadata.");
                byte state = (byte)(tile.TileFrameNumber | (tile.CheckingLiquid ? 32 : 0));
                if (state != 0) (frameState ??= new byte[count])[index] = state;
                if (!tile.HasTile && tile.TileType != 0) (inactiveTypes ??= new int[count])[index] = unchecked((short)tile.TileType);
                if (tile.HasTile && tile.TileType < Main.tileFrameImportant.Length && Main.tileFrameImportant[tile.TileType]) continue;
                short baseline = tile.HasTile ? (short)-1 : (short)0;
                if (tile.FrameX != baseline) (frameX ??= new int[count])[index] = (short)(tile.FrameX ^ baseline);
                if (tile.FrameY != baseline) (frameY ??= new int[count])[index] = (short)(tile.FrameY ^ baseline);
            }
        }
        if (frameState != null) chunkTag["tileFrameState"] = frameState;
        if (inactiveTypes != null) chunkTag["inactiveTypes"] = inactiveTypes;
        if (frameX != null) chunkTag["tileFrameXorX"] = frameX;
        if (frameY != null) chunkTag["tileFrameXorY"] = frameY;
        chunkTag[ChunkChecksumKey] = ComputeTagChecksum(chunkTag);
        return chunkTag;
    }

    public static ChunkData LoadTag(TagCompound tag)
    {
        int version = tag.ContainsKey("chunkFormatVersion") ? tag.GetInt("chunkFormatVersion") : -1;
        if (version is not (LegacyLiquidFormat or ChunkFormatVersion))
        {
            throw new InvalidDataException("Unsupported chunk format version.");
        }

        if (!tag.ContainsKey(ChunkChecksumKey) || tag.GetInt(ChunkChecksumKey) != ComputeTagChecksum(tag))
        {
            throw new InvalidDataException("Stored chunk checksum does not match its payload.");
        }

        ChunkData chunk = new(new ChunkCoord(tag.GetLong("coordX"), tag.GetInt("coordY")), tag.GetInt("width"), tag.GetInt("height"))
        {
            Generated = tag.GetBool("generated"),
            GenerationStage = (ChunkGenerationStage)tag.GetInt("generationStage"),
            GeneratorVersion = tag.GetInt("generatorVersion")
        };

        ReadTilesFromBytes(chunk, (tag.GetByteArray("tiles"), version == LegacyLiquidFormat));

        if (tag.ContainsKey("wallFrames"))
        {
            byte[] frames = tag.GetByteArray("wallFrames");
            if (frames.Length != checked(chunk.Width * chunk.Height * 2)) throw new InvalidDataException("Invalid wall frame plane size.");
            for (int offset = 0; offset < frames.Length; offset += 2)
            {
                ushort bits = (ushort)(frames[offset] | frames[offset + 1] << 8);
                if (bits == 0) continue;
                if (bits > 511) throw new InvalidDataException("Invalid packed wall frame.");
                int x = offset / 2 / chunk.Height, y = offset / 2 % chunk.Height;
                TileSnapshot tile = chunk[x, y];
                tile.WallFrameBits = bits;
                chunk.SetTileWithoutDirty(x, y, tile);
            }
        }
        if (tag.ContainsKey("tileFrameState") || tag.ContainsKey("inactiveTypes") || tag.ContainsKey("tileFrameXorX") || tag.ContainsKey("tileFrameXorY"))
        {
            byte[]? state = tag.ContainsKey("tileFrameState") ? tag.GetByteArray("tileFrameState") : null;
            int[]? types = tag.ContainsKey("inactiveTypes") ? tag.GetIntArray("inactiveTypes") : null;
            int[]? dx = tag.ContainsKey("tileFrameXorX") ? tag.GetIntArray("tileFrameXorX") : null;
            int[]? dy = tag.ContainsKey("tileFrameXorY") ? tag.GetIntArray("tileFrameXorY") : null;
            int count = checked(chunk.Width * chunk.Height);
            if ((state?.Length ?? count) != count || (types?.Length ?? count) != count || (dx?.Length ?? count) != count || (dy?.Length ?? count) != count)
                throw new InvalidDataException("Invalid tile metadata plane size.");
            for (int index = 0; index < count; index++)
            {
                int x = index / chunk.Height, y = index % chunk.Height;
                TileSnapshot tile = chunk[x, y];
                byte value = state?[index] ?? 0;
                int dryKind = (value >> 2) & 7;
                if ((value & 192) != 0 || dryKind > LiquidID.Shimmer + 1 || dryKind != 0 && (version != LegacyLiquidFormat || tile.LiquidAmount != 0))
                    throw new InvalidDataException("Invalid tile metadata.");
                tile.TileFrameNumber = (byte)(value & 3);
                tile.CheckingLiquid = (value & 32) != 0;
                // v7 在干格状态中以 0 表示默认类型，其余值为原始 ID + 1。
                if (dryKind != 0) tile.LiquidType = (ushort)(dryKind - 1);
                if (!tile.HasTile && types != null) tile.TileType = unchecked((ushort)types[index]);
                if (dx != null) tile.FrameX ^= checked((short)dx[index]);
                if (dy != null) tile.FrameY ^= checked((short)dy[index]);
                chunk.SetTileWithoutDirty(x, y, tile);
            }
        }
        int width = chunk.Width;
        int[] nonAir = ReadIntArray(tag.GetByteArray("heightTopNonAir"), width);
        int[] solid = ReadIntArray(tag.GetByteArray("heightTopSolid"), width);
        Array.Copy(nonAir, chunk.HeightTopNonAir, width);
        Array.Copy(solid, chunk.HeightTopSolid, width);
        ReadBiomeMap(tag.GetByteArray("biomeMap"), chunk.BiomeMap);

        foreach (TagCompound originTag in GetTagList(tag, "structureOrigins"))
        {
            StructureType type = (StructureType)originTag.GetInt("type");
            int seedHash = originTag.GetInt("seedHash");
            bool islandLayout = type == StructureType.FloatingIsland;
            chunk.StructureOrigins.Add(new StructureOrigin(
                type: type,
                originX: originTag.GetLong("originX"),
                originY: originTag.GetInt("originY"),
                width: originTag.GetInt("width"),
                height: originTag.GetInt("height"),
                seedHash: seedHash, isSkyLake: islandLayout && (seedHash & 1) != 0,
                islandStyle: islandLayout ? (seedHash >> 1) & 7 : 0));
        }

        foreach (TagCompound refTag in GetTagList(tag, "structureReferences"))
        {
            chunk.StructureReferences.Add(new StructureReference(
                type: (StructureType)refTag.GetInt("type"),
                originChunkX: refTag.GetLong("originChunkX"),
                originX: refTag.GetLong("originX")));
        }

        Span<int> slotSources = stackalloc int[Chest.maxItems];
        foreach (TagCompound chestTag in GetTagList(tag, "chests"))
        {
            IList<TagCompound> itemTags = chestTag.ContainsKey("items") ? chestTag.GetList<TagCompound>("items") : Array.Empty<TagCompound>();
            int count = 0;
            if (itemTags.Count > 0) slotSources.Fill(-1);
            for (int i = 0; i < itemTags.Count; i++)
            {
                TagCompound item = itemTags[i];
                int slot = item.ContainsKey("slot") ? item.GetShort("slot") : i;
                if (slot < 0 || slot >= Chest.maxItems) continue;
                // 旧档可能乱序或重复写入同一槽，仍以最后一条有效记录为准。
                slotSources[slot] = i;
                count = Math.Max(count, slot + 1);
            }

            TagCompound?[] items = count == 0 ? Array.Empty<TagCompound?>() : new TagCompound?[count];
            for (int slot = 0; slot < count; slot++)
            {
                int source = slotSources[slot];
                if (source < 0) continue;
                TagCompound itemTag = (TagCompound)itemTags[source].Clone();
                itemTag.Remove("slot");
                items[slot] = itemTag;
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

        void ReadTileData(string key, List<StoredTileData> entries)
        {
            using MemoryStream stream = new(tag.GetByteArray(key), writable: false);
            using BinaryReader reader = new(stream, Encoding.UTF8, leaveOpen: true);
            long chunkStartX = chunk.Coord.X * chunk.Width;
            int chunkStartY = chunk.Coord.Y * chunk.Height;
            int count = reader.ReadInt32();
            if (count < 0) throw new InvalidDataException($"Invalid {key} count.");
            for (int i = 0; i < count; i++)
            {
                ReadChunkPosition(reader, chunk, chunkStartX, chunkStartY, out long globalX, out int y);
                entries.Add(new StoredTileData(globalX, y, TagIO.Read(reader)));
            }
            if (stream.Position != stream.Length) throw new InvalidDataException($"Trailing {key} payload.");
        }

        if (tag.ContainsKey("tileEntityData"))
            ReadTileData("tileEntityData", chunk.TileEntities);

        foreach (TagCompound pressurePlateTag in GetTagList(tag, "pressurePlates"))
        {
            chunk.PressurePlates.Add(new GlobalTilePosition(pressurePlateTag.GetLong("globalX"), pressurePlateTag.GetInt("y")));
        }

        if (tag.ContainsKey("npcs"))
            chunk.Npcs.AddRange(tag.GetList<TagCompound>("npcs"));

        if (tag.ContainsKey("modTileData"))
            ReadTileData("modTileData", chunk.ModTiles);

        if (tag.ContainsKey("modContainerData"))
            ReadTileData("modContainerData", chunk.ModContainers);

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

    private static byte[] WriteIntArray(int[] array)
    {
        byte[] buffer = new byte[array.Length * 4];
        for (int i = 0; i < array.Length; i++)
        {
            BitConverter.TryWriteBytes(buffer.AsSpan(i * 4), array[i]);
        }
        return buffer;
    }

    private static int[] ReadIntArray(byte[] data, int expectedLength)
    {
        if (data.Length != expectedLength * 4)
        {
            throw new InvalidDataException($"Int array length mismatch: expected {expectedLength * 4}, got {data.Length}");
        }

        int[] result = new int[expectedLength];
        for (int i = 0; i < expectedLength; i++)
        {
            result[i] = BitConverter.ToInt32(data, i * 4);
        }
        return result;
    }

    private static byte[] WriteBiomeMap(BiomeType[,] map)
    {
        int width = map.GetLength(0);
        int height = map.GetLength(1);
        byte[] buffer = new byte[width * height];
        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                buffer[y * width + x] = (byte)map[x, y];
            }
        }
        return buffer;
    }

    private static void ReadBiomeMap(byte[] data, BiomeType[,] map)
    {
        int width = map.GetLength(0);
        int height = map.GetLength(1);
        if (data.Length != width * height)
        {
            throw new InvalidDataException($"Biome map size mismatch: expected {width * height}, got {data.Length}");
        }
        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                map[x, y] = (BiomeType)data[y * width + x];
            }
        }
    }

    private static byte[] WriteTilesToBytes(ChunkData chunk)
    {
        using MemoryStream stream = new();
        using BinaryWriter writer = new(stream, Encoding.UTF8, leaveOpen: true);
        // 四级标头、带帧和颜色的图格、宽墙与颜色、液量与宽 ID、两字节重复数。
        byte[] buffer = new byte[4 + 7 + 3 + 3 + 2];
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
                        || tile.LiquidType != nextTile.LiquidType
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

    private static void ReadTilesFromBytes(ChunkData chunk, (byte[] Data, bool Legacy) payload)
    {
        using MemoryStream stream = new(payload.Data, writable: false);
        using BinaryReader reader = new(stream, Encoding.UTF8, leaveOpen: true);
        for (int x = 0; x < chunk.Width; x++)
        {
            for (int y = 0; y < chunk.Height; y++)
            {
                (TileSnapshot tile, int repeatCount) = ReadTile(reader, payload.Legacy);
                if ((uint)repeatCount >= chunk.Height - y)
                    throw new InvalidDataException("Invalid tile run length.");
                chunk.SetTileWithoutDirty(x, y, tile);
                while (repeatCount > 0)
                {
                    y++;
                    repeatCount--;
                    chunk.SetTileWithoutDirty(x, y, tile);
                }
            }
        }
        if (stream.Position != stream.Length)
            throw new InvalidDataException("Trailing tile payload.");
    }

    private static byte[] WriteTileData(ChunkData chunk, List<StoredTileData> entries)
    {
        byte[] data = [];
        if (entries.Count != 0)
        {
            using MemoryStream stream = new();
            using BinaryWriter writer = new(stream, Encoding.UTF8, leaveOpen: true);
            long chunkStartX = chunk.Coord.X * chunk.Width;
            int chunkStartY = chunk.Coord.Y * chunk.Height;
            writer.Write(entries.Count);
            foreach (StoredTileData entry in entries)
            {
                WriteChunkPosition(writer, chunk, chunkStartX, chunkStartY, entry.GlobalX, entry.Y);
                TagIO.Write(entry.Tag, writer);
            }
            data = stream.ToArray();
        }
        return data;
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

        // v8 将类型和液量一起按列游程压缩。默认干格不写，水只写液量，其他类型即使干燥也写原值。
        if (tile.LiquidType != LiquidID.Water)
        {
            bool wide = tile.LiquidType > byte.MaxValue;
            header |= wide ? WideLiquidPayload : ByteLiquidPayload;
            buffer[length++] = tile.LiquidAmount;
            buffer[length++] = (byte)tile.LiquidType;
            if (wide)
                buffer[length++] = (byte)(tile.LiquidType >> 8);
        }
        else if (tile.LiquidAmount != 0)
        {
            header |= WaterPayload;
            buffer[length++] = tile.LiquidAmount;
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

    private static (TileSnapshot Tile, int RepeatCount) ReadTile(BinaryReader reader, bool legacy)
    {
        byte header = reader.ReadByte();
        byte flags1 = (header & 1) != 0 ? reader.ReadByte() : (byte)0;
        byte flags2 = (flags1 & 1) != 0 ? reader.ReadByte() : (byte)0;
        byte flags3 = (flags2 & 1) != 0 ? reader.ReadByte() : (byte)0;

        TileSnapshot tile = default;
        if ((header & 2) == 2)
        {
            tile.HasTile = true;
            tile.TileType = (header & 0x20) == 0x20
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

        if ((header & 4) == 4)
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

        int liquid = header & LiquidMask;
        if ((flags2 & LegacyShimmer) != 0 && (!legacy || liquid != WaterPayload))
            throw new InvalidDataException("Invalid shimmer flag.");
        if (liquid != 0)
        {
            tile.LiquidAmount = reader.ReadByte();
            if (legacy)
                tile.LiquidType = (ushort)(((flags2 & LegacyShimmer) != 0) ? LiquidID.Shimmer : (liquid >> 3) - 1);
            else if (liquid != WaterPayload)
                tile.LiquidType = liquid == WideLiquidPayload ? reader.ReadUInt16() : reader.ReadByte();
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

        int repeatCount = (byte)((header & 0xC0) >> 6) switch
        {
            0 => 0,
            1 => reader.ReadByte(),
            _ => reader.ReadInt16()
        };
        return (tile, repeatCount);
    }

    private static List<TagCompound> GetTagList(TagCompound tag, string key)
    {
        return tag.ContainsKey(key) ? new List<TagCompound>(tag.GetList<TagCompound>(key)) : new List<TagCompound>();
    }
}
