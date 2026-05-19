namespace TerrariaInfiniteWorld.Core.Segments;

/// <summary>
/// 邪恶生物群系提供者接口，为每个 segment 决定使用腐化还是猩红。
/// </summary>
public interface IVanillaSegmentEvilProvider
{
	/// <summary>获取指定 segment 索引应使用的邪恶类型。</summary>
	VanillaSegmentEvil GetSegmentEvil(long segmentIndex);
}
