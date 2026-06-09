using Terraria.ModLoader.IO;

namespace TerrariaInfiniteWorld.Core.Persistence;

/// <summary>模组图格/墙的身份数据的持久化 DTO。</summary>
public sealed class StoredModTileData
{
	public long GlobalX { get; set; }

	public int Y { get; set; }

	public TagCompound Tag { get; set; } = new();
}
