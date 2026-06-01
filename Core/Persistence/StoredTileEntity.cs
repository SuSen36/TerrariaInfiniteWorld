using System;

namespace TerrariaInfiniteWorld.Core.Persistence;

/// <summary>图格实体（传感S器、训练假人等）的持久化 DTO。</summary>
public sealed class StoredTileEntity
{
	public bool HasPosition { get; set; }

	public long GlobalX { get; set; }

	public int Y { get; set; }

	public byte[] Data { get; set; } = Array.Empty<byte>();

	public StoredTileEntity CopyTo(long globalX)
	{
		return new StoredTileEntity
		{
			HasPosition = HasPosition,
			GlobalX = globalX,
			Y = Y,
			Data = Data
		};
	}
}
