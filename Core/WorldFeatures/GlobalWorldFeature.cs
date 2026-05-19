using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.WorldFeatures;

/// <summary>
/// 全局世界特征实体，描述一个跨越 segment 的结构性地理特征
/// （如海洋、地牢、丛林神庙、邪恶生物群系等）。
/// 包含全局坐标范围、源坐标范围、类型、状态等元数据。
/// </summary>
public sealed class GlobalWorldFeature
{
	public string Id { get; set; } = string.Empty;

	public string SourceMod { get; set; } = "Terraria";

	public string FeatureKey { get; set; } = string.Empty;

	public GlobalWorldFeatureKind Kind { get; set; }

	public GlobalRange GlobalRange { get; set; }

	public GlobalRange SourceRange { get; set; }

	public int MinY { get; set; }

	public int MaxY { get; set; }

	public long AnchorX { get; set; }

	public int AnchorY { get; set; }

	public GlobalWorldFeatureSide Side { get; set; }

	public GlobalWorldFeatureStatus Status { get; set; }

	public string Variant { get; set; } = string.Empty;

	public string Data { get; set; } = string.Empty;

	public bool IsSourceIsolated { get; set; }

	public bool RequiresFirstView { get; set; }

	public bool ContainsGlobalX(long globalX)
	{
		return GlobalRange.Contains(globalX);
	}

	public bool ContainsSourceX(int sourceX)
	{
		return IsSourceIsolated && SourceRange.Contains(sourceX);
	}
}
