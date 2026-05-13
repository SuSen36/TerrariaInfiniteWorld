namespace TerrariaInfiniteWorld.Core.Persistence;

public sealed class StoredChest
{
	public long GlobalX { get; set; }

	public int Y { get; set; }

	public string Name { get; set; } = string.Empty;

	public StoredItem[] Items { get; set; } = System.Array.Empty<StoredItem>();
}
