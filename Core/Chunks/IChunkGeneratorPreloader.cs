using System.Collections.Generic;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

public interface IChunkGeneratorPreloader
{
    void Prepare(IReadOnlyCollection<ChunkCoord> coords, ChunkGeometry geometry);
}
