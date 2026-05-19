using System.Collections.Generic;
using System.ComponentModel;
using Terraria.ModLoader.Config;
using TerrariaInfiniteWorld.Core.WorldFeatures;

namespace TerrariaInfiniteWorld.Core.Config;

/// <summary>
/// 用户可配置的模组设置（通过 tModLoader 配置 UI）。
/// 包含自动检测模组结构、手动校准世界特征等选项。
/// </summary>
public sealed class InfiniteWorldModConfig : ModConfig
{
	public override ConfigScope Mode => ConfigScope.ServerSide;

	[DefaultValue(true)]
	public bool AutoDetectModWorldgenStructures { get; set; } = true;

	[DefaultValue(6)]
	[Terraria.ModLoader.Config.Range(1, 100)]
	public int AutoModStructureMinTilesPerColumn { get; set; } = 6;

	[DefaultValue(16)]
	[Terraria.ModLoader.Config.Range(1, 500)]
	public int AutoModStructureMinWidth { get; set; } = 16;

	[DefaultValue(1600)]
	[Terraria.ModLoader.Config.Range(1, 4000)]
	public int AutoModStructureMaxWidth { get; set; } = 1600;

	[DefaultValue(4)]
	[Terraria.ModLoader.Config.Range(0, 200)]
	public int AutoModStructureMaxColumnGap { get; set; } = 4;

	[DefaultValue(8)]
	[Terraria.ModLoader.Config.Range(0, 400)]
	public int AutoModStructurePadding { get; set; } = 8;

	[SeparatePage]
	public List<ManualGlobalWorldFeatureCalibration> ManualGlobalWorldFeatureCalibrations { get; set; } = new();
}

/// <summary>
/// 手动全局世界特征校准条目。用户在配置中手动指定需要保留的结构区域。
/// </summary>
public sealed class ManualGlobalWorldFeatureCalibration
{
	[DefaultValue(true)]
	public bool Enabled { get; set; } = true;

	[DefaultValue("")]
	public string Id { get; set; } = string.Empty;

	[DefaultValue("")]
	public string SourceMod { get; set; } = string.Empty;

	[DefaultValue("")]
	public string FeatureKey { get; set; } = string.Empty;

	public GlobalWorldFeatureKind Kind { get; set; } = GlobalWorldFeatureKind.ModStructure;

	public long GlobalLeft { get; set; }

	public long GlobalRight { get; set; }

	[DefaultValue(false)]
	public bool UseSeparateSourceRange { get; set; }

	public long SourceLeft { get; set; }

	public long SourceRight { get; set; }

	[DefaultValue(0)]
	public int MinY { get; set; }

	[DefaultValue(-1)]
	public int MaxY { get; set; } = -1;

	[DefaultValue(-1L)]
	public long AnchorX { get; set; } = -1L;

	[DefaultValue(-1)]
	public int AnchorY { get; set; } = -1;

	[DefaultValue(true)]
	public bool IsSourceIsolated { get; set; } = true;

	[DefaultValue(false)]
	public bool RequiresFirstView { get; set; }

	[DefaultValue("")]
	public string Variant { get; set; } = string.Empty;

	[DefaultValue("")]
	public string Data { get; set; } = string.Empty;
}
