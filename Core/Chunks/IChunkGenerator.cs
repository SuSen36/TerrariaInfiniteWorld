using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

/// <summary>
/// Creates chunks that have no persisted sidecar data yet.
/// </summary>
public interface IChunkGenerator
{
    ChunkData Generate(ChunkCoord coord, ChunkGeometry geometry);
}
