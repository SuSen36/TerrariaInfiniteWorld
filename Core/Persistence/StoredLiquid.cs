namespace TerrariaInfiniteWorld.Core.Persistence;

/// <summary>液体更新队列条目的持久化 DTO。</summary>
public sealed class StoredLiquid
{
	public long GlobalX { get; set; }

	public int Y { get; set; }

	public int Kill { get; set; }

	public int Delay { get; set; }

	/// <summary>True when this wakes a stored tile after it enters the active window.</summary>
	public bool Deferred { get; set; }

	public StoredLiquid CopyTo(long globalX)
	{
		return new StoredLiquid
		{
			GlobalX = globalX,
			Y = Y,
			Kill = Kill,
			Delay = Delay,
			Deferred = Deferred
		};
	}
}
