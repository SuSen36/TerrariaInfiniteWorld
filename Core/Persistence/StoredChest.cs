namespace TerrariaInfiniteWorld.Core.Persistence;

/// <summary>
/// 箱子持久化 DTO。记录全局 X 坐标、Y 坐标、名称和物品数组。
/// </summary>
// TODO: Items 数组在 CopyTo 中是浅引用，如果源箱子物品被修改会影响副本，可考虑深拷贝
public sealed class StoredChest
{
	/// <summary>箱子在全局坐标系中的 X 坐标。</summary>
	public long GlobalX { get; set; }

	/// <summary>箱子在世界中的 Y 坐标。</summary>
	public int Y { get; set; }

	/// <summary>箱子的自定义名称。</summary>
	public string Name { get; set; } = string.Empty;

	/// <summary>箱子内的物品数组。</summary>
	public StoredItem[] Items { get; set; } = System.Array.Empty<StoredItem>();

	/// <summary>创建一份调整了全局 X 的副本。</summary>
	public StoredChest CopyTo(long globalX)
	{
		return new StoredChest
		{
			GlobalX = globalX,
			Y = Y,
			Name = Name,
			Items = Items
		};
	}
}
