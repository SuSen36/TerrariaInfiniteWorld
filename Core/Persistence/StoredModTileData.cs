namespace TerrariaInfiniteWorld.Core.Persistence;

public sealed class StoredModTileData
{
	public long GlobalX { get; set; }

	public int Y { get; set; }

	public byte[] Data { get; set; } = System.Array.Empty<byte>();

	public StoredModTileData CopyTo(long globalX)
	{
		return new StoredModTileData
		{
			GlobalX = globalX,
			Y = Y,
			Data = Data
		};
	}
}
