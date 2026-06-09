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

    public void LoadWorldData(TagCompound tag)
    {
        _chunks.Clear();
        if (!tag.ContainsKey(ChunksKey))
        {
            return;
        }

        foreach (TagCompound chunkTag in tag.GetList<TagCompound>(ChunksKey))
        {
            ChunkData chunk = ChunkSerializer.LoadTag(chunkTag);
            chunk.Dirty = false;
            _chunks[chunk.Coord] = chunk;
        }
    }

    public void SaveWorldData(TagCompound tag)
    {
        if (_chunks.Count == 0)
        {
            return;
        }

        List<TagCompound> chunks = new();
        foreach (ChunkData chunk in _chunks.Values)
        {
            chunks.Add(ChunkSerializer.SaveTag(chunk));
        }

        if (chunks.Count == 0)
        {
            return;
        }

        tag[ChunksKey] = chunks;
    }
}
