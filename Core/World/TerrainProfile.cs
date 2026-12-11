using System;
using System.Collections.Generic;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Shared;

namespace TerrariaInfiniteWorld.Core.World;

/// <summary>按世界生成版本查询全局列的地表和岩层。旧世界沿用原始逐列随机流。</summary>
public sealed class TerrainProfile
{
	private readonly CoordinateNoise _surfaceNoise;
	private readonly CoordinateNoise _rockNoise;
	private readonly int _seed;
	internal TerrainRegionSettings? Regions { get; init; }
	internal DungeonEntranceIndex? DungeonEntrances { get; init; }
	internal WorldDepthLevels? PublishedLevels { get; set; }
	private readonly Dictionary<long, RegionalTerrain> _regions = new();

	internal RegionalTerrain RegionAt(long globalX)
	{
		TerrainRegionSettings settings = Regions ?? throw new InvalidOperationException("Missing region settings.");
		long index = ChunkGeometry.FloorDiv(globalX, settings.Width);
		lock (_regions)
		{
			if (!_regions.TryGetValue(index, out RegionalTerrain? region))
			{
				if (_regions.Count >= 8) _regions.Clear();
				region = new RegionalTerrain(settings, index, this);
				_regions.Add(index, region);
			}
			return region;
		}
	}
	internal volatile OceanEdges? InitialOceanEdges;

	internal OceanEdges ReadInitialOceanEdges(ChunkGenContext ctx)
	{
		OceanEdges? edges = InitialOceanEdges ?? Regions!.InitialOceanEdges;
		if (edges == null)
		{
			// 旧存档或先请求远块时，从同一生产阶段取得基准岸线。常规建图已在生成海滩时保存它。
			RegionalTerrain origin = RegionAt(0L);
			ChunkCoord coord = new(0, 0);
			ChunkData chunk = new(coord, ctx.Geometry.Width, ctx.Geometry.Height) { GeneratorVersion = ctx.Chunk.GeneratorVersion };
			ChunkGenContext originContext = new(coord, ctx.Geometry, chunk, ctx.Seed, ctx.BiomeStream, ctx.MaxTilesY,
				ctx.WorldSurfaceBase, ctx.RockLayerBase, ctx.WaterLine, ctx.LavaLine, this, ctx.BiomeBlender, ctx.OriginRegistry);
			origin.ApplyBatch(originContext, ChunkGenerator.RegionalBeachesVersion);
			edges = origin.BeachEdges ?? throw new InvalidOperationException("Missing initial ocean profile.");
			InitialOceanEdges = edges;
		}
		return edges;
	}

	private readonly int _maxTilesY;
	private readonly BiomeStream _biomes;

	private const int CheckpointInterval = 200; // 每 200 列存一个 checkpoint

	// --- 正方向流 (globalX >= 0) ---
	private readonly Dictionary<long, GenerationPassShared.TerrainState> _rightCheckpoints = new();

	// --- 负方向流 (globalX < 0) ---
	private readonly Dictionary<long, GenerationPassShared.TerrainState> _leftCheckpoints = new();

	public TerrainProfile(int seed, int maxTilesY, BiomeStream biomes)
	{
		_seed = seed;
		_surfaceNoise = new CoordinateNoise(seed ^ 0x4865);
		_rockNoise = new CoordinateNoise(seed ^ 0x5281);
		_maxTilesY = maxTilesY;
		_biomes = biomes;
	}

	internal (double Surface, double Rock) SampleContinuousLayers(long globalX)
	{
		double broad = _surfaceNoise.Sample(globalX, 1024) - 0.5;
		double hills = _surfaceNoise.Sample(globalX, 256) - 0.5;
		double detail = _surfaceNoise.Sample(globalX, 64) - 0.5;
		double relief = broad * 0.065 + hills * 0.035 + detail * 0.010;
		double surface = _maxTilesY * (0.215 + relief * (Regions!.Drunk ? 1.4 : 1.0));
		double depth = _rockNoise.Sample(globalX, 512);
		double rock = Regions.Remix ? _maxTilesY * (0.55 + 0.1 * depth)
			: surface + _maxTilesY * (0.14 + 0.08 * depth);
		return (surface, rock);
	}

	public double GetSurfaceY(long globalX) => GetColumnState(globalX).Surface;

	public int GetSurfaceYInt(long globalX) => Regions != null ? (int)GetColumnState(globalX).Surface : (int)Math.Round(GetColumnState(globalX).Surface);

	public double GetRockLayerY(long globalX) => GetColumnState(globalX).Rock;

	public int GetRockLayerYInt(long globalX) => Regions != null ? (int)Math.Ceiling(GetColumnState(globalX).Rock) : (int)Math.Round(GetColumnState(globalX).Rock);

	/// <summary>获取 globalX 处的完整地形状态（surface + rock）。</summary>
	public GenerationPassShared.TerrainState GetColumnState(long globalX)
	{
		GenerationPassShared.TerrainState state;
		if (Regions?.ColumnMode == TerrainColumnMode.Continuous)
		{
			(double surface, double rock) = SampleContinuousLayers(globalX);
			state = new GenerationPassShared.TerrainState { Surface = surface, Rock = rock };
		}
		else if (Regions != null)
		{
			RegionalTerrain region = RegionAt(globalX);
			int column = ChunkGeometry.FloorMod(globalX, Regions.Width);
			state = new GenerationPassShared.TerrainState { Surface = region.Surface[column], Rock = region.Rock[column] };
		}
		else if (_biomes.DirectSampling)
		{
			BiomeStream.ParamsBlend blend = _biomes.GetTerrainParamsBlend(globalX, ParamBlendWidth);
			BiomeData left = BiomeRegistry.Get(blend.Left);
			BiomeData right = BiomeRegistry.Get(blend.Right);
			double relief = (_surfaceNoise.Sample(globalX, 256) - 0.5) * 0.060
				+ (_surfaceNoise.Sample(globalX, 64) - 0.5) * 0.018
				+ (_surfaceNoise.Sample(globalX, 16) - 0.5) * 0.005;
			double surface = _maxTilesY * (0.215 + relief * Lerp(left.TerrainAmplitude, right.TerrainAmplitude, blend.T))
				+ Lerp(left.BaseHeightOffset, right.BaseHeightOffset, blend.T);
			double rock = surface + _maxTilesY * (0.14 + 0.08 * _rockNoise.Sample(globalX, 192))
				+ Lerp(left.RockLayerDepthOffset, right.RockLayerDepthOffset, blend.T);
			state = new GenerationPassShared.TerrainState { Surface = surface, Rock = Math.Max(surface + 1d, rock) };
		}
		else
		{
			state = globalX >= 0 ? GetColumnStatePositive(globalX) : GetColumnStateNegative(globalX);
		}
		return state;
	}

	/// <summary>
	/// 批量填充 [startX, startX+count) 范围的地形高度。
	/// 正方向用顺序步进 O(count)，避免逐列查询的 O(count×CheckpointInterval) 重复步进。
	/// 旧版负半轴沿随机流方向推进，按列号回填。
	/// </summary>
	public void FillColumnStates(long startX, int count, double[] surface, int[] surfaceInt, int[] rock, bool useTileBoundaries = false)
	{
		GenerationPassShared.TerrainState state = default;
		int negativeCount = startX >= 0 ? 0 : startX <= -(long)count ? count : (int)-startX;
		for (int step = 0; step < count; step++)
		{
			int i = step < negativeCount ? negativeCount - 1 - step : step;
			long x = checked(startX + i);
			if (_biomes.DirectSampling || step == 0 || step == negativeCount)
			{
				state = GetColumnState(x);
			}
			else if (x < 0)
			{
				StepColumn(ref state, x + 1, GenerationPassShared.TerrainLeftStreamSalt);
			}
			else
			{
				StepColumn(ref state, x - 1, GenerationPassShared.TerrainRightStreamSalt);
			}
			surface[i] = state.Surface;
			surfaceInt[i] = useTileBoundaries ? (int)state.Surface : (int)Math.Round(state.Surface);
			rock[i] = useTileBoundaries ? (int)Math.Ceiling(state.Rock) : (int)Math.Round(state.Rock);
		}
	}

	private GenerationPassShared.TerrainState GetColumnStatePositive(long globalX)
	{
		// 找最近的 checkpoint
		long checkpointX = (globalX / CheckpointInterval) * CheckpointInterval;
		GenerationPassShared.TerrainState state = GetLegacyCheckpoint(checkpointX, false);

		// 从 checkpoint 逐步推进到 globalX
		for (long x = checkpointX; x < globalX; x++)
		{
			StepColumn(ref state, x, GenerationPassShared.TerrainRightStreamSalt);
		}

		return state;
	}

	private GenerationPassShared.TerrainState GetColumnStateNegative(long globalX)
	{
		// 负方向：globalX = -1, -2, -3, ...
		// streamX = 0 对应 globalX = -1
		// streamX = N 对应 globalX = -(N+1)
		long streamX = -(globalX + 1);

		// 找最近的 checkpoint（streamX 空间）
		long checkpointStreamX = (streamX / CheckpointInterval) * CheckpointInterval;
		GenerationPassShared.TerrainState state = GetLegacyCheckpoint(checkpointStreamX, true);

		// 从 checkpoint 逐步推进到 streamX
		for (long sx = checkpointStreamX; sx < streamX; sx++)
		{
			long gx = -(sx + 1);
			StepColumn(ref state, gx, GenerationPassShared.TerrainLeftStreamSalt);
		}

		return state;
	}

	private GenerationPassShared.TerrainState GetLegacyCheckpoint(long target, bool left)
	{
		Dictionary<long, GenerationPassShared.TerrainState> cache = left ? _leftCheckpoints : _rightCheckpoints;
		if (!cache.TryGetValue(target, out GenerationPassShared.TerrainState state))
		{
			int salt = left ? GenerationPassShared.TerrainLeftStreamSalt : GenerationPassShared.TerrainRightStreamSalt;
			if (cache.Count == 0)
				cache.Add(0, GenerationPassShared.CreateInitialTerrainState(_maxTilesY, salt, HashRange));
			long start = (cache.Count - 1L) * CheckpointInterval;
			state = cache[start];
			for (long i = start; i < target; i++)
			{
				StepColumn(ref state, left ? -i - 1 : i, salt);
				if ((i + 1) % CheckpointInterval == 0)
					cache.Add(i + 1, state);
			}
		}
		return state;
	}

	private const int ParamBlendWidth = 60;

	private void StepColumn(ref GenerationPassShared.TerrainState state, long globalX, int streamSalt)
	{
		long streamX;
		if (streamSalt == GenerationPassShared.TerrainRightStreamSalt)
			streamX = globalX;
		else
			streamX = -(globalX + 1);

		// 群系参数混合
		BiomeStream.ParamsBlend blend = _biomes.GetTerrainParamsBlend(globalX, ParamBlendWidth);
		BiomeData left = BiomeRegistry.Get(blend.Left);
		BiomeData right = BiomeRegistry.Get(blend.Right);
		double t = blend.T;

		double rockDepthOffset = Lerp(left.RockLayerDepthOffset, right.RockLayerDepthOffset, t);
		GenerationPassShared.StepTerrainColumn(ref state, globalX, streamX, streamSalt, _maxTilesY, _biomes.GetBiome, HashRange);
		state.Rock += rockDepthOffset;
	}

	private static double Lerp(double a, double b, double t) => a + (b - a) * t;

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
}