using Terraria.ModLoader;

namespace TerrariaInfiniteWorld.Systems;

/// <summary>
/// 根据无限世界窗口位置修正原版背景样式选择，
/// 使背景与当前全局位置的生物群系匹配。
/// </summary>
public sealed class InfiniteWorldBackgroundStyle : GlobalBackgroundStyle
{
	public override void ChooseSurfaceBackgroundStyle(ref int style)
	{
		InfiniteWorldSystem? system = ModContent.GetInstance<InfiniteWorldSystem>();
		if (system != null && system.TryChooseSurfaceBackgroundStyle(style, out int correctedStyle))
		{
			style = correctedStyle;
		}
	}

	public override void ChooseUndergroundBackgroundStyle(ref int style)
	{
		InfiniteWorldSystem? system = ModContent.GetInstance<InfiniteWorldSystem>();
		if (system != null && system.TryChooseUndergroundBackgroundStyle(style, out int correctedStyle))
		{
			style = correctedStyle;
		}
	}
}
