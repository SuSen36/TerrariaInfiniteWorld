namespace TerrariaInfiniteWorld.Core.Persistence;

public sealed class StoredLiquidBuffer
{
	public long GlobalX { get; set; }

	public int Y { get; set; }

	public StoredLiquidBuffer CopyTo(long globalX)
	{
		return new StoredLiquidBuffer
		{
			GlobalX = globalX,
			Y = Y
		};
	}
}
