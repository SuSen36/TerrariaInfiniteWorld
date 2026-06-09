namespace TerrariaInfiniteWorld.Core.Persistence;

/// <summary>
/// 箱子持久化 DTO。记录全局 X 坐标、Y 坐标、名称和物品数组。
/// </summary>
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
}
