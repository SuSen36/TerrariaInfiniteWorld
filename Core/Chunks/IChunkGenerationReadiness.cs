using System.Collections.Generic;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

public interface IChunkGenerationReadiness
{
	bool EnsureReady(IReadOnlyCollection<ChunkCoord> coords, ChunkGeometry geometry);
}
