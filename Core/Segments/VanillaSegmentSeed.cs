namespace TerrariaInfiniteWorld.Core.Segments;

/// <summary>
/// segment 种子派生工具。使用 SplitMix64 风格的哈希函数，
/// 从世界种子和 segment 索引派生出确定性的非负 int 种子。
/// </summary>
public static class VanillaSegmentSeed
{
    /// <summary>从世界种子和 segment 索引派生确定性种子。</summary>
    public static int Derive(int worldSeed, long segmentIndex)
    {
        unchecked
        {
            long value = worldSeed;
            value ^= segmentIndex * -7046029254386353131L;
            value = (value ^ (value >> 30)) * -4658895280553007687L;
            value = (value ^ (value >> 27)) * -7723592293110705685L;
            value ^= value >> 31;
            return (int)(value & int.MaxValue);
        }
    }
}
