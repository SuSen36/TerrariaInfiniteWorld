using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace TerrariaInfiniteWorld.Systems;

/// <summary>
/// 晶塔图格右键交互钩子。在无限世界中打开自定义晶塔传送 UI。
/// </summary>
public sealed class InfiniteWorldPylonTile : GlobalTile
{
	public override void RightClick(int i, int j, int type)
	{
		if (!IsPylonTile(type))
		{
			return;
		}

		InfiniteWorldSystem system = ModContent.GetInstance<InfiniteWorldSystem>();
		InfiniteWorldPylonUI ui = ModContent.GetInstance<InfiniteWorldPylonUI>();
		if (system == null || ui == null)
		{
			return;
		}

		if (!system.TryGetWindowOrigin(out long originX) || !system.TryGetPylonEntryAtLocalTile(i, j, out StoredPylonEntry sourceEntry))
		{
			return;
		}

		var entries = system.GetPylonEntries();
		if (entries.Count == 0)
		{
			return;
		}

		ui.Open(entries, originX, sourceEntry);
	}
	private static bool IsPylonTile(int type)
	{
#if TML_2026_03
		return type == TileID.TeleportationPylon;
#else
		return type >= 0 && type < TileID.Sets.CountsAsPylon.Length && TileID.Sets.CountsAsPylon[type] != 0;
#endif
	}
}
