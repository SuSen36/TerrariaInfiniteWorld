using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace TerrariaInfiniteWorld.Systems;

public sealed class InfiniteWorldPylonTile : GlobalTile
{
	public override bool RightClick(int i, int j, int type)
	{
		if (type < 0 || type >= TileID.Sets.CountsAsPylon.Length || !TileID.Sets.CountsAsPylon[type])
		{
			return base.RightClick(i, j, type);
		}

		InfiniteWorldSystem system = ModContent.GetInstance<InfiniteWorldSystem>();
		InfiniteWorldPylonUI ui = ModContent.GetInstance<InfiniteWorldPylonUI>();
		if (system == null || ui == null)
		{
			return base.RightClick(i, j, type);
		}

		if (!system.TryGetWindowOrigin(out long originX) || !system.TryGetPylonEntryAtLocalTile(i, j, out StoredPylonEntry sourceEntry))
		{
			return base.RightClick(i, j, type);
		}

		var entries = system.GetPylonEntries();
		if (entries.Count == 0)
		{
			return base.RightClick(i, j, type);
		}

		ui.Open(entries, originX, sourceEntry);
		return true;
	}
}
