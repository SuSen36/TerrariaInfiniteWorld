namespace TerrariaInfiniteWorld.Core.WorldFeatures;

/// <summary>世界特征的生命周期状态。</summary>
public enum GlobalWorldFeatureStatus
{
	/// <summary>已预留但尚未生成。</summary>
	Reserved,
	/// <summary>已生成/扫描完成。</summary>
	Generated,
	/// <summary>已应用到无限世界中。</summary>
	Applied
}
