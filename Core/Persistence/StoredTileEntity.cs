namespace TerrariaInfiniteWorld.Core.Persistence;

public sealed class StoredTileEntity
{
	public long GlobalX { get; set; }

	public int Y { get; set; }

	public byte[] Data { get; set; } = System.Array.Empty<byte>();
}
