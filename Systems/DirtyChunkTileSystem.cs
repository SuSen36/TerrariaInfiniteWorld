using Terraria;
using Terraria.ModLoader;

namespace TerrariaInfiniteWorld.Systems;

public sealed class DirtyChunkTileSystem : GlobalTile
{
	public override void PlaceInWorld(int i, int j, int type, Item item)
	{
		MarkDirty(i, j);
	}

	public override void KillTile(int i, int j, int type, ref bool fail, ref bool effectOnly, ref bool noItem)
	{
		if (!fail)
		{
			MarkDirty(i, j);
		}
	}

	public override bool Slope(int i, int j, int type)
	{
		MarkDirty(i, j);
		return true;
	}

	private static void MarkDirty(int i, int j)
	{
		ModContent.GetInstance<InfiniteWorldSystem>().MarkLocalAreaDirty(i - 1, j - 1, i + 1, j + 1);
	}
}

public sealed class DirtyChunkWallSystem : GlobalWall
{
	public override void PlaceInWorld(int i, int j, int type, Item item)
	{
		MarkDirty(i, j);
	}

	public override void KillWall(int i, int j, int type, ref bool fail)
	{
		if (!fail)
		{
			MarkDirty(i, j);
		}
	}

	private static void MarkDirty(int i, int j)
	{
		ModContent.GetInstance<InfiniteWorldSystem>().MarkLocalAreaDirty(i - 1, j - 1, i + 1, j + 1);
	}
}
