namespace TerrariaInfiniteWorld.Core.Segments;

/// <summary>邪恶生物群系分配模式：Single 随机选择，Dual 左右分区交替。</summary>
public enum VanillaSegmentEvilMode
{
	/// <summary>每个 segment 随机分配腐化或猩红。</summary>
	Single,
	/// <summary>按左右分区分配不同邪恶类型（偶尔互换）。</summary>
	Dual
}
