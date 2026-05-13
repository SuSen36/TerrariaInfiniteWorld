using System;
using System.Collections.Generic;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.Segments;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Systems;

public sealed class OriginalWorldSegmentProvider : IVanillaSegmentProvider
{
	private readonly IChunkStore _store;
	private readonly int _worldSeed;
	private readonly int _sourceChunkCount;
	private readonly HashSet<long> _preparedSegments = new();

	public OriginalWorldSegmentProvider(IChunkStore store, ChunkGeometry geometry, int sourceWorldWidth, int worldSeed)
	{
		if (sourceWorldWidth <= 0)
		{
			throw new ArgumentOutOfRangeException(nameof(sourceWorldWidth));
		}

		_store = store;
		_worldSeed = worldSeed;
		_sourceChunkCount = ChunkGeometry.FloorDiv(sourceWorldWidth - 1, geometry.Width) + 1;
	}

	public int GetSegmentSeed(long segmentIndex)
	{
		return VanillaSegmentSeed.Derive(_worldSeed, segmentIndex);
	}

	public bool EnsureSegment(long segmentIndex)
	{
		_ = GetSegmentSeed(segmentIndex);
		_preparedSegments.Add(segmentIndex);
		return true;
	}

	public void PrefetchSegment(long segmentIndex)
	{
		_preparedSegments.Add(segmentIndex);
	}

	public void ValidateSeam(VanillaSegmentSeam seam)
	{
		_ = EnsureSegment(seam.LeftSegmentIndex);
		_ = EnsureSegment(seam.RightSegmentIndex);
	}

	public ChunkData? LoadChunk(long segmentIndex, ChunkCoord sourceCoord)
	{
		if (!_preparedSegments.Contains(segmentIndex))
		{
			_ = EnsureSegment(segmentIndex);
		}

		int sourceChunkX = ChunkGeometry.FloorMod(sourceCoord.X, _sourceChunkCount);
		return _store.Load(new ChunkCoord(sourceChunkX, sourceCoord.Y));
	}

	public void SaveGeneratedChunk(ChunkData chunk)
	{
		_store.Save(chunk);
	}
}
