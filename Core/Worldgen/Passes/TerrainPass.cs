using System;
using System.Collections.Generic;
using Terraria;
using Terraria.ID;
using Terraria.IO;
using Terraria.WorldBuilding;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Worldgen.Passes;

/// <summary>
/// Runtime macro-window adapter for vanilla Terrain.
/// The column state is replayed from a stable stream origin so global X remains deterministic.
/// </summary>
public sealed class TerrainPass : IWorldgenPassAdapter
{
	public string PassName => "Terrain";

	private const int LeftStreamSalt = 1009;
	private const int RightStreamSalt = 2003;
	private const int MaxRandomIterations = 64;

	private readonly int _seed;
	private readonly Dictionary<long, SimulationState> _rightMacroEndStates = new();
	private readonly Dictionary<long, SimulationState> _leftMacroEndStates = new();

	private enum TerrainFeatureType
	{
		Plateau,
		Hill,
		Dale,
		Mountain,
		Valley
	}

	private struct SimulationState
	{
		public TerrainFeatureType FeatureType;
		public int SegmentRemaining;
		public double Surface;
		public double Rock;
	}

	public TerrainPass(int seed)
	{
		_seed = seed;
	}

	public void Apply(ActiveWindow window, GenerationProgress progress, GameConfiguration configuration)
	{
		Apply(window);
		progress.Set(1.0);
	}

	private void Apply(ActiveWindow window)
	{
		if (window.Width != MacroChunkGeometry.TilesWidth)
		{
			throw new InvalidOperationException("Terrain adapter requires a complete 8400-tile macro window.");
		}

		long macroX = ChunkGeometry.FloorDiv(window.OriginX, MacroChunkGeometry.TilesWidth);
		if (window.OriginX != macroX * MacroChunkGeometry.TilesWidth)
		{
			throw new InvalidOperationException("Terrain adapter requires a macro-aligned window origin.");
		}

		double surfaceLow = double.MaxValue;
		double surfaceHigh = double.MinValue;
		double rockLow = double.MaxValue;
		double rockHigh = double.MinValue;

		if (macroX >= 0)
		{
			SimulationState state;
			if (macroX == 0)
			{
				state = CreateInitialState(RightStreamSalt);
			}
			else if (!_rightMacroEndStates.TryGetValue(macroX - 1, out state))
			{
				state = CreateInitialState(RightStreamSalt);
				long replayEndExclusive = macroX * MacroChunkGeometry.TilesWidth;
				for (long replayX = 0; replayX < replayEndExclusive; replayX++)
				{
					StepColumn(ref state, replayX, replayX, RightStreamSalt);
				}

				_rightMacroEndStates[macroX - 1] = state;
			}

			long streamX = macroX * MacroChunkGeometry.TilesWidth;
			for (int localX = 0; localX < window.Width; localX++, streamX++)
			{
				StepColumn(ref state, streamX, streamX, RightStreamSalt);
				surfaceLow = Math.Min(surfaceLow, state.Surface);
				surfaceHigh = Math.Max(surfaceHigh, state.Surface);
				rockLow = Math.Min(rockLow, state.Rock);
				rockHigh = Math.Max(rockHigh, state.Rock);
				FillColumn(localX, state.Surface, state.Rock);
			}

			_rightMacroEndStates[macroX] = state;
		}
		else
		{
			SimulationState state;
			if (macroX == -1)
			{
				state = CreateInitialState(LeftStreamSalt);
			}
			else if (!_leftMacroEndStates.TryGetValue(macroX + 1, out state))
			{
				state = CreateInitialState(LeftStreamSalt);
				long replayEndExclusive = -(macroX + 1) * MacroChunkGeometry.TilesWidth;
				for (long replayX = 0; replayX < replayEndExclusive; replayX++)
				{
					StepColumn(ref state, -replayX - 1, replayX, LeftStreamSalt);
				}

				_leftMacroEndStates[macroX + 1] = state;
			}

			long streamX = -(macroX + 1) * MacroChunkGeometry.TilesWidth;
			for (int localX = window.Width - 1; localX >= 0; localX--, streamX++)
			{
				StepColumn(ref state, -streamX - 1, streamX, LeftStreamSalt);
				surfaceLow = Math.Min(surfaceLow, state.Surface);
				surfaceHigh = Math.Max(surfaceHigh, state.Surface);
				rockLow = Math.Min(rockLow, state.Rock);
				rockHigh = Math.Max(rockHigh, state.Rock);
				FillColumn(localX, state.Surface, state.Rock);
			}

			_leftMacroEndStates[macroX] = state;
		}

		Main.worldSurface = (int)(surfaceHigh + 25.0);
		Main.rockLayer = (int)rockHigh;
		Main.rockLayer = Main.worldSurface + (int)((Main.rockLayer - Main.worldSurface) / 6.0) * 6;
		GenVars.worldSurface = surfaceHigh;
		GenVars.worldSurfaceLow = surfaceLow;
		GenVars.worldSurfaceHigh = surfaceHigh;
		GenVars.rockLayer = rockHigh;
		GenVars.rockLayerLow = rockLow;
		GenVars.rockLayerHigh = rockHigh;
		GenVars.waterLine = (int)((Main.rockLayer + Main.maxTilesY) / 2.0);
		GenVars.lavaLine = GenVars.waterLine + 65;
	}

	private SimulationState CreateInitialState(int streamSalt)
	{
		double surface = Main.maxTilesY * 0.3;
		surface *= HashRange(streamSalt, 900, 90, 110) * 0.005;
		double rock = surface + Main.maxTilesY * 0.2;
		rock *= HashRange(streamSalt, 901, 90, 110) * 0.01;
		return new SimulationState { FeatureType = TerrainFeatureType.Plateau, Surface = surface, Rock = rock };
	}

	private void StepColumn(ref SimulationState state, long globalX, long streamX, int streamSalt)
	{
		if (state.SegmentRemaining <= 0)
		{
			state.FeatureType = (TerrainFeatureType)Next(streamX, streamSalt, 100, 0, 5);
			state.SegmentRemaining = Next(streamX, streamSalt, 101, 5, 40);
			if (state.FeatureType == TerrainFeatureType.Plateau)
			{
				state.SegmentRemaining *= (int)(Next(streamX, streamSalt, 102, 5, 30) * 0.2);
			}
			state.SegmentRemaining = Math.Max(1, state.SegmentRemaining);
		}

		state.Surface += GenerateWorldSurfaceOffset(state.FeatureType, streamX, streamSalt);
		double minSurface = Main.maxTilesY * (WorldGen.drunkWorldGen ? 0.15 : 0.17);
		double maxSurface = Main.maxTilesY * (WorldGen.drunkWorldGen ? 0.28 : 0.26);
		if (state.Surface < minSurface || state.Surface > maxSurface)
		{
			state.Surface = Math.Clamp(state.Surface, minSurface, maxSurface);
			state.SegmentRemaining = 0;
		}

		int iterations = CountWhileZero(streamX, streamSalt, 500, 3);
		for (int i = 0; i < iterations; i++)
		{
			state.Rock += NextAt(streamX, streamSalt, 510, i, -2, 3);
		}
		if (state.Rock < state.Surface + Main.maxTilesY * 0.06)
		{
			state.Rock += 1.0;
		}
		if (state.Rock > state.Surface + Main.maxTilesY * 0.35)
		{
			state.Rock -= 1.0;
		}
		state.SegmentRemaining--;
	}

	private double GenerateWorldSurfaceOffset(TerrainFeatureType featureType, long streamX, int streamSalt)
	{
		bool specialWorld = WorldGen.drunkWorldGen || WorldGen.getGoodWorldGen || WorldGen.remixWorldGen;
		int plateauChance = specialWorld && Next(streamX, streamSalt, 250, 0, 2) == 0 ? 6 : 7;
		int slopeChance = specialWorld && Next(streamX, streamSalt, 250, 0, 2) == 0 ? 3 : 4;
		return featureType switch
		{
			TerrainFeatureType.Plateau => SumPlateauOffset(streamX, streamSalt, 300, plateauChance),
			TerrainFeatureType.Hill => -CountWhileZero(streamX, streamSalt, 310, slopeChance) + CountWhileZero(streamX, streamSalt, 320, 10),
			TerrainFeatureType.Dale => CountWhileZero(streamX, streamSalt, 330, slopeChance) - CountWhileZero(streamX, streamSalt, 340, 10),
			TerrainFeatureType.Mountain => -CountWhileZero(streamX, streamSalt, 350, specialWorld ? 3 : 2) + CountWhileZero(streamX, streamSalt, 360, 6),
			TerrainFeatureType.Valley => CountWhileZero(streamX, streamSalt, 370, specialWorld ? 3 : 2) - CountWhileZero(streamX, streamSalt, 380, 5),
			_ => 0.0
		};
	}

	private static void FillColumn(int x, double surface, double rock)
	{
		int surfaceY = (int)surface;
		int rockY = (int)rock;
		for (int y = 0; y < Main.maxTilesY; y++)
		{
			Tile tile = Main.tile[x, y];
			tile.ClearEverything();
			if (y < surfaceY)
			{
				continue;
			}

			tile.HasTile = true;
			tile.TileType = y == surfaceY ? TileID.Grass : y >= rockY ? TileID.Stone : TileID.Dirt;
		}
	}

	private double SumPlateauOffset(long streamX, int streamSalt, int salt, int chance)
	{
		double offset = 0.0;
		for (int i = 0; i < MaxRandomIterations && NextAt(streamX, streamSalt, salt, i, chance) == 0; i++)
		{
			offset += NextAt(streamX, streamSalt, salt + 1, i, -1, 2);
		}
		return offset;
	}

	private int CountWhileZero(long streamX, int streamSalt, int salt, int chance)
	{
		int count = 0;
		while (count < MaxRandomIterations && NextAt(streamX, streamSalt, salt, count, chance) == 0)
		{
			count++;
		}
		return count;
	}

	private int Next(long streamX, int streamSalt, int salt, int min, int max) => NextAt(streamX, streamSalt, salt, 0, min, max);
	private int NextAt(long streamX, int streamSalt, int salt, int callIndex, int max) => NextAt(streamX, streamSalt, salt, callIndex, 0, max);
	private int NextAt(long streamX, int streamSalt, int salt, int callIndex, int min, int max) => HashRange(Mix(streamX, streamSalt, callIndex), salt, min, max);

	private int HashRange(long value, int salt, int min, int max)
	{
		if (max <= min)
		{
			return min;
		}
		unchecked
		{
			long v = value ^ (long)salt * 1103515245L ^ (long)_seed * 2147483647L;
			v = (v ^ (v >> 30)) * -4658895280553007687L;
			v = (v ^ (v >> 27)) * -7723592293110705685L;
			v ^= v >> 31;
			return min + (int)(v & int.MaxValue) % (max - min);
		}
	}

	private static long Mix(long streamX, int streamSalt, int callIndex)
	{
		unchecked
		{
			return streamX * 6364136223846793005L + streamSalt * 1442695040888963407L + callIndex * 22695477L;
		}
	}
}
