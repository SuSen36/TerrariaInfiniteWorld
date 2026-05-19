namespace TerrariaInfiniteWorld.Core.Persistence;

/// <summary>tModLoader 容器扩展数据（人体模型装备等）的持久化 DTO。</summary>
public sealed class StoredModContainerData
{
	public bool HasPosition { get; set; }

	public long GlobalX { get; set; }

	public int Y { get; set; }

	public byte[] Data { get; set; } = System.Array.Empty<byte>();

	public StoredModContainerData CopyTo(long globalX)
	{
		return new StoredModContainerData
		{
			HasPosition = HasPosition,
			GlobalX = globalX,
			Y = Y,
			Data = Data
		};
	}
}
