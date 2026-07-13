using System;
using System.Collections.Generic;
using Terraria;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Shared;

namespace TerrariaInfiniteWorld.Core.World;

/// <summary>
/// 地形轮廓服务。给定任意 globalX，确定性地返回 surface/rock 高度。
/// 提取自 GenerationPassShared + TerrainPass，将 O(n²) 的"从 x=0 遍历"优化为 O(chunkWidth)。
///
/// 设计：
///   - 两个方向各有独立的 TerrainState 流（正方向 RightStream、负方向 LeftStream）
///   - checkpoint 缓存：每 CheckpointInterval 列存一个 TerrainState
///   - 查询任意 globalX 时，从最近 checkpoint 逐步推进，最多推进 CheckpointInterval 步
///   - 逻辑完全复用 GenerationPassShared 的 StepTerrainColumn 算法
///
/// 参考 SRC/1.4.4.9/Terraria.GameContent.Biomes/TerrainPass.cs：
///   - 原版从 x=0 到 maxTilesX 一次性遍历
///   - surface = num3 累积偏移（FeatureType + SegmentRemaining）
///   - rock = num4 累积偏移 + 与 surface 的约束
///   - Beach/Ocean 区域 surface 被 clamp 到更低的范围
/// </summary>
public sealed class TerrainProfile
{
	private readonly int _seed;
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
		_maxTilesY = maxTilesY;
		_biomes = biomes;
	}

	public double GetSurfaceY(long globalX) => GetColumnState(globalX).Surface;

	public int GetSurfaceYInt(long globalX) => (int)Math.Round(GetColumnState(globalX).Surface);

	public double GetRockLayerY(long globalX) => GetColumnState(globalX).Rock;

	public int GetRockLayerYInt(long globalX) => (int)Math.Round(GetColumnState(globalX).Rock);

	/// <summary>获取 globalX 处的完整地形状态（surface + rock）。</summary>
	public GenerationPassShared.TerrainState GetColumnState(long globalX)
	{
		if (globalX >= 0)
			return GetColumnStatePositive(globalX);
		else
			return GetColumnStateNegative(globalX);
	}

	/// <summary>
	/// 批量填充 [startX, startX+count) 范围的地形高度。
	/// 正方向用顺序步进 O(count)，避免逐列查询的 O(count×CheckpointInterval) 重复步进。
	/// 负方向无法左到右顺序步进，回退到逐列查询。
	/// </summary>
	public void FillColumnStates(long startX, int count, double[] surface, int[] surfaceInt, int[] rock)
	{
		if (count <= 0)
			return;

		long endX = startX + count;

		if (startX >= 0)
		{
			// 全正方向：取 startX 状态一次，顺序步进
			GenerationPassShared.TerrainState state = GetColumnStatePositive(startX);
			surface[0] = state.Surface;
			surfaceInt[0] = (int)Math.Round(state.Surface);
			rock[0] = (int)Math.Round(state.Rock);
			for (int i = 1; i < count; i++)
			{
				StepColumn(ref state, startX + i - 1, GenerationPassShared.TerrainRightStreamSalt);
				surface[i] = state.Surface;
				surfaceInt[i] = (int)Math.Round(state.Surface);
				rock[i] = (int)Math.Round(state.Rock);
			}
		}
		else if (endX <= 0)
		{
			// 全负方向：无法左到右顺序步进，逐列查询
			for (int i = 0; i < count; i++)
			{
				GenerationPassShared.TerrainState s = GetColumnStateNegative(startX + i);
				surface[i] = s.Surface;
				surfaceInt[i] = (int)Math.Round(s.Surface);
				rock[i] = (int)Math.Round(s.Rock);
			}
		}
		else
		{
			// 跨 0：负部分逐列 + 正部分批量
			int negCount = (int)(0 - startX);
			for (int i = 0; i < negCount; i++)
			{
				GenerationPassShared.TerrainState s = GetColumnStateNegative(startX + i);
				surface[i] = s.Surface;
				surfaceInt[i] = (int)Math.Round(s.Surface);
				rock[i] = (int)Math.Round(s.Rock);
			}
			int posCount = count - negCount;
			GenerationPassShared.TerrainState posState = GetColumnStatePositive(0);
			for (int i = 0; i < posCount; i++)
			{
				if (i > 0)
					StepColumn(ref posState, i - 1, GenerationPassShared.TerrainRightStreamSalt);
				int idx = negCount + i;
				surface[idx] = posState.Surface;
				surfaceInt[idx] = (int)Math.Round(posState.Surface);
				rock[idx] = (int)Math.Round(posState.Rock);
			}
		}
	}

	private GenerationPassShared.TerrainState GetColumnStatePositive(long globalX)
	{
		// 找最近的 checkpoint
		long checkpointX = (globalX / CheckpointInterval) * CheckpointInterval;
		GenerationPassShared.TerrainState state = GetOrCreateRightCheckpoint(checkpointX);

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
		GenerationPassShared.TerrainState state = GetOrCreateLeftCheckpoint(checkpointStreamX);

		// 从 checkpoint 逐步推进到 streamX
		for (long sx = checkpointStreamX; sx < streamX; sx++)
		{
			long gx = -(sx + 1);
			StepColumn(ref state, gx, GenerationPassShared.TerrainLeftStreamSalt);
		}

		return state;
	}

	private GenerationPassShared.TerrainState GetOrCreateRightCheckpoint(long checkpointX)
	{
		if (_rightCheckpoints.TryGetValue(checkpointX, out var cached))
			return cached;

		// 需要从更早的 checkpoint 推进
		GenerationPassShared.TerrainState state;
		if (checkpointX == 0)
		{
			state = CreateInitialState(GenerationPassShared.TerrainRightStreamSalt);
		}
		else
		{
			long prevCheckpoint = checkpointX - CheckpointInterval;
			state = GetOrCreateRightCheckpoint(prevCheckpoint);
			// 从 prevCheckpoint 推进到 checkpointX
			for (long x = prevCheckpoint; x < checkpointX; x++)
			{
				StepColumn(ref state, x, GenerationPassShared.TerrainRightStreamSalt);
			}
		}

		_rightCheckpoints[checkpointX] = state;
		return state;
	}

	private GenerationPassShared.TerrainState GetOrCreateLeftCheckpoint(long checkpointStreamX)
	{
		if (_leftCheckpoints.TryGetValue(checkpointStreamX, out var cached))
			return cached;

		GenerationPassShared.TerrainState state;
		if (checkpointStreamX == 0)
		{
			state = CreateInitialState(GenerationPassShared.TerrainLeftStreamSalt);
		}
		else
		{
			long prevCheckpoint = checkpointStreamX - CheckpointInterval;
			state = GetOrCreateLeftCheckpoint(prevCheckpoint);
			for (long sx = prevCheckpoint; sx < checkpointStreamX; sx++)
			{
				long gx = -(sx + 1);
				StepColumn(ref state, gx, GenerationPassShared.TerrainLeftStreamSalt);
			}
		}

		_leftCheckpoints[checkpointStreamX] = state;
		return state;
	}

	private GenerationPassShared.TerrainState CreateInitialState(int streamSalt)
	{
		Func<long, int, int, int, int> hashRange = (value, salt, min, max) => HashRange(value, salt, min, max);
		return GenerationPassShared.CreateInitialTerrainState(_maxTilesY, streamSalt, hashRange);
	}

	private void StepColumn(ref GenerationPassShared.TerrainState state, long globalX, int streamSalt)
	{
		// 确定 streamX
		long streamX;
		if (streamSalt == GenerationPassShared.TerrainRightStreamSalt)
			streamX = globalX;
		else
			streamX = -(globalX + 1);

		Func<long, int, int, int, int> hashRange = (value, salt, min, max) => HashRange(value, salt, min, max);
		GenerationPassShared.StepTerrainColumn(ref state, globalX, streamX, streamSalt, _maxTilesY, _biomes.GetBiome, hashRange);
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
}