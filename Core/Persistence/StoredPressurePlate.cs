namespace TerrariaInfiniteWorld.Core.Persistence;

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
