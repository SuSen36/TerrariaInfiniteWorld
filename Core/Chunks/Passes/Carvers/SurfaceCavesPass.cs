using System;
using Terraria;
using Terraria.ID;
using Terraria.WorldBuilding;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Carvers;

/// <summary>
/// v21 在岩层洞穴后按区域重放四轮地表挖掘与地下分支隧道，旧版在洞穴阶段续生成。
/// </summary>
public sealed class SurfaceCavesPass : ChunkGenPass
{
	private const int HorizontalInfluenceMargin = 512;
	private const int BeachPadding = 20;
	private const int CandidateSegmentWidth = 1024;
	private const int LeftStreamSalt = 1009;
	private const int RightStreamSalt = 2003;
	private const int MaxRandomIterations = 64;
	private const int MaxCandidateRerolls = 64;
	private const double SurfaceMin = 0.17;
	private const double SurfaceMax = 0.26;
	private const double BeachClampMax = 0.23;
	private const double Stage1Density = 0.002;
	private const double Stage2Density = 0.0007;
	private const double Stage3Density = 0.0003;
	private const double Stage4Density = 0.0004;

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

	private readonly struct RunnerSpec
	{
		public readonly int StrengthMin;
		public readonly int StrengthMax;
		public readonly int StepsMin;
		public readonly int StepsMax;
		public readonly double SpeedY;
		public readonly bool NoYChange;

		public RunnerSpec(int strengthMin, int strengthMax, int stepsMin, int stepsMax, double speedY, bool noYChange)
		{
			StrengthMin = strengthMin;
			StrengthMax = strengthMax;
			StepsMin = stepsMin;
			StepsMax = stepsMax;
			SpeedY = speedY;
			NoYChange = noYChange;
		}
	}

	private static readonly RunnerSpec[] Stage1Specs =
	[
		new RunnerSpec(3, 6, 5, 50, 1.0, false)
	];

	private static readonly RunnerSpec[] Stage2Specs =
	[
		new RunnerSpec(10, 15, 50, 130, 2.0, false)
	];

	private static readonly RunnerSpec[] Stage3Specs =
	[
		new RunnerSpec(12, 25, 150, 500, 4.0, false),
		new RunnerSpec(8, 17, 60, 200, 2.0, false),
		new RunnerSpec(5, 13, 40, 170, 2.0, false)
	];

	private static readonly RunnerSpec[] Stage4Specs =
	[
		new RunnerSpec(7, 12, 150, 250, 1.0, true)
	];

	public SurfaceCavesPass(bool earlyTerrain = false)
		: base("Surface Caves", 1.5f,
			category: earlyTerrain ? PassCategory.TerrainShape : PassCategory.CaveAndCarving,
			readScope: earlyTerrain ? PassReadScope.GlobalLogicalWorld : PassReadScope.TargetPlusLocalNeighbor,
			writeScope: earlyTerrain ? PassWriteScope.TargetChunkOnly : PassWriteScope.ClippedFromSourceEvents,
			randomMode: earlyTerrain ? PassRandomMode.CoordinateSeeded : PassRandomMode.SourceEventSeeded)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		if (ctx.Chunk.GeneratorVersion >= ChunkGenerator.RegionalSurfaceCavesVersion)
			ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplySurfaceCaves(ctx);
		else
			ApplyLegacy(ctx);
	}

	private static void ApplyLegacy(ChunkGenContext ctx)
	{
		long replayMinX = ctx.ChunkStartX - HorizontalInfluenceMargin;
		long replayMaxX = ctx.ChunkStartX + ctx.Geometry.Width + HorizontalInfluenceMargin;
		int[] firstSolidY = new int[checked((int)(replayMaxX - replayMinX))];
		int[] chunkFirstSolidY = new int[ctx.Geometry.Width];
		for (int i = 0; i < chunkFirstSolidY.Length; i++)
		{
			chunkFirstSolidY[i] = -1;
		}
		if (ctx.Chunk.GeneratorVersion == ChunkGenerator.LegacyVersion)
		{
			ReplayTerrainSurface(ctx, replayMinX, replayMaxX, firstSolidY);
		}
		else
		{
			for (int i = 0; i < firstSolidY.Length; i++)
				firstSolidY[i] = ctx.TerrainProfile.GetSurfaceYInt(replayMinX + i);
		}
		int chunkTopY = ctx.ChunkStartY;
		int chunkBottomY = ctx.ChunkStartY + ctx.Geometry.Height;
		int worldSurfaceHighEstimate = 0;
		for (int i = 0; i < firstSolidY.Length; i++)
		{
			if (firstSolidY[i] > worldSurfaceHighEstimate)
			{
				worldSurfaceHighEstimate = firstSolidY[i];
			}
		}

		int surfaceScanTop = Math.Max(0, chunkTopY);
		int surfaceScanBottom = Math.Min(chunkBottomY, worldSurfaceHighEstimate + 96);
		if (surfaceScanTop < surfaceScanBottom)
		{
			for (int localX = 0; localX < ctx.Geometry.Width; localX++)
			{
				long globalX = ctx.GlobalX(localX);
				int replayIndex = (int)(globalX - replayMinX);
				int firstSolidInChunk = -1;
				for (int globalY = surfaceScanTop; globalY < surfaceScanBottom; globalY++)
				{
					int localY = globalY - ctx.ChunkStartY;
					if (!ctx.Chunk[localX, localY].HasTile)
					{
						continue;
					}

					firstSolidInChunk = globalY;
					break;
				}

				if (firstSolidInChunk >= 0)
				{
					firstSolidY[replayIndex] = firstSolidInChunk;
					chunkFirstSolidY[localX] = firstSolidInChunk;
				}
			}
		}
		int centerHalfWidthStage1 = (int)(Main.maxTilesX * 0.05);
		int centerHalfWidthStage2 = (int)(Main.maxTilesX * 0.07);
		int centerHalfWidthStage34 = (int)(Main.maxTilesX * 0.10);
		int stage5MinY = (int)Math.Round(ctx.RockLayerBase);
		int stage5MaxY = ctx.MaxTilesY - 400;
		long minSegment = ChunkGeometry.FloorDiv(replayMinX, CandidateSegmentWidth);
		long maxSegment = ChunkGeometry.FloorDiv(replayMaxX - 1, CandidateSegmentWidth);

		ExecuteRunnerStage(ctx, firstSolidY, chunkFirstSolidY, replayMinX, replayMaxX, minSegment, maxSegment, centerHalfWidthStage1, 110, 111, Stage1Density * (WorldGen.remixWorldGen ? 3.0 : 1.0), Stage1Specs);
		ExecuteRunnerStage(ctx, firstSolidY, chunkFirstSolidY, replayMinX, replayMaxX, minSegment, maxSegment, centerHalfWidthStage2, 210, 211, Stage2Density * (WorldGen.remixWorldGen ? 3.0 : 1.0), Stage2Specs);
		ExecuteRunnerStage(ctx, firstSolidY, chunkFirstSolidY, replayMinX, replayMaxX, minSegment, maxSegment, centerHalfWidthStage34, 310, 311, Stage3Density * (WorldGen.remixWorldGen ? 3.0 : 1.0), Stage3Specs);
		ExecuteRunnerStage(ctx, firstSolidY, chunkFirstSolidY, replayMinX, replayMaxX, minSegment, maxSegment, centerHalfWidthStage34, 410, 411, Stage4Density, Stage4Specs);

		// 原版第五轮：5 * (width / 4200) 次 Caverer
		if (stage5MaxY > stage5MinY)
		{
			for (long segmentIndex = minSegment; segmentIndex <= maxSegment; segmentIndex++)
			{
				long segmentStartX = segmentIndex * CandidateSegmentWidth;
				DeterministicRandom rng = new(ctx.Hash(segmentIndex, 510));
				int attempts = GetAttemptCount(ctx, segmentIndex, 511, 5.0 / 4200.0);
				for (int attempt = 0; attempt < attempts; attempt++)
				{
					long globalX = 0;
					bool found = false;
					for (int reroll = 0; reroll < MaxCandidateRerolls; reroll++)
					{
						globalX = segmentStartX + rng.NextInt(CandidateSegmentWidth);
						if (globalX < replayMinX || globalX >= replayMaxX || TouchesBeachOrOcean(ctx, globalX))
						{
							continue;
						}

						found = true;
						break;
					}

					if (!found)
					{
						continue;
					}

					ApplyCaverer(ctx, ref rng, globalX, rng.NextInt(stage5MinY, stage5MaxY));
				}
			}
		}
	}

	private static void ExecuteRunnerStage(
		ChunkGenContext ctx,
		int[] firstSolidY,
		int[] chunkFirstSolidY,
		long replayMinX,
		long replayMaxX,
		long minSegment,
		long maxSegment,
		int centerHalfWidth,
		int segmentSeedSalt,
		int attemptSalt,
		double density,
		RunnerSpec[] specs)
	{
		for (long segmentIndex = minSegment; segmentIndex <= maxSegment; segmentIndex++)
		{
			long segmentStartX = segmentIndex * CandidateSegmentWidth;
			DeterministicRandom rng = new(ctx.Hash(segmentIndex, segmentSeedSalt));
			int attempts = GetAttemptCount(ctx, segmentIndex, attemptSalt, density);
			for (int attempt = 0; attempt < attempts; attempt++)
			{
				if (!TrySelectCandidateX(ctx, ref rng, replayMinX, replayMaxX, segmentStartX, centerHalfWidth, out long globalX))
				{
					continue;
				}

				int startY = firstSolidY[(int)(globalX - replayMinX)];
				for (int i = 0; i < specs.Length; i++)
				{
					RunnerSpec spec = specs[i];
					ApplyTileRunner(
						ctx,
						ref rng,
						globalX,
						startY,
						rng.NextInt(spec.StrengthMin, spec.StrengthMax),
						rng.NextInt(spec.StepsMin, spec.StepsMax),
						-1,
						false,
						spec.NoYChange ? 0.0 : rng.NextInt(-10, 11) * 0.1,
						spec.SpeedY,
						spec.NoYChange,
						currentChunkFirstSolidY: chunkFirstSolidY);
				}
			}
		}
	}

	private static bool TrySelectCandidateX(
		ChunkGenContext ctx,
		ref DeterministicRandom rng,
		long replayMinX,
		long replayMaxX,
		long segmentStartX,
		int centerHalfWidth,
		out long globalX)
	{
		for (int reroll = 0; reroll < MaxCandidateRerolls; reroll++)
		{
			globalX = segmentStartX + rng.NextInt(CandidateSegmentWidth);
			if (globalX < replayMinX || globalX >= replayMaxX || Math.Abs(globalX) < centerHalfWidth || TouchesBeachOrOcean(ctx, globalX))
			{
				continue;
			}

			return true;
		}

		globalX = 0;
		return false;
	}

	private static int GetAttemptCount(ChunkGenContext ctx, long segmentIndex, int salt, double density)
	{
		double exact = CandidateSegmentWidth * density;
		int attempts = (int)exact;
		double fractional = exact - attempts;
		if (fractional > 0.0 && ctx.Hash(segmentIndex, salt) / (double)int.MaxValue < fractional)
		{
			attempts++;
		}

		return attempts;
	}

	private static bool TouchesBeachOrOcean(ChunkGenContext ctx, long globalX)
	{
		BiomeType center = ctx.BiomeStream.GetBiome(globalX);
		if (center == BiomeType.Beach || center == BiomeType.Ocean)
		{
			return true;
		}

		BiomeType left = ctx.BiomeStream.GetBiome(globalX - BeachPadding);
		if (left == BiomeType.Beach || left == BiomeType.Ocean)
		{
			return true;
		}

		BiomeType right = ctx.BiomeStream.GetBiome(globalX + BeachPadding);
		return right == BiomeType.Beach || right == BiomeType.Ocean;
	}

	private static void ReplayTerrainSurface(ChunkGenContext ctx, long minX, long maxX, int[] firstSolidY)
	{
		if (minX >= 0)
		{
			SimulationState state = CreateInitialState(ctx, RightStreamSalt);
			for (long streamX = 0; streamX < maxX; streamX++)
			{
				long globalX = streamX;
				StepColumn(ctx, ref state, globalX, streamX, RightStreamSalt);
				if (streamX >= minX)
				{
					firstSolidY[(int)(streamX - minX)] = (int)Math.Round(state.Surface);
				}
			}

			return;
		}

		if (maxX <= 0)
		{
			SimulationState state = CreateInitialState(ctx, LeftStreamSalt);
			for (long streamX = 0; streamX <= -minX - 1; streamX++)
			{
				long globalX = -streamX - 1;
				StepColumn(ctx, ref state, globalX, streamX, LeftStreamSalt);
				if (globalX < maxX)
				{
					firstSolidY[(int)(globalX - minX)] = (int)Math.Round(state.Surface);
				}
			}

			return;
		}

		SimulationState leftState = CreateInitialState(ctx, LeftStreamSalt);
		for (long streamX = 0; streamX <= -minX - 1; streamX++)
		{
			long globalX = -streamX - 1;
			StepColumn(ctx, ref leftState, globalX, streamX, LeftStreamSalt);
			firstSolidY[(int)(globalX - minX)] = (int)Math.Round(leftState.Surface);
		}

		SimulationState rightState = CreateInitialState(ctx, RightStreamSalt);
		for (long streamX = 0; streamX < maxX; streamX++)
		{
			long globalX = streamX;
			StepColumn(ctx, ref rightState, globalX, streamX, RightStreamSalt);
			firstSolidY[(int)(streamX - minX)] = (int)Math.Round(rightState.Surface);
		}
	}

	private static SimulationState CreateInitialState(ChunkGenContext ctx, int streamSalt)
	{
		double surface = ctx.MaxTilesY * 0.3;
		surface *= HashRange(ctx, streamSalt, 900, 90, 110) * 0.005;
		double rock = surface + ctx.MaxTilesY * 0.2;
		rock *= HashRange(ctx, streamSalt, 901, 90, 110) * 0.01;
		if (WorldGen.remixWorldGen)
		{
			rock = ctx.MaxTilesY * (ctx.MaxTilesY > 2500 ? 0.6 : 0.5);
			rock *= HashRange(ctx, streamSalt, 902, 95, 106) * 0.01;
		}

		return new SimulationState
		{
			FeatureType = TerrainFeatureType.Plateau,
			SegmentRemaining = 0,
			Surface = surface,
			Rock = rock
		};
	}

	private static void StepColumn(ChunkGenContext ctx, ref SimulationState state, long globalX, long streamX, int streamSalt)
	{
		if (state.SegmentRemaining <= 0)
		{
			state.FeatureType = (TerrainFeatureType)Next(ctx, streamX, streamSalt, 100, 0, 5);
			state.SegmentRemaining = Next(ctx, streamX, streamSalt, 101, 5, 40);
			if (state.FeatureType == TerrainFeatureType.Plateau)
			{
				state.SegmentRemaining *= (int)(Next(ctx, streamX, streamSalt, 102, 5, 30) * 0.2);
			}

			if (state.SegmentRemaining < 1)
			{
				state.SegmentRemaining = 1;
			}
		}

		bool specialWorld = WorldGen.drunkWorldGen || WorldGen.getGoodWorldGen || WorldGen.remixWorldGen;
		if (specialWorld && Next(ctx, streamX, streamSalt, 250, 0, 2) == 0)
		{
			switch (state.FeatureType)
			{
				case TerrainFeatureType.Plateau:
					state.Surface += SumPlateauOffset(ctx, streamX, streamSalt, 200, 6);
					break;
				case TerrainFeatureType.Hill:
					state.Surface += -CountWhileZero(ctx, streamX, streamSalt, 210, 3) + CountWhileZero(ctx, streamX, streamSalt, 220, 10);
					break;
				case TerrainFeatureType.Dale:
					state.Surface += CountWhileZero(ctx, streamX, streamSalt, 230, 3) - CountWhileZero(ctx, streamX, streamSalt, 240, 10);
					break;
				case TerrainFeatureType.Mountain:
					state.Surface += -CountWhileNotZero(ctx, streamX, streamSalt, 250, 3) + CountWhileZero(ctx, streamX, streamSalt, 260, 6);
					break;
				case TerrainFeatureType.Valley:
					state.Surface += CountWhileNotZero(ctx, streamX, streamSalt, 270, 3) - CountWhileZero(ctx, streamX, streamSalt, 280, 5);
					break;
			}
		}
		else
		{
			switch (state.FeatureType)
			{
				case TerrainFeatureType.Plateau:
					state.Surface += SumPlateauOffset(ctx, streamX, streamSalt, 300, 7);
					break;
				case TerrainFeatureType.Hill:
					state.Surface += -CountWhileZero(ctx, streamX, streamSalt, 310, 4) + CountWhileZero(ctx, streamX, streamSalt, 320, 10);
					break;
				case TerrainFeatureType.Dale:
					state.Surface += CountWhileZero(ctx, streamX, streamSalt, 330, 4) - CountWhileZero(ctx, streamX, streamSalt, 340, 10);
					break;
				case TerrainFeatureType.Mountain:
					state.Surface += -CountWhileZero(ctx, streamX, streamSalt, 350, 2) + CountWhileZero(ctx, streamX, streamSalt, 360, 6);
					break;
				case TerrainFeatureType.Valley:
					state.Surface += CountWhileZero(ctx, streamX, streamSalt, 370, 2) - CountWhileZero(ctx, streamX, streamSalt, 380, 5);
					break;
			}
		}

		double minY = ctx.MaxTilesY * SurfaceMin;
		double maxY = ctx.MaxTilesY * SurfaceMax;
		double beachMax = ctx.MaxTilesY * BeachClampMax;
		if (WorldGen.drunkWorldGen)
		{
			minY = ctx.MaxTilesY * 0.15;
			maxY = ctx.MaxTilesY * 0.28;
		}

		BiomeType biome = ctx.BiomeStream.GetBiome(globalX);
		if (biome == BiomeType.Beach || biome == BiomeType.Ocean)
		{
			state.Surface = Math.Clamp(state.Surface, ctx.MaxTilesY * SurfaceMin, beachMax);
		}
		else if (state.Surface < minY)
		{
			state.Surface = minY;
			state.SegmentRemaining = 0;
		}
		else if (state.Surface > maxY)
		{
			state.Surface = maxY;
			state.SegmentRemaining = 0;
		}

		int iterations = CountWhileZero(ctx, streamX, streamSalt, 500, 3);
		for (int i = 0; i < iterations; i++)
		{
			state.Rock += Next(ctx, streamX, streamSalt, 510, i, -2, 3);
		}

		if (WorldGen.remixWorldGen)
		{
			double remixMax = ctx.MaxTilesY * (ctx.MaxTilesY > 2500 ? 0.7 : 0.6);
			if (state.Rock > remixMax)
			{
				state.Rock -= 1.0;
			}
		}
		else
		{
			if (state.Rock < state.Surface + ctx.MaxTilesY * 0.06)
			{
				state.Rock += 1.0;
			}

			if (state.Rock > state.Surface + ctx.MaxTilesY * 0.35)
			{
				state.Rock -= 1.0;
			}
		}

		state.SegmentRemaining--;
	}

	private static double SumPlateauOffset(ChunkGenContext ctx, long streamX, int streamSalt, int salt, int chance)
	{
		double offset = 0.0;
		for (int i = 0; i < MaxRandomIterations; i++)
		{
			if (Next(ctx, streamX, streamSalt, salt, i, 0, chance) != 0)
			{
				break;
			}

			offset += Next(ctx, streamX, streamSalt, salt + 1, i, -1, 2);
		}

		return offset;
	}

	private static int CountWhileZero(ChunkGenContext ctx, long streamX, int streamSalt, int salt, int chance)
	{
		int count = 0;
		for (int i = 0; i < MaxRandomIterations; i++)
		{
			if (Next(ctx, streamX, streamSalt, salt, i, 0, chance) != 0)
			{
				break;
			}

			count++;
		}

		return count;
	}

	private static int CountWhileNotZero(ChunkGenContext ctx, long streamX, int streamSalt, int salt, int chance)
	{
		int count = 0;
		for (int i = 0; i < MaxRandomIterations; i++)
		{
			if (Next(ctx, streamX, streamSalt, salt, i, 0, chance) == 0)
			{
				break;
			}

			count++;
		}

		return count;
	}

	private static int Next(ChunkGenContext ctx, long streamX, int streamSalt, int salt, int min, int max)
	{
		return Next(ctx, streamX, streamSalt, salt, 0, min, max);
	}

	private static int Next(ChunkGenContext ctx, long streamX, int streamSalt, int salt, int callIndex, int min, int max)
	{
		return HashRange(ctx, Mix(streamX, streamSalt, callIndex), salt, min, max);
	}

	private static int HashRange(ChunkGenContext ctx, long value, int salt, int min, int max)
	{
		return max <= min ? min : min + ctx.Hash(value, salt) % (max - min);
	}

	private static long Mix(long streamX, int streamSalt, int callIndex)
	{
		unchecked
		{
			return streamX * 6364136223846793005L + streamSalt * 1442695040888963407L + callIndex * 22695477L;
		}
	}

	private static void ApplyTileRunner(
		ChunkGenContext ctx,
		ref DeterministicRandom rng,
		double startX,
		double startY,
		double strength,
		int steps,
		int type,
		bool addTile,
		double speedX,
		double speedY,
		bool noYChange,
		int ignoreTileType = -1,
		bool overRide = false,
		int[] currentChunkFirstSolidY = null)
	{
		if (!GenVars.mudWall)
		{
			if (WorldGen.drunkWorldGen)
			{
				strength *= 1.0 + rng.NextInt(-80, 81) * 0.01;
				steps = (int)(steps * (1.0 + rng.NextInt(-80, 81) * 0.01));
			}
			else if (WorldGen.remixWorldGen)
			{
				strength *= 1.0 + rng.NextInt(-50, 51) * 0.01;
			}
			else if (WorldGen.getGoodWorldGen && type != 57)
			{
				strength *= 1.0 + rng.NextInt(-80, 81) * 0.015;
				steps += rng.NextInt(3);
			}
		}

		if (steps <= 0)
		{
			return;
		}

		double currentStrength = strength;
		double remainingSteps = steps;
		double x = startX;
		double y = startY;
		double velocityX = rng.NextInt(-10, 11) * 0.1;
		double velocityY = rng.NextInt(-10, 11) * 0.1;
		bool placeLihzahrdWall = type == 368;
		bool placeHiveWall = type == 367;
		bool lava = false;
		if (WorldGen.getGoodWorldGen && rng.NextInt(4) == 0)
		{
			lava = true;
		}

		if (speedX != 0.0 || speedY != 0.0)
		{
			velocityX = speedX;
			velocityY = speedY;
		}

		while (currentStrength > 0.0 && remainingSteps > 0.0)
		{
			if (WorldGen.drunkWorldGen && rng.NextInt(30) == 0)
			{
				x += rng.NextInt(-100, 101) * 0.05;
				y += rng.NextInt(-100, 101) * 0.05;
			}

			if (y < 0.0 && remainingSteps > 0.0 && type == TileID.Mud)
			{
				remainingSteps = 0.0;
			}

			currentStrength = strength * (remainingSteps / steps);
			remainingSteps -= 1.0;
			int minX = (int)(x - currentStrength * 0.5);
			int maxX = (int)(x + currentStrength * 0.5);
			int minY = Math.Max(1, (int)(y - currentStrength * 0.5));
			int maxY = Math.Min(ctx.MaxTilesY - 1, (int)(y + currentStrength * 0.5));
			for (int globalTileX = minX; globalTileX < maxX; globalTileX++)
			{
				if (globalTileX < ctx.ChunkStartX || globalTileX >= ctx.ChunkStartX + ctx.Geometry.Width)
				{
					continue;
				}

				int localX = (int)(globalTileX - ctx.ChunkStartX);
				int columnMinY = minY;
				if (currentChunkFirstSolidY != null)
				{
					int firstSolidInColumn = currentChunkFirstSolidY[localX];
					if (firstSolidInColumn < 0)
					{
						continue;
					}

					if (columnMinY < firstSolidInColumn)
					{
						columnMinY = firstSolidInColumn;
					}
				}

				for (int globalTileY = columnMinY; globalTileY < maxY; globalTileY++)
				{
					if ((WorldGen.drunkWorldGen && globalTileY < ctx.MaxTilesY - 300 && type == 57) || (ignoreTileType >= 0 && TryGetTileInChunk(ctx, globalTileX, globalTileY, out TileSnapshot ignoredTile) && ignoredTile.HasTile && ignoredTile.TileType == ignoreTileType))
					{
						continue;
					}

					double jitter = 1.0 + rng.NextInt(-10, 11) * 0.015;
					if (Math.Abs(globalTileX - x) + Math.Abs(globalTileY - y) >= currentStrength * 0.5 * jitter)
					{
						continue;
					}

					int localY = globalTileY - ctx.ChunkStartY;
					if (localY < 0 || localY >= ctx.Geometry.Height)
					{
						continue;
					}

					TileSnapshot tile = ctx.Chunk[localX, localY];
					if (GenVars.mudWall && globalTileY > ctx.WorldSurfaceBase && TryGetWallTypeInChunk(ctx, globalTileX, globalTileY - 1, out ushort topWallType) && topWallType != WallID.DirtUnsafe && globalTileY < ctx.MaxTilesY - 210 - rng.NextInt(3))
					{
						double mudWallJitter = 1.0 + rng.NextInt(-10, 11) * 0.01;
						if (Math.Abs(globalTileX - x) + Math.Abs(globalTileY - y) < currentStrength * 0.45 * mudWallJitter)
						{
							if (globalTileY > GenVars.lavaLine - rng.NextInt(0, 4) - 50)
							{
								bool hasMudWallNeighbor =
									(TryGetWallTypeInChunk(ctx, globalTileX, globalTileY - 1, out ushort upMudWallType) && upMudWallType == 64) ||
									(TryGetWallTypeInChunk(ctx, globalTileX, globalTileY + 1, out ushort downMudWallType) && downMudWallType == 64) ||
									(TryGetWallTypeInChunk(ctx, globalTileX - 1, globalTileY, out ushort leftMudWallType) && leftMudWallType == 64) ||
									(TryGetWallTypeInChunk(ctx, globalTileX + 1, globalTileY, out ushort rightMudWallType) && rightMudWallType == 64);
								if (!hasMudWallNeighbor)
								{
									PlaceWallInChunk(ref tile, 15);
								}
							}
							else
							{
								bool hasHiveUnsafeWallNeighbor =
									(TryGetWallTypeInChunk(ctx, globalTileX, globalTileY - 1, out ushort upHiveWallType) && upHiveWallType == 15) ||
									(TryGetWallTypeInChunk(ctx, globalTileX, globalTileY + 1, out ushort downHiveWallType) && downHiveWallType == 15) ||
									(TryGetWallTypeInChunk(ctx, globalTileX - 1, globalTileY, out ushort leftHiveWallType) && leftHiveWallType == 15) ||
									(TryGetWallTypeInChunk(ctx, globalTileX + 1, globalTileY, out ushort rightHiveWallType) && rightHiveWallType == 15);
								if (!hasHiveUnsafeWallNeighbor)
								{
									PlaceWallInChunk(ref tile, 64);
								}
							}
						}
					}

					if (type < 0)
					{
						if (tile.HasTile && tile.TileType == TileID.Sand)
						{
							continue;
						}

						if (type == -2 && tile.HasTile && (globalTileY < GenVars.waterLine || globalTileY > GenVars.lavaLine))
						{
							tile.LiquidAmount = byte.MaxValue;
							bool fillWithLava = lava;
							if (WorldGen.remixWorldGen)
							{
								if (globalTileY > GenVars.lavaLine && (globalTileY < ctx.RockLayerBase - 80.0 || globalTileY > ctx.MaxTilesY - 350) && !IsOceanDepthsEquivalent(ctx, globalTileX, globalTileY))
								{
									fillWithLava = true;
								}
							}
							else if (globalTileY > GenVars.lavaLine)
							{
								fillWithLava = true;
							}

							tile.LiquidKind = fillWithLava ? LiquidKind.Lava : LiquidKind.Water;
						}

						tile.HasTile = false;
						if (noYChange && globalTileY < ctx.WorldSurfaceBase && type != TileID.Mud)
						{
							tile.WallType = WallID.DirtUnsafe;
						}

						ctx.Chunk.SetTileWithoutDirty(localX, localY, tile);
						continue;
					}

					if (placeLihzahrdWall)
					{
						double wallJitter = 1.0 + rng.NextInt(-10, 11) * 0.01;
						if (Math.Abs(globalTileX - x) + Math.Abs(globalTileY - y) < currentStrength * 0.3 * wallJitter)
						{
							PlaceWallInChunk(ref tile, 180);
						}
					}

					if (placeHiveWall)
					{
						double wallJitter = 1.0 + rng.NextInt(-10, 11) * 0.01;
						if (Math.Abs(globalTileX - x) + Math.Abs(globalTileY - y) < currentStrength * 0.3 * wallJitter)
						{
							PlaceWallInChunk(ref tile, 178);
						}
					}

					if (overRide || !tile.HasTile)
					{
						bool blocked = Main.tileStone[type] && tile.TileType != TileID.Stone;
						if (!TileID.Sets.CanBeClearedDuringGeneration[tile.TileType])
						{
							blocked = true;
						}

						switch (tile.TileType)
						{
							case TileID.Sand:
								if (type == TileID.Mud && IsInUndergroundDesert(ctx, localX, globalTileX, globalTileY))
								{
									blocked = true;
								}
								if (type == 40)
								{
									blocked = true;
								}
								if (type != TileID.Mud && globalTileY < ctx.WorldSurfaceBase)
								{
									blocked = true;
								}
								break;
							case 45:
							case 147:
							case 189:
							case 190:
							case 196:
							case 460:
								blocked = true;
								break;
							case 396:
							case 397:
								blocked = !TileID.Sets.Ore[type];
								break;
							case TileID.Stone:
								if (type == TileID.Mud && globalTileY < ctx.WorldSurfaceBase + rng.NextInt(-50, 50))
								{
									blocked = true;
								}
								break;
							case 367:
							case 368:
								if (type == TileID.Mud)
								{
									blocked = true;
								}
								break;
						}

						if (!blocked)
						{
							tile.TileType = (ushort)type;
						}
					}

					if (addTile)
					{
						tile.HasTile = true;
						tile.LiquidAmount = 0;
						tile.LiquidKind = LiquidKind.None;
					}

					if (noYChange && globalTileY < ctx.WorldSurfaceBase && type != TileID.Mud)
					{
						tile.WallType = WallID.DirtUnsafe;
					}

					if (type == TileID.Mud && globalTileY > GenVars.waterLine && tile.LiquidAmount > 0)
					{
						tile.LiquidKind = LiquidKind.None;
						tile.LiquidAmount = 0;
					}

					ctx.Chunk.SetTileWithoutDirty(localX, localY, tile);
				}
			}

			x += velocityX;
			y += velocityY;
			if ((!WorldGen.drunkWorldGen || rng.NextInt(3) != 0) && currentStrength > 50.0)
			{
				x += velocityX;
				y += velocityY;
				remainingSteps -= 1.0;
				velocityY += rng.NextInt(-10, 11) * 0.05;
				velocityX += rng.NextInt(-10, 11) * 0.05;
				if (currentStrength > 100.0)
				{
					x += velocityX;
					y += velocityY;
					remainingSteps -= 1.0;
					velocityY += rng.NextInt(-10, 11) * 0.05;
					velocityX += rng.NextInt(-10, 11) * 0.05;
					if (currentStrength > 150.0)
					{
						x += velocityX;
						y += velocityY;
						remainingSteps -= 1.0;
						velocityY += rng.NextInt(-10, 11) * 0.05;
						velocityX += rng.NextInt(-10, 11) * 0.05;
						if (currentStrength > 200.0)
						{
							x += velocityX;
							y += velocityY;
							remainingSteps -= 1.0;
							velocityY += rng.NextInt(-10, 11) * 0.05;
							velocityX += rng.NextInt(-10, 11) * 0.05;
							if (currentStrength > 250.0)
							{
								x += velocityX;
								y += velocityY;
								remainingSteps -= 1.0;
								velocityY += rng.NextInt(-10, 11) * 0.05;
								velocityX += rng.NextInt(-10, 11) * 0.05;
								if (currentStrength > 300.0)
								{
									x += velocityX;
									y += velocityY;
									remainingSteps -= 1.0;
									velocityY += rng.NextInt(-10, 11) * 0.05;
									velocityX += rng.NextInt(-10, 11) * 0.05;
									if (currentStrength > 400.0)
									{
										x += velocityX;
										y += velocityY;
										remainingSteps -= 1.0;
										velocityY += rng.NextInt(-10, 11) * 0.05;
										velocityX += rng.NextInt(-10, 11) * 0.05;
										if (currentStrength > 500.0)
										{
											x += velocityX;
											y += velocityY;
											remainingSteps -= 1.0;
											velocityY += rng.NextInt(-10, 11) * 0.05;
											velocityX += rng.NextInt(-10, 11) * 0.05;
										}
									}
								}
							}
						}
					}
				}
			}
		}
	}

	private static void ApplyCaverer(ChunkGenContext ctx, ref DeterministicRandom rng, long startX, int startY)
	{
		switch (rng.NextInt(2))
		{
			case 0:
			{
				int count = rng.NextInt(7, 9);
				double xDir = rng.NextInt(100) * 0.01;
				double yDir = 1.0 - xDir;
				if (rng.NextInt(2) == 0)
				{
					xDir = -xDir;
				}

				if (rng.NextInt(2) == 0)
				{
					yDir = -yDir;
				}

				double currentX = startX;
				double currentY = startY;
				for (int i = 0; i < count; i++)
				{
					(currentX, currentY) = DigTunnel(ctx, ref rng, currentX, currentY, xDir, yDir, rng.NextInt(6, 20), rng.NextInt(4, 9), false);
					xDir = Math.Clamp(xDir + rng.NextInt(-20, 21) * 0.1, -1.5, 1.5);
					yDir = Math.Clamp(yDir + rng.NextInt(-20, 21) * 0.1, -1.5, 1.5);
					double branchXDir = rng.NextInt(100) * 0.01;
					double branchYDir = 1.0 - branchXDir;
					if (rng.NextInt(2) == 0)
					{
						branchXDir = -branchXDir;
					}

					if (rng.NextInt(2) == 0)
					{
						branchYDir = -branchYDir;
					}

					(double branchX, double branchY) = DigTunnel(ctx, ref rng, currentX, currentY, branchXDir, branchYDir, rng.NextInt(30, 50), rng.NextInt(3, 6), false);
					ApplyTileRunner(ctx, ref rng, branchX, branchY, rng.NextInt(10, 20), rng.NextInt(5, 10), -1, false, 0.0, 0.0, false);
				}

				break;
			}
			case 1:
			{
				int count = rng.NextInt(15, 30);
				double xDir = rng.NextInt(100) * 0.01;
				double yDir = 1.0 - xDir;
				if (rng.NextInt(2) == 0)
				{
					xDir = -xDir;
				}

				if (rng.NextInt(2) == 0)
				{
					yDir = -yDir;
				}

				double currentX = startX;
				double currentY = startY;
				for (int i = 0; i < count; i++)
				{
					(currentX, currentY) = DigTunnel(ctx, ref rng, currentX, currentY, xDir, yDir, rng.NextInt(5, 15), rng.NextInt(2, 6), true);
					xDir = Math.Clamp(xDir + rng.NextInt(-20, 21) * 0.1, -1.5, 1.5);
					yDir = Math.Clamp(yDir + rng.NextInt(-20, 21) * 0.1, -1.5, 1.5);
				}

				break;
			}
		}
	}

	private static (double X, double Y) DigTunnel(
		ChunkGenContext ctx,
		ref DeterministicRandom rng,
		double startX,
		double startY,
		double xDir,
		double yDir,
		int steps,
		int size,
		bool wet)
	{
		double x = startX;
		double y = Math.Clamp(startY, size + 1.0, ctx.MaxTilesY - size - 1.0);
		double driftX = 0.0;
		double driftY = 0.0;
		double radius = size;
		for (int step = 0; step < steps; step++)
		{
			for (int globalTileX = (int)(x - radius); globalTileX <= x + radius; globalTileX++)
			{
				for (int globalTileY = (int)(y - radius); globalTileY <= y + radius; globalTileY++)
				{
					if (globalTileY < 0 || globalTileY >= ctx.MaxTilesY)
					{
						continue;
					}

					double jitter = 1.0 + rng.NextInt(-10, 11) * 0.005;
					if (Math.Abs(globalTileX - x) + Math.Abs(globalTileY - y) >= radius * jitter)
					{
						continue;
					}

					if (!TryGetLocalCoords(ctx, globalTileX, globalTileY, out int localX, out int localY))
					{
						continue;
					}

					TileSnapshot tile = ctx.Chunk[localX, localY];
					tile.HasTile = false;
					if (wet)
					{
						tile.LiquidAmount = byte.MaxValue;
						tile.LiquidKind = LiquidKind.Water;
					}

					ctx.Chunk.SetTileWithoutDirty(localX, localY, tile);
				}
			}

			radius += rng.NextInt(-50, 51) * 0.03;
			radius = Math.Clamp(radius, size * 0.6, size * 2.0);
			driftX = Math.Clamp(driftX + rng.NextInt(-20, 21) * 0.01, -1.0, 1.0);
			driftY = Math.Clamp(driftY + rng.NextInt(-20, 21) * 0.01, -1.0, 1.0);
			x += (xDir + driftX) * 0.6;
			y += (yDir + driftY) * 0.6;
		}

		return (x, y);
	}

	private static bool TryGetLocalCoords(ChunkGenContext ctx, long globalX, int globalY, out int localX, out int localY)
	{
		localX = (int)(globalX - ctx.ChunkStartX);
		localY = globalY - ctx.ChunkStartY;
		return localX >= 0 && localX < ctx.Geometry.Width && localY >= 0 && localY < ctx.Geometry.Height;
	}

	private static bool TryGetTileInChunk(ChunkGenContext ctx, long globalX, int globalY, out TileSnapshot tile)
	{
		if (TryGetLocalCoords(ctx, globalX, globalY, out int localX, out int localY))
		{
			tile = ctx.Chunk[localX, localY];
			return true;
		}

		tile = default;
		return false;
	}

	private static bool TryGetWallTypeInChunk(ChunkGenContext ctx, long globalX, int globalY, out ushort wallType)
	{
		if (TryGetTileInChunk(ctx, globalX, globalY, out TileSnapshot tile))
		{
			wallType = tile.WallType;
			return true;
		}

		wallType = WallID.None;
		return false;
	}

	private static bool IsInUndergroundDesert(ChunkGenContext ctx, int localX, long globalX, int globalY)
	{
		if (ctx.BiomeStream.GetBiome(globalX) != BiomeType.Desert)
		{
			return false;
		}

		BiomeSegment region = ctx.BiomeStream.GetSegment(globalX);
		long regionCenterX = region.StartX + region.Width / 2;
		double halfRegionWidth = Math.Max(1.0, region.Width * 0.5);
		double edgeFactor = Math.Abs(globalX - regionCenterX) / halfRegionWidth;
		if (edgeFactor > 1.0)
		{
			edgeFactor = 1.0;
		}

		double interiorFactor = 1.0 - edgeFactor;
		int surfaceY = ctx.SurfaceYInt[localX];
		int desertBottomY = ctx.RockLayerY[localX] + 30 + (int)(interiorFactor * 60.0);
		return globalY > surfaceY && globalY <= desertBottomY;
	}

	private static bool IsOceanDepthsEquivalent(ChunkGenContext ctx, long globalX, int globalY)
	{
		double oceanLevel = (ctx.WorldSurfaceBase + ctx.RockLayerBase) / 2.0 + 40.0;
		if (globalY > oceanLevel)
		{
			return false;
		}

		BiomeType biome = ctx.BiomeStream.GetBiome(globalX);
		return biome == BiomeType.Beach || biome == BiomeType.Ocean;
	}

	private static void PlaceWallInChunk(ref TileSnapshot tile, ushort wallType)
	{
		if (tile.WallType == WallID.None)
		{
			tile.WallType = wallType;
		}
	}

	private struct DeterministicRandom
	{
		private uint _state;

		public DeterministicRandom(int seed)
		{
			_state = (uint)seed + 0x9E3779B9u;
			if (_state == 0)
			{
				_state = 1;
			}
		}

		public int NextInt(int maxExclusive)
		{
			if (maxExclusive <= 0)
			{
				return 0;
			}

			return (int)(NextUInt() % (uint)maxExclusive);
		}

		public int NextInt(int minInclusive, int maxExclusive)
		{
			if (maxExclusive <= minInclusive)
			{
				return minInclusive;
			}

			return minInclusive + NextInt(maxExclusive - minInclusive);
		}

		private uint NextUInt()
		{
			uint x = _state;
			x ^= x << 13;
			x ^= x >> 17;
			x ^= x << 5;
			_state = x;
			return x;
		}
	}
}
