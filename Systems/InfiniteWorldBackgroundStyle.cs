using Terraria.ModLoader;

namespace TerrariaInfiniteWorld.Systems;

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
