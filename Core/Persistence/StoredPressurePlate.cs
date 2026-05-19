namespace TerrariaInfiniteWorld.Core.Persistence;

/// <summary>加权压力板的持久化 DTO。</summary>
public sealed class StoredPressurePlate
{
	public long GlobalX { get; set; }

	public int Y { get; set; }

	public StoredPressurePlate CopyTo(long globalX)
	{
		return new StoredPressurePlate
		{
			GlobalX = globalX,
			Y = Y
		};
	}
}
