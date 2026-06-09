using Terraria.ModLoader.IO;

namespace TerrariaInfiniteWorld.Core.Persistence;

/// <summary>tModLoader 容器扩展数据（人体模型装备等）的持久化 DTO。</summary>
public sealed class StoredModContainerData
{
	public bool HasPosition { get; set; }

	public long GlobalX { get; set; }

	public int Y { get; set; }

	public TagCompound Tag { get; set; } = new();
}
