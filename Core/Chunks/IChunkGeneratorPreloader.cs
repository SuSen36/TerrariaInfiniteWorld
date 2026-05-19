using System.Collections.Generic;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

/// <summary>
/// Allows generators to warm source segments before a batch of chunks is restored or saved.
/// </summary>
public interface IChunkGeneratorPreloader
{
    void Prepare(IReadOnlyCollection<ChunkCoord> coords, ChunkGeometry geometry);
}
