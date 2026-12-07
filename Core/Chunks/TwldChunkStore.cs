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
        ChunkData stored = chunk.CloneClean();
        stored.Dirty = false;
        lock (_sync)
        {
            _chunks[stored.Coord] = stored;
        }
        chunk.Dirty = false;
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

    public void SaveWorldData(TagCompound tag, IReadOnlySet<ChunkCoord>? excludedCoords)
    {
        // Save 始终替换整个区块快照；导出只在取引用时持锁，序列化期间仍可接收新区块。
        ChunkData[] snapshot;
        lock (_sync)
        {
            snapshot = new ChunkData[_chunks.Count];
            _chunks.Values.CopyTo(snapshot, 0);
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
