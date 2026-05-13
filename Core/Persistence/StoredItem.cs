namespace TerrariaInfiniteWorld.Core.Persistence;

public sealed class StoredItem
{
	public int NetId { get; set; }

	public int Stack { get; set; }

	public int Prefix { get; set; }

	public byte[] ModData { get; set; } = System.Array.Empty<byte>();
}
