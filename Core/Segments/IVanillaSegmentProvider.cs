using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Segments;

/// <summary>
/// segment 数据提供者接口，负责准备、预取 segment 及加载其中的 chunk。
/// </summary>
public interface IVanillaSegmentProvider
{
    /// <summary>获取指定 segment 的随机种子。</summary>
    int GetSegmentSeed(long segmentIndex);

    /// <summary>确保指定 segment 已就绪。</summary>
    void EnsureSegment(long segmentIndex);

    /// <summary>预取指定 segment（非阻塞，可能异步缓存）。</summary>
    void PrefetchSegment(long segmentIndex);

    /// <summary>验证两个相邻 segment 的接缝（seam）数据一致性。</summary>
    void ValidateSeam(VanillaSegmentSeam seam);

    /// <summary>从指定 segment 加载模板 chunk 数据。</summary>
    ChunkData? LoadChunk(long segmentIndex, ChunkCoord sourceCoord);
}
