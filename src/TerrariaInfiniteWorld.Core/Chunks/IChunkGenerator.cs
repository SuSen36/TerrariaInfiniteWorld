using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

public interface IChunkGenerator
{
    ChunkData Generate(ChunkCoord coord, ChunkGeometry geometry);
}
