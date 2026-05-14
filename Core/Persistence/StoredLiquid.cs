namespace TerrariaInfiniteWorld.Core.Persistence;

public sealed class StoredLiquid
{
	public long GlobalX { get; set; }

	public int Y { get; set; }

	public int Kill { get; set; }

	public int Delay { get; set; }

	public StoredLiquid CopyTo(long globalX)
	{
		return new StoredLiquid
		{
			GlobalX = globalX,
			Y = Y,
			Kill = Kill,
			Delay = Delay
		};
	}
}
