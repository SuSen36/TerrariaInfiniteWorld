using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

/// <summary>
/// Persistence boundary for chunk sidecar data.
/// </summary>
public interface IChunkStore
{
    bool Exists(ChunkCoord coord);

    ChunkData? Load(ChunkCoord coord);

    void Save(ChunkData chunk);
}
