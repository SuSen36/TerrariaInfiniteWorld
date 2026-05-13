using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

public interface IChunkStore
{
    bool Exists(ChunkCoord coord);

    ChunkData? Load(ChunkCoord coord);

    void Save(ChunkData chunk);
}
