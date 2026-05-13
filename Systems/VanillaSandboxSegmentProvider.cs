using System;
using System.Collections.Generic;
using Terraria;
using Terraria.IO;
using Terraria.WorldBuilding;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.Segments;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Systems;

public sealed class VanillaSandboxSegmentProvider : IVanillaSegmentProvider
{
	private const int MaxGeneratedSegmentsPerSession = 16;

	private readonly IChunkStore _activeStore;
	private readonly IChunkStore _segmentStore;
	private readonly ChunkGeometry _geometry;
	private readonly VanillaSegmentSettings _settings;
	private readonly int _worldSeed;
	private readonly int _sourceChunkCount;
	private readonly HashSet<long> _generatedSegments = new();
	private readonly HashSet<long> _generatingSegments = new();
	private readonly HashSet<long> _failedSegments = new();
	private int _generatedSegmentsThisSession;

	public VanillaSandboxSegmentProvider(IChunkStore activeStore, IChunkStore segmentStore, ChunkGeometry geometry, VanillaSegmentSettings settings, int worldSeed, int sourceWorldWidth)
	{
		if (sourceWorldWidth <= 0)
		{
			throw new ArgumentOutOfRangeException(nameof(sourceWorldWidth));
		}

		_activeStore = activeStore;
		_segmentStore = segmentStore;
		_geometry = geometry;
		_settings = settings;
		_worldSeed = worldSeed;
		_sourceChunkCount = ChunkGeometry.FloorDiv(sourceWorldWidth - 1, geometry.Width) + 1;
	}

	public int GetSegmentSeed(long segmentIndex)
	{
		return VanillaSegmentSeed.Derive(_worldSeed, segmentIndex);
	}

	public bool EnsureSegment(long segmentIndex)
	{
		if (_generatedSegments.Contains(segmentIndex))
		{
			return true;
		}

		if (HasCachedSegment(segmentIndex))
		{
			_generatedSegments.Add(segmentIndex);
			return true;
		}

		if (_failedSegments.Contains(segmentIndex) || _generatedSegmentsThisSession >= MaxGeneratedSegmentsPerSession)
		{
			return false;
		}

		return GenerateSegment(segmentIndex);
	}

	public void PrefetchSegment(long segmentIndex)
	{
		if (_generatedSegments.Contains(segmentIndex) || _generatingSegments.Contains(segmentIndex))
		{
			return;
		}

		if (HasCachedSegment(segmentIndex))
		{
			_generatedSegments.Add(segmentIndex);
		}
	}

	public void ValidateSeam(VanillaSegmentSeam seam)
	{
		if (_generatedSegments.Contains(seam.LeftSegmentIndex) && _generatedSegments.Contains(seam.RightSegmentIndex))
		{
			return;
		}

		if (HasCachedSegment(seam.LeftSegmentIndex))
		{
			_generatedSegments.Add(seam.LeftSegmentIndex);
		}

		if (HasCachedSegment(seam.RightSegmentIndex))
		{
			_generatedSegments.Add(seam.RightSegmentIndex);
		}
	}

	public ChunkData? LoadChunk(long segmentIndex, ChunkCoord sourceCoord)
	{
		if (!EnsureSegment(segmentIndex))
		{
			return LoadFallbackChunk(sourceCoord);
		}

		return _segmentStore.Load(GetStoredCoord(segmentIndex, sourceCoord)) ?? LoadFallbackChunk(sourceCoord);
	}

	public void SaveGeneratedChunk(ChunkData chunk)
	{
		_activeStore.Save(chunk);
	}

	private bool GenerateSegment(long segmentIndex)
	{
		if (_generatingSegments.Contains(segmentIndex))
		{
			return false;
		}

		_generatingSegments.Add(segmentIndex);
		WorldSandboxState state = WorldSandboxState.Capture();
		ChunkData[] activeBackup = CaptureActiveChunks();
		try
		{
			SandboxWorldGeneration.IsRunning = true;
			Main.maxTilesX = _settings.SandboxWidth;
			WorldGen.setWorldSize();
			Main.ActiveWorldFileData = CreateSandboxWorldFile(segmentIndex);
			Main.worldName = Main.ActiveWorldFileData.Name;
			Main.worldID = (int)(GetSegmentSeed(segmentIndex) & int.MaxValue);
			WorldGen.clearWorld();
			WorldGen.GenerateWorld(GetSegmentSeed(segmentIndex), new GenerationProgress());
			if (!SaveSandboxSegment(segmentIndex))
			{
				_failedSegments.Add(segmentIndex);
				return false;
			}

			_generatedSegments.Add(segmentIndex);
			_generatedSegmentsThisSession++;
			return true;
		}
		catch
		{
			_failedSegments.Add(segmentIndex);
			return false;
		}
		finally
		{
			SandboxWorldGeneration.IsRunning = false;
			state.Restore();
			RestoreActiveChunks(activeBackup);
			_generatingSegments.Remove(segmentIndex);
		}
	}

	private bool HasCachedSegment(long segmentIndex)
	{
		return _segmentStore.Exists(GetStoredCoord(segmentIndex, new ChunkCoord(0, 0)));
	}

	private bool SaveSandboxSegment(long segmentIndex)
	{
		int chunkCountX = ChunkGeometry.FloorDiv(_settings.SandboxWidth - 1, _geometry.Width) + 1;
		int chunkCountY = ChunkGeometry.FloorDiv(Main.maxTilesY - 1, _geometry.Height) + 1;
		bool savedAnyChunk = false;
		for (int chunkX = 0; chunkX < chunkCountX; chunkX++)
		{
			for (int chunkY = 0; chunkY < chunkCountY; chunkY++)
			{
				ChunkCoord sourceCoord = new(chunkX, chunkY);
				_segmentStore.Save(CaptureSandboxChunk(GetStoredCoord(segmentIndex, sourceCoord), sourceCoord));
				savedAnyChunk = true;
			}
		}

		return savedAnyChunk && HasCachedSegment(segmentIndex);
	}

	private ChunkData CaptureSandboxChunk(ChunkCoord storedCoord, ChunkCoord sourceCoord)
	{
		ChunkData chunk = new(storedCoord, _geometry.Width, _geometry.Height)
		{
			Generated = true
		};

		int chunkStartY = _geometry.GetChunkStartY(sourceCoord);
		long chunkStartX = _geometry.GetChunkStartX(sourceCoord);
		for (int x = 0; x < _geometry.Width; x++)
		{
			int tileX = (int)chunkStartX + x;
			for (int y = 0; y < _geometry.Height; y++)
			{
				int tileY = chunkStartY + y;
				if (tileX < 0 || tileX >= Main.maxTilesX || tileY < 0 || tileY >= Main.maxTilesY)
				{
					continue;
				}

				chunk.SetTileWithoutDirty(x, y, TileSnapshotAdapter.Capture(Main.tile[tileX, tileY]));
			}
		}

		chunk.Dirty = true;
		return chunk;
	}

	private ChunkData? LoadFallbackChunk(ChunkCoord sourceCoord)
	{
		return _activeStore.Load(new ChunkCoord(ChunkGeometry.FloorMod(sourceCoord.X, _sourceChunkCount), sourceCoord.Y));
	}

	private WorldFileData CreateSandboxWorldFile(long segmentIndex)
	{
		WorldFileData fileData = new()
		{
			Name = $"Infinite Segment {segmentIndex}",
			UniqueId = Guid.NewGuid(),
			WorldGeneratorVersion = Main.ActiveWorldFileData?.WorldGeneratorVersion ?? 1UL,
			GameMode = Main.ActiveWorldFileData?.GameMode ?? 0,
			HasCorruption = Main.ActiveWorldFileData?.HasCorruption ?? true
		};
		fileData.SetWorldSize(_settings.SandboxWidth, Main.maxTilesY);
		fileData.SetSeed(GetSegmentSeed(segmentIndex).ToString());
		return fileData;
	}

	private ChunkCoord GetStoredCoord(long segmentIndex, ChunkCoord sourceCoord)
	{
		long chunkCountX = ChunkGeometry.FloorDiv(_settings.SandboxWidth - 1, _geometry.Width) + 1L;
		return new ChunkCoord(segmentIndex * chunkCountX + sourceCoord.X, sourceCoord.Y);
	}

	private ChunkData[] CaptureActiveChunks()
	{
		int chunkCountX = ChunkGeometry.FloorDiv(Main.maxTilesX - 1, _geometry.Width) + 1;
		int chunkCountY = ChunkGeometry.FloorDiv(Main.maxTilesY - 1, _geometry.Height) + 1;
		List<ChunkData> chunks = new();
		for (int chunkX = 0; chunkX < chunkCountX; chunkX++)
		{
			for (int chunkY = 0; chunkY < chunkCountY; chunkY++)
			{
				ChunkCoord coord = new(chunkX, chunkY);
				chunks.Add(CaptureSandboxChunk(coord, coord));
			}
		}

		return chunks.ToArray();
	}

	private void RestoreActiveChunks(ChunkData[] chunks)
	{
		foreach (ChunkData chunk in chunks)
		{
			ApplyChunk(chunk);
		}
	}

	private void ApplyChunk(ChunkData chunk)
	{
		for (int x = 0; x < chunk.Width; x++)
		{
			int tileX = (int)_geometry.GetChunkStartX(chunk.Coord) + x;
			for (int y = 0; y < chunk.Height; y++)
			{
				int tileY = _geometry.GetChunkStartY(chunk.Coord) + y;
				if (tileX < 0 || tileX >= Main.maxTilesX || tileY < 0 || tileY >= Main.maxTilesY)
				{
					continue;
				}

				TileSnapshotAdapter.Apply(Main.tile[tileX, tileY], chunk[x, y]);
			}
		}
	}
}
