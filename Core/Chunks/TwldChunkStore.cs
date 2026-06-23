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
    private readonly Dictionary<ChunkCoord, ChunkData> _chunks = new();

    public bool Exists(ChunkCoord coord)
    {
        return _chunks.ContainsKey(coord);
    }

    public ChunkData? Load(ChunkCoord coord)
    {
        return _chunks.TryGetValue(coord, out ChunkData? chunk)
            ? chunk.CloneClean()
            : null;
    }

    public void Save(ChunkData chunk)
    {
        ChunkData stored = chunk.CloneClean();
        stored.Dirty = false;
        _chunks[stored.Coord] = stored;
        chunk.Dirty = false;
    }

    public void Remove(IReadOnlySet<ChunkCoord> coords)
    {
        foreach (ChunkCoord coord in coords)
        {
            _chunks.Remove(coord);
        }
    }

    public int LoadWorldData(TagCompound tag, out bool chunksContainerCorrupted)
    {
        _chunks.Clear();
        chunksContainerCorrupted = false;
        if (!tag.ContainsKey(ChunksKey))
        {
            return 0;
        }

        IList<TagCompound> chunkTags;
        try
        {
            chunkTags = tag.GetList<TagCompound>(ChunksKey);
        }
        catch (Exception)
        {
            chunksContainerCorrupted = true;
            return 0;
        }

        int skippedChunkCount = 0;
        foreach (TagCompound chunkTag in chunkTags)
        {
            try
            {
                ChunkData chunk = ChunkSerializer.LoadTag(chunkTag);
                chunk.Dirty = false;
                _chunks[chunk.Coord] = chunk;
            }
            catch (Exception)
            {
                skippedChunkCount++;
            }
        }

        return skippedChunkCount;
    }

    public void SaveWorldData(TagCompound tag)
    {
        SaveWorldData(tag, excludedCoords: null);
    }

    public void SaveWorldData(TagCompound tag, IReadOnlySet<ChunkCoord>? excludedCoords)
    {
        if (_chunks.Count == 0)
        {
            return;
        }

        List<TagCompound> chunks = new(_chunks.Count);
        foreach (ChunkData chunk in _chunks.Values)
        {
            if (excludedCoords?.Contains(chunk.Coord) == true)
            {
                continue;
            }

            chunks.Add(ChunkSerializer.SaveTag(chunk));
        }

        if (chunks.Count == 0)
        {
            return;
        }

        tag[ChunksKey] = chunks;
    }
}
