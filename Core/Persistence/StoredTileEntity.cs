namespace TerrariaInfiniteWorld.Core.Persistence;

public sealed class StoredTileEntity
{
	public bool HasPosition { get; set; }

	public long GlobalX { get; set; }

	public int Y { get; set; }

	public byte[] Data { get; set; } = System.Array.Empty<byte>();

	public StoredTileEntity CopyTo(long globalX)
	{
		return new StoredTileEntity
		{
			HasPosition = HasPosition,
			GlobalX = globalX,
			Y = Y,
			Data = Data
		};
	}
}
