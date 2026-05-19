using Terraria;
using Terraria.ModLoader;

namespace TerrariaInfiniteWorld.Systems;

/// <summary>
/// 图格变更监听器。当玩家放置、破坏或改变图格斜面时，
/// 标记周围 3×3 区域为脏，以触发后续 chunk 持久化。
/// </summary>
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

/// <summary>
/// 墙壁变更监听器。放置或破坏墙壁时标记周围区域为脏。
/// </summary>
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
