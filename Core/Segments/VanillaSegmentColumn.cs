namespace TerrariaInfiniteWorld.Core.Segments;

/// <summary>将全局 X 映射到的 segment 内源列：segment 索引 + 源 X 偏移。</summary>
public readonly record struct VanillaSegmentColumn(long SegmentIndex, int SourceX);
