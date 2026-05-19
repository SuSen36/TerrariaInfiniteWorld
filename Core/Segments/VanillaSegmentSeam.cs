namespace TerrariaInfiniteWorld.Core.Segments;

/// <summary>两个相邻 segment 的接缝信息，用于验证拼接处数据一致。</summary>
public readonly record struct VanillaSegmentSeam(long LeftSegmentIndex, long RightSegmentIndex, int LeftSourceX, int RightSourceX);
