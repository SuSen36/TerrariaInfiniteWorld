using Terraria.ModLoader.IO;

namespace TerrariaInfiniteWorld.Core.Persistence;

/// <summary>
/// 物品持久化 DTO。直接保存 tModLoader 的物品 Tag 数据。
/// </summary>
public sealed class StoredItem
{
	/// <summary>物品的序列化 Tag 数据。</summary>
	public TagCompound Tag { get; set; } = new();
}
