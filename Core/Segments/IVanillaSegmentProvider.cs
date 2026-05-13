using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Segments;

public interface IVanillaSegmentProvider
{
    int GetSegmentSeed(long segmentIndex);

    bool EnsureSegment(long segmentIndex);

    void PrefetchSegment(long segmentIndex);

    void ValidateSeam(VanillaSegmentSeam seam);

    ChunkData? LoadChunk(long segmentIndex, ChunkCoord sourceCoord);

    void SaveGeneratedChunk(ChunkData chunk);
}
