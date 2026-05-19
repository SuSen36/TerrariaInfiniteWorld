namespace TerrariaInfiniteWorld.Core.Persistence;

/// <summary>
/// 物品持久化 DTO。以原始字节数组存储序列化后的物品数据。
/// </summary>
public sealed class StoredItem
{
	/// <summary>物品的序列化二进制数据。</summary>
	public byte[] Data { get; set; } = System.Array.Empty<byte>();
}
