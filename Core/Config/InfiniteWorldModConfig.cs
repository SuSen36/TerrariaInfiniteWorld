using System.ComponentModel;
using Terraria.ModLoader.Config;

namespace TerrariaInfiniteWorld.Core.Config;

/// <summary>
/// 用户可配置的模组设置（通过 tModLoader 配置 UI）。
/// </summary>
public sealed class InfiniteWorldModConfig : ModConfig
{
	public override ConfigScope Mode => ConfigScope.ServerSide;

	[DefaultValue(true)]
	public bool AutoDetectModWorldgenStructures { get; set; } = true;

	[DefaultValue(6)]
	[Range(1, 100)]
	public int AutoModStructureMinTilesPerColumn { get; set; } = 6;

	[DefaultValue(16)]
	[Range(1, 500)]
	public int AutoModStructureMinWidth { get; set; } = 16;

	[DefaultValue(1600)]
	[Range(1, 4000)]
	public int AutoModStructureMaxWidth { get; set; } = 1600;

	[DefaultValue(4)]
	[Range(0, 200)]
	public int AutoModStructureMaxColumnGap { get; set; } = 4;

	[DefaultValue(8)]
	[Range(0, 400)]
	public int AutoModStructurePadding { get; set; } = 8;
}
