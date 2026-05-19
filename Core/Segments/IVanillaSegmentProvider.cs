using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Segments;

/// <summary>
/// Supplies vanilla-sized source worlds used as templates for infinite horizontal segments.
/// </summary>
public interface IVanillaSegmentProvider
{
    int GetSegmentSeed(long segmentIndex);

    void EnsureSegment(long segmentIndex);

    void PrefetchSegment(long segmentIndex);

    void ValidateSeam(VanillaSegmentSeam seam);

    ChunkData? LoadChunk(long segmentIndex, ChunkCoord sourceCoord);
}
