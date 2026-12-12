using System;
using System.Collections.Generic;
using Terraria.ModLoader.IO;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

/// <summary>
/// 基于 tModLoader 世界数据（.twld）的 chunk 持久化后端。
/// chunk 数据统一保存在 `.twld` 中。
/// </summary>
public sealed class TwldChunkStore : IChunkStore
{
    private const string ChunksKey = "chunks";
    private readonly object _sync = new();
    private Dictionary<ChunkCoord, ChunkData> _chunks = new();

    public bool Exists(ChunkCoord coord)
    {
        lock (_sync)
        {
            return _chunks.ContainsKey(coord);
        }
    }

    // 只复制一个值。不能把存储持有的区块或其可变对象交给读取方。
    internal TileSnapshot? ReadTile(GlobalTilePosition position, ChunkGeometry geometry)
    {
        ChunkCoord coord = geometry.GetChunkCoord(position.X, position.Y);
        TileSnapshot? result = null;
        lock (_sync)
        {
            if (_chunks.TryGetValue(coord, out ChunkData? chunk) && chunk.Generated &&
                chunk.Width == geometry.Width && chunk.Height == geometry.Height)
                result = chunk[geometry.GetLocalX(position.X), geometry.GetLocalY(position.Y)];
        }
        return result;
    }

    public ChunkData? Load(ChunkCoord coord)
    {
        ChunkData? chunk;
        lock (_sync)
        {
            _chunks.TryGetValue(coord, out chunk);
        }
        return chunk?.CloneClean();
    }

    public void Save(ChunkData chunk)
    {
        SaveOwnedChunk(chunk.CloneClean());
        chunk.Dirty = false;
    }

    // 提交后，调用方移交区块所有权。后续写入必须从 Load 取得独立副本。
    internal void SaveOwnedChunk(ChunkData chunk)
    {
        chunk.Dirty = false;
        lock (_sync)
        {
            _chunks[chunk.Coord] = chunk;
        }
    }

    public void Remove(IReadOnlySet<ChunkCoord> coords)
    {
        lock (_sync)
        {
            foreach (ChunkCoord coord in coords)
            {
                _chunks.Remove(coord);
            }
        }
    }

    public int LoadWorldData(TagCompound tag, out bool chunksContainerCorrupted)
    {
        Dictionary<ChunkCoord, ChunkData> loaded = new();
        chunksContainerCorrupted = false;
        IList<TagCompound> chunkTags = Array.Empty<TagCompound>();
        if (tag.ContainsKey(ChunksKey))
        {
            try
            {
                chunkTags = tag.GetList<TagCompound>(ChunksKey);
            }
            catch (Exception)
            {
                chunksContainerCorrupted = true;
            }
        }

        int skippedChunkCount = 0;
        foreach (TagCompound chunkTag in chunkTags)
        {
            try
            {
                ChunkData chunk = ChunkSerializer.LoadTag(chunkTag);
                chunk.Dirty = false;
                loaded[chunk.Coord] = chunk;
            }
            catch (Exception)
            {
                skippedChunkCount++;
            }
        }

        lock (_sync)
        {
            _chunks = loaded;
        }
        return skippedChunkCount;
    }

    public void SaveWorldData(TagCompound tag)
    {
        SaveWorldData(tag, excludedCoords: null);
    }

    public void SaveWorldData(TagCompound tag, IReadOnlySet<ChunkCoord>? excludedCoords,
        IReadOnlyList<ChunkData>? completedChunks = null)
    {
        // 在存储快照中合并尚未提交的预取结果，以存储中的快照为准。
        ChunkData[] snapshot;
        lock (_sync)
        {
            List<ChunkData> chunksToSave = new(_chunks.Values);
            if (completedChunks != null)
            {
                foreach (ChunkData chunk in completedChunks)
                {
                    if (chunk.Generated && !_chunks.ContainsKey(chunk.Coord))
                        chunksToSave.Add(chunk);
                }
            }
            snapshot = chunksToSave.ToArray();
        }

        List<TagCompound> chunks = new(snapshot.Length);
        foreach (ChunkData chunk in snapshot)
        {
            if (excludedCoords?.Contains(chunk.Coord) == true)
            {
                continue;
            }

            chunks.Add(ChunkSerializer.SaveTag(chunk));
        }

        if (chunks.Count != 0)
        {
            tag[ChunksKey] = chunks;
        }
    }
}
