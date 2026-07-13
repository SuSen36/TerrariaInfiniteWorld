using System;
using System.Collections.Generic;
using Terraria;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.World;
using TerrariaInfiniteWorld.Systems;

namespace TerrariaInfiniteWorld.Core.Worldgen;

public sealed class MacroWorldgenGenerator : IChunkGenerator
{
	private readonly MacroWorldgenHost _host;
	private readonly Dictionary<ChunkCoord, ChunkData> _generatedChunks = new();

	public MacroWorldgenGenerator(MacroWorldgenHost host)
	{
		_host = host;
	}

	public ChunkData Generate(ChunkCoord coord, ChunkGeometry geometry)
	{
		if (!_generatedChunks.TryGetValue(coord, out ChunkData? chunk))
		{
			throw new InvalidOperationException($"Macro chunk for {coord} has not been generated.");
		}

		return chunk.CloneClean();
	}

	public void GenerateMacro(long macroX, ChunkGeometry geometry)
	{
		if (ContainsMacro(macroX, geometry))
		{
			return;
		}

		if (geometry.Width * MacroChunkGeometry.ChunksWide != MacroChunkGeometry.TilesWidth ||
			geometry.Height * MacroChunkGeometry.ChunksHigh != MacroChunkGeometry.TilesHeight)
		{
			throw new InvalidOperationException("The configured chunk geometry does not match the 8400x1800 macro chunk.");
		}

		long originX = macroX * MacroChunkGeometry.TilesWidth;
		ActiveWindow macroWindow = new(originX, MacroChunkGeometry.TilesWidth, MacroChunkGeometry.TilesHeight, geometry.Width);
		_host.Generate(macroWindow);

		foreach (ChunkCoord coord in MacroChunkGeometry.EnumerateChunks(macroX, geometry, MacroChunkGeometry.TilesHeight))
		{
			_generatedChunks[coord] = CaptureChunk(coord, geometry, originX);
		}
	}

	private bool ContainsMacro(long macroX, ChunkGeometry geometry)
	{
		foreach (ChunkCoord coord in MacroChunkGeometry.EnumerateChunks(macroX, geometry, MacroChunkGeometry.TilesHeight))
		{
			if (!_generatedChunks.ContainsKey(coord))
			{
				return false;
			}
		}

		return true;
	}

	private static ChunkData CaptureChunk(ChunkCoord coord, ChunkGeometry geometry, long macroOriginX)
	{
		ChunkData chunk = new(coord, geometry.Width, geometry.Height)
		{
			Generated = true
		};
		long chunkStartX = geometry.GetChunkStartX(coord);
		int chunkStartY = geometry.GetChunkStartY(coord);
		for (int x = 0; x < geometry.Width; x++)
		{
			int localX = checked((int)(chunkStartX + x - macroOriginX));
			for (int y = 0; y < geometry.Height; y++)
			{
				chunk.SetTileWithoutDirty(x, y, TileSnapshotAdapter.Capture(Main.tile[localX, chunkStartY + y]));
			}
		}

		ActiveWindow macroWindow = new(macroOriginX, MacroChunkGeometry.TilesWidth, MacroChunkGeometry.TilesHeight, geometry.Width);
		VanillaPersistenceAdapter.Capture(chunk, geometry, macroWindow);
		chunk.Dirty = true;
		return chunk;
	}
}
