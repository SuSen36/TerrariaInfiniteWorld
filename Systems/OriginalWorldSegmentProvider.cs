using System;
using System.Collections.Generic;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.Segments;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Systems;

/// <summary>
/// 基于原始世界存档的 segment 提供者。通过 chunk 坐标的模运算
/// 将无限 X 映射到有限的原版世界源 chunk，并支持 fallback 存储。
/// </summary>
public sealed class OriginalWorldSegmentProvider : IVanillaSegmentProvider
{
	private readonly IChunkStore _store;
	private readonly IChunkStore? _fallbackStore;
	private readonly int _worldSeed;
	private readonly int _sourceChunkCount;
	private readonly HashSet<long> _preparedSegments = new();

	public OriginalWorldSegmentProvider(IChunkStore store, ChunkGeometry geometry, int sourceWorldWidth, int worldSeed)
		: this(store, null, geometry, sourceWorldWidth, worldSeed)
	{
	}

	public OriginalWorldSegmentProvider(IChunkStore store, IChunkStore? fallbackStore, ChunkGeometry geometry, int sourceWorldWidth, int worldSeed)
	{
		if (sourceWorldWidth <= 0)
		{
			throw new ArgumentOutOfRangeException(nameof(sourceWorldWidth));
		}

		_store = store;
		_fallbackStore = fallbackStore;
		_worldSeed = worldSeed;
		_sourceChunkCount = ChunkGeometry.FloorDiv(sourceWorldWidth - 1, geometry.Width) + 1;
	}

	public int GetSegmentSeed(long segmentIndex)
	{
		return VanillaSegmentSeed.Derive(_worldSeed, segmentIndex);
	}

	public void EnsureSegment(long segmentIndex)
	{
		_ = GetSegmentSeed(segmentIndex);
		_preparedSegments.Add(segmentIndex);
	}

	public void PrefetchSegment(long segmentIndex)
	{
		_preparedSegments.Add(segmentIndex);
	}

	public void ValidateSeam(VanillaSegmentSeam seam)
	{
		EnsureSegment(seam.LeftSegmentIndex);
		EnsureSegment(seam.RightSegmentIndex);
	}

	public ChunkData? LoadChunk(long segmentIndex, ChunkCoord sourceCoord)
	{
		if (!_preparedSegments.Contains(segmentIndex))
		{
			EnsureSegment(segmentIndex);
		}

		int sourceChunkX = ChunkGeometry.FloorMod(sourceCoord.X, _sourceChunkCount);
		ChunkCoord templateCoord = new(sourceChunkX, sourceCoord.Y);
		ChunkData? template = _store.Load(templateCoord);
		if (template != null || _fallbackStore == null)
		{
			return template;
		}

		template = _fallbackStore.Load(templateCoord)?.CloneClean();
		if (template != null)
		{
			_store.Save(template);
		}

		return template;
	}
}
