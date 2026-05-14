using System.Collections.Generic;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

public sealed class DirtyChunkTracker
{
    private readonly HashSet<ChunkCoord> _dirtyChunks = [];

    public IReadOnlyCollection<ChunkCoord> DirtyChunks => _dirtyChunks;

    public void MarkDirty(ChunkCoord coord)
    {
        _dirtyChunks.Add(coord);
    }

    public void MarkClean(ChunkCoord coord)
    {
        _dirtyChunks.Remove(coord);
    }

    public bool IsDirty(ChunkCoord coord)
    {
        return _dirtyChunks.Contains(coord);
    }

    public void Clear()
    {
        _dirtyChunks.Clear();
    }
}
