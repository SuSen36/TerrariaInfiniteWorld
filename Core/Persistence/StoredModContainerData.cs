namespace TerrariaInfiniteWorld.Core.Persistence;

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
