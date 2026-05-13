namespace TerrariaInfiniteWorld.Core.Persistence;

public sealed class StoredSign
{
	public long GlobalX { get; set; }

	public int Y { get; set; }

	public string Text { get; set; } = string.Empty;
}
