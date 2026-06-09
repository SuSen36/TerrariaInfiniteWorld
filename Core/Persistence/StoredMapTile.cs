using Terraria.ModLoader.IO;

namespace TerrariaInfiniteWorld.Core.Persistence;

/// <summary>已探索地图图格的持久化 DTO，含类型、亮度和颜色信息。</summary>
public sealed class StoredMapTile
{
	public long GlobalX { get; set; }

	public int Y { get; set; }

	public ushort Type { get; set; }

	public byte Light { get; set; }

	public byte Color { get; set; }

	public TagCompound Tag { get; set; } = new();
}
