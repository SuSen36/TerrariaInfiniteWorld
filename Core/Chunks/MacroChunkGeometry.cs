using System.Collections.Generic;
using Terraria;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

/// <summary>
/// 宏区块仅用于运行时地形生成调度，普通 chunk 仍按原有存档系统持久化。
/// </summary>
public static class MacroChunkGeometry
{
	public const int TilesWidth = WorldGen.WorldSizeLargeX;
	public const int TilesHeight = WorldGen.WorldSizeMediumY;
	public const int ChunksWide = TilesWidth / ChunkGeometry.DefaultWidth;
	public const int ChunksHigh = TilesHeight / ChunkGeometry.DefaultHeight;

	public static long GetMacroX(ChunkCoord coord)
	{
		return ChunkGeometry.FloorDiv(coord.X, ChunksWide);
	}

	public static IEnumerable<ChunkCoord> EnumerateChunks(long macroX, ChunkGeometry geometry, int worldHeight)
	{
		long startX = macroX * ChunksWide;
		int chunksHigh = worldHeight / geometry.Height;
		for (long x = startX; x < startX + ChunksWide; x++)
		{
			for (int y = 0; y < chunksHigh; y++)
			{
				yield return new ChunkCoord(x, y);
			}
		}
	}
}