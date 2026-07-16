using System;
using Terraria;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.NoiseTerrain;

/// <summary>
/// 地形 Pass。职责限定为原版 TerrainPass 负责的地表、岩层和列填充。
/// 为适配 chunk 独立生成，使用按列确定性的随机近似原版顺序随机流。
/// </summary>
public sealed class TerrainPass : ChunkGenPass
{
	private readonly int _seed;
	private readonly int _maxTilesY;

	private const double SurfaceMin = 0.17;
	private const double SurfaceMax = 0.26;
	private const double BeachClampMax = 0.23;
	private const int LeftStreamSalt = 1009;
	private const int RightStreamSalt = 2003;
	private const int MaxRandomIterations = 64;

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

	public TerrainPass(int seed, int maxTilesY)
		: base("Terrain", 449.3721923828125)
	{
		_seed = seed;
		_maxTilesY = maxTilesY;
	}

	public override void Apply(ChunkGenContext ctx)
	{
		long chunkStartX = ctx.ChunkStartX;
		int width = ctx.Geometry.Width;
		long chunkEndX = chunkStartX + width;
		SimulationState state;
		if (chunkStartX >= 0)
		{
			state = CreateInitialState(RightStreamSalt);
			for (long streamX = 0; streamX < chunkEndX; streamX++)
			{
				long globalX = streamX;
				StepColumn(ref state, globalX, streamX, RightStreamSalt, ctx.BiomeRegionMap);
				if (streamX >= chunkStartX)
				{
					int localX = (int)(streamX - chunkStartX);
					ctx.SurfaceY[localX] = state.Surface;
					ctx.SurfaceYInt[localX] = (int)Math.Round(state.Surface);
					ctx.RockLayerY[localX] = (int)Math.Round(state.Rock);
					FillColumn(ctx, localX, state.Surface, state.Rock);
				}
			}

			return;
		}

		if (chunkEndX <= 0)
		{
			state = CreateInitialState(LeftStreamSalt);
			for (long streamX = 0; streamX <= -chunkStartX - 1; streamX++)
			{
				long globalX = -streamX - 1;
				StepColumn(ref state, globalX, streamX, LeftStreamSalt, ctx.BiomeRegionMap);
				if (globalX < chunkEndX)
				{
					int localX = (int)(globalX - chunkStartX);
					ctx.SurfaceY[localX] = state.Surface;
					ctx.SurfaceYInt[localX] = (int)Math.Round(state.Surface);
					ctx.RockLayerY[localX] = (int)Math.Round(state.Rock);
					FillColumn(ctx, localX, state.Surface, state.Rock);
				}
			}

			return;
		}

		state = CreateInitialState(LeftStreamSalt);
		for (long streamX = 0; streamX <= -chunkStartX - 1; streamX++)
		{
			long globalX = -streamX - 1;
			StepColumn(ref state, globalX, streamX, LeftStreamSalt, ctx.BiomeRegionMap);
			int localX = (int)(globalX - chunkStartX);
			ctx.SurfaceY[localX] = state.Surface;
			ctx.SurfaceYInt[localX] = (int)Math.Round(state.Surface);
			ctx.RockLayerY[localX] = (int)Math.Round(state.Rock);
			FillColumn(ctx, localX, state.Surface, state.Rock);
		}

		state = CreateInitialState(RightStreamSalt);
		for (long streamX = 0; streamX < chunkEndX; streamX++)
		{
			long globalX = streamX;
			StepColumn(ref state, globalX, streamX, RightStreamSalt, ctx.BiomeRegionMap);
			int localX = (int)(streamX - chunkStartX);
			ctx.SurfaceY[localX] = state.Surface;
			ctx.SurfaceYInt[localX] = (int)Math.Round(state.Surface);
			ctx.RockLayerY[localX] = (int)Math.Round(state.Rock);
			FillColumn(ctx, localX, state.Surface, state.Rock);
		}
	}

	private SimulationState CreateInitialState(int streamSalt)
	{
		double surface = _maxTilesY * 0.3;
		surface *= HashRange(streamSalt, 900, 90, 110) * 0.005;

		double rock = surface + _maxTilesY * 0.2;
		rock *= HashRange(streamSalt, 901, 90, 110) * 0.01;
		if (WorldGen.remixWorldGen)
		{
			rock = _maxTilesY * (_maxTilesY > 2500 ? 0.6 : 0.5);
			rock *= HashRange(streamSalt, 902, 95, 106) * 0.01;
		}

		return new SimulationState
		{
			FeatureType = TerrainFeatureType.Plateau,
			SegmentRemaining = 0,
			Surface = surface,
			Rock = rock
		};
	}

	private void StepColumn(ref SimulationState state, long globalX, long streamX, int streamSalt, BiomeRegionMap biomeMap)
	{
		UpdateTerrainFeature(ref state, streamX, streamSalt);
		state.Surface += GenerateWorldSurfaceOffset(state.FeatureType, streamX, streamSalt);
		ClampSurface(ref state, globalX, biomeMap);
		AdvanceRockLayer(ref state, streamX, streamSalt);
		state.SegmentRemaining--;
	}

	private void UpdateTerrainFeature(ref SimulationState state, long streamX, int streamSalt)
	{
		if (state.SegmentRemaining <= 0)
		{
			state.FeatureType = (TerrainFeatureType)Next(streamX, streamSalt, 100, 0, 5);
			state.SegmentRemaining = Next(streamX, streamSalt, 101, 5, 40);
			if (state.FeatureType == TerrainFeatureType.Plateau)
			{
				state.SegmentRemaining *= (int)(Next(streamX, streamSalt, 102, 5, 30) * 0.2);
			}

			if (state.SegmentRemaining < 1)
			{
				state.SegmentRemaining = 1;
			}
		}
	}

	private double GenerateWorldSurfaceOffset(TerrainFeatureType featureType, long streamX, int streamSalt)
	{
		bool specialWorld = WorldGen.drunkWorldGen || WorldGen.getGoodWorldGen || WorldGen.remixWorldGen;
		if (specialWorld && Next(streamX, streamSalt, 250, 0, 2) == 0)
		{
			return featureType switch
			{
				TerrainFeatureType.Plateau => SumPlateauOffset(streamX, streamSalt, 200, 6),
				TerrainFeatureType.Hill => -CountWhileZero(streamX, streamSalt, 210, 3) + CountWhileZero(streamX, streamSalt, 220, 10),
				TerrainFeatureType.Dale => CountWhileZero(streamX, streamSalt, 230, 3) - CountWhileZero(streamX, streamSalt, 240, 10),
				TerrainFeatureType.Mountain => -CountWhileNotZero(streamX, streamSalt, 250, 3) + CountWhileZero(streamX, streamSalt, 260, 6),
				TerrainFeatureType.Valley => CountWhileNotZero(streamX, streamSalt, 270, 3) - CountWhileZero(streamX, streamSalt, 280, 5),
				_ => 0.0
			};
		}

		return featureType switch
		{
			TerrainFeatureType.Plateau => SumPlateauOffset(streamX, streamSalt, 300, 7),
			TerrainFeatureType.Hill => -CountWhileZero(streamX, streamSalt, 310, 4) + CountWhileZero(streamX, streamSalt, 320, 10),
			TerrainFeatureType.Dale => CountWhileZero(streamX, streamSalt, 330, 4) - CountWhileZero(streamX, streamSalt, 340, 10),
			TerrainFeatureType.Mountain => -CountWhileZero(streamX, streamSalt, 350, 2) + CountWhileZero(streamX, streamSalt, 360, 6),
			TerrainFeatureType.Valley => CountWhileZero(streamX, streamSalt, 370, 2) - CountWhileZero(streamX, streamSalt, 380, 5),
			_ => 0.0
		};
	}

	private void ClampSurface(ref SimulationState state, long globalX, BiomeRegionMap biomeMap)
	{
		double minY = _maxTilesY * SurfaceMin;
		double maxY = _maxTilesY * SurfaceMax;
		double beachMax = _maxTilesY * BeachClampMax;

		if (WorldGen.drunkWorldGen)
		{
			minY = _maxTilesY * 0.15;
			maxY = _maxTilesY * 0.28;
		}

		BiomeType biome = biomeMap.GetBiome(globalX);
		if (biome == BiomeType.Beach || biome == BiomeType.Ocean)
		{
			state.Surface = Math.Clamp(state.Surface, _maxTilesY * SurfaceMin, beachMax);
			return;
		}

		if (state.Surface < minY)
		{
			state.Surface = minY;
			state.SegmentRemaining = 0;
			return;
		}

		if (state.Surface > maxY)
		{
			state.Surface = maxY;
			state.SegmentRemaining = 0;
		}
	}

	private void AdvanceRockLayer(ref SimulationState state, long streamX, int streamSalt)
	{
		int iterations = CountWhileZero(streamX, streamSalt, 500, 3);
		for (int i = 0; i < iterations; i++)
		{
			state.Rock += Next(streamX, streamSalt, 510, i, -2, 3);
		}

		if (WorldGen.remixWorldGen)
		{
			double remixMax = _maxTilesY * (_maxTilesY > 2500 ? 0.7 : 0.6);
			if (state.Rock > remixMax)
			{
				state.Rock -= 1.0;
			}
			return;
		}

		if (state.Rock < state.Surface + _maxTilesY * 0.06)
		{
			state.Rock += 1.0;
		}

		if (state.Rock > state.Surface + _maxTilesY * 0.35)
		{
			state.Rock -= 1.0;
		}
	}

	private double SumPlateauOffset(long streamX, int streamSalt, int salt, int chance)
	{
		double offset = 0.0;
		for (int i = 0; i < MaxRandomIterations; i++)
		{
			if (Next(streamX, streamSalt, salt, i, chance) != 0)
			{
				break;
			}

			offset += Next(streamX, streamSalt, salt + 1, i, -1, 2);
		}

		return offset;
	}

	private int CountWhileZero(long streamX, int streamSalt, int salt, int chance)
	{
		int count = 0;
		for (int i = 0; i < MaxRandomIterations; i++)
		{
			if (Next(streamX, streamSalt, salt, i, chance) != 0)
			{
				break;
			}

			count++;
		}

		return count;
	}

	private int CountWhileNotZero(long streamX, int streamSalt, int salt, int chance)
	{
		int count = 0;
		for (int i = 0; i < MaxRandomIterations; i++)
		{
			if (Next(streamX, streamSalt, salt, i, chance) == 0)
			{
				break;
			}

			count++;
		}

		return count;
	}

	private int Next(long streamX, int streamSalt, int salt, int max)
	{
		return Next(streamX, streamSalt, salt, 0, max);
	}

	private int Next(long streamX, int streamSalt, int salt, int callIndex, int max)
	{
		return Next(streamX, streamSalt, salt, callIndex, 0, max);
	}

	private int Next(long streamX, int streamSalt, int salt, int callIndex, int min, int max)
	{
		return HashRange(Mix(streamX, streamSalt, callIndex), salt, min, max);
	}

	private static void FillColumn(ChunkGenContext ctx, int x, double worldSurface, double rockLayer)
	{
		for (int y = 0; y < ctx.Geometry.Height; y++)
		{
			int globalY = ctx.GlobalY(y);
			if (globalY < (int)worldSurface)
				continue;

			bool isStone = globalY >= (int)rockLayer;
			bool isSurface = globalY == (int)worldSurface;

			TileSnapshot tile = new()
			{
				HasTile = true,
				TileType = isSurface ? TileID.Grass : isStone ? TileID.Stone : TileID.Dirt,
				FrameX = -1,
				FrameY = -1
			};

			if (globalY > (int)worldSurface)
				tile.WallType = isStone ? WallID.CaveUnsafe : WallID.DirtUnsafe;

			ctx.Chunk.SetTileWithoutDirty(x, y, tile);
		}
	}

	private int Hash(long value, int salt)
	{
		unchecked
		{
			long v = value;
			v ^= (long)salt * 1103515245L;
			v ^= _seed * 2147483647L;
			v = (v ^ (v >> 30)) * -4658895280553007687L;
			v = (v ^ (v >> 27)) * -7723592293110705685L;
			v ^= v >> 31;
			return (int)(v & int.MaxValue);
		}
	}

	private int HashRange(long value, int salt, int min, int max)
	{
		return max <= min ? min : min + Hash(value, salt) % (max - min);
	}

	private static long Mix(long streamX, int streamSalt, int callIndex)
	{
		unchecked
		{
			return streamX * 6364136223846793005L + streamSalt * 1442695040888963407L + callIndex * 22695477L;
		}
	}
}
