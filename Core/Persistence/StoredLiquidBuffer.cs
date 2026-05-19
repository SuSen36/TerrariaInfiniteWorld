namespace TerrariaInfiniteWorld.Core.Persistence;

/// <summary>液体缓冲区条目的持久化 DTO。</summary>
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
