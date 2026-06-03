using System;

namespace TerrariaInfiniteWorld.Core.World;

/// <summary>
/// Horizontal strip layout for helper-backed world generation.
/// Each strip owns a safe core range plus overlap padding on both sides.
/// </summary>
public sealed class WorldgenStripLayout
{
	public WorldgenStripLayout(int coreChunkWidth = 32, int overlapChunkWidth = 8)
	{
		if (coreChunkWidth <= 0)
		{
			throw new ArgumentOutOfRangeException(nameof(coreChunkWidth));
		}

		if (overlapChunkWidth < 0)
		{
			throw new ArgumentOutOfRangeException(nameof(overlapChunkWidth));
		}

		CoreChunkWidth = coreChunkWidth;
		OverlapChunkWidth = overlapChunkWidth;
	}

	public int CoreChunkWidth { get; }

	public int OverlapChunkWidth { get; }

	public long GetStripIndex(long chunkX)
	{
		return ChunkGeometry.FloorDiv(chunkX, CoreChunkWidth);
	}

	public long GetCoreStartChunkX(long stripIndex)
	{
		return stripIndex * CoreChunkWidth;
	}

	public long GetCoreEndExclusiveChunkX(long stripIndex)
	{
		return GetCoreStartChunkX(stripIndex) + CoreChunkWidth;
	}

	public long GetGeneratedStartChunkX(long stripIndex)
	{
		return GetCoreStartChunkX(stripIndex) - OverlapChunkWidth;
	}

	public long GetGeneratedEndExclusiveChunkX(long stripIndex)
	{
		return GetCoreEndExclusiveChunkX(stripIndex) + OverlapChunkWidth;
	}

	public long GetCoreStartTileX(ChunkGeometry geometry, long stripIndex)
	{
		return GetCoreStartChunkX(stripIndex) * geometry.Width;
	}

	public long GetCoreEndExclusiveTileX(ChunkGeometry geometry, long stripIndex)
	{
		return GetCoreEndExclusiveChunkX(stripIndex) * geometry.Width;
	}

	public long GetGeneratedStartTileX(ChunkGeometry geometry, long stripIndex)
	{
		return GetGeneratedStartChunkX(stripIndex) * geometry.Width;
	}

	public long GetGeneratedEndExclusiveTileX(ChunkGeometry geometry, long stripIndex)
	{
		return GetGeneratedEndExclusiveChunkX(stripIndex) * geometry.Width;
	}

	public bool IsCoreChunk(long stripIndex, long chunkX)
	{
		return chunkX >= GetCoreStartChunkX(stripIndex) && chunkX < GetCoreEndExclusiveChunkX(stripIndex);
	}
}