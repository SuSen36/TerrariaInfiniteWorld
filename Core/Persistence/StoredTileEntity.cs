using System;
using Terraria.ModLoader.IO;

namespace TerrariaInfiniteWorld.Core.Persistence;

/// <summary>图格实体（传感S器、训练假人等）的持久化 DTO。</summary>
public sealed class StoredTileEntity
{
	public bool HasPosition { get; set; }

	public long GlobalX { get; set; }

	public int Y { get; set; }

	public TagCompound Tag { get; set; } = new();
}
