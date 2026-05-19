using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace TerrariaInfiniteWorld.Systems;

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
