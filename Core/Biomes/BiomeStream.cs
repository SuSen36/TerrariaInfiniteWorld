using System;
using System.Collections.Generic;

namespace TerrariaInfiniteWorld.Core.Biomes;

/// <summary>
/// 群系流。给定任意 globalX，确定性地返回群系类型和段信息。
/// 替代 BiomeRegionMap 的 Markov 链方案。
///
/// 设计原则：
///   - 群系以段（Segment）为单位顺序排列，每段 = (群系类型, 宽度)
///   - 段序号 0 从 globalX=0 开始，正方向 +1,+2,...，负方向 -1,-2,...
///   - Ocean 两侧必须紧邻 Beach（自动强制）
///   - Corruption/Crimson 世界级互斥（构造时确定）
///   - Mushroom 不出现在地表流中（原版蘑菇群系是地下群系）
///   - Granite/Marble 不出现在地表流中（原版是地下嵌入群系）
///
/// 参考 SRC/1.4.4.9/Terraria/WorldGen.cs 中群系分布逻辑：
///   - Ocean 在世界边缘各约 380 格，两侧有 Beach
///   - Corruption/Crimson 在世界中间区域
///   - Jungle 在中间偏一侧
///   - Snow 在另一侧
///   - Granite/Marble 在地下随机分布
/// </summary>
public sealed class BiomeStream
{
	private readonly int _seed;
	private readonly bool _crimson;

	/// <summary>段缓存：segmentIndex → BiomeSegment</summary>
	private readonly Dictionary<long, BiomeSegment> _cache = new();

	/// <summary>
	/// 里程碑缓存：segmentIndex → startX。
	/// 每 CheckpointInterval 段记录一次，加速远距离查找。
	/// </summary>
	private readonly Dictionary<long, long> _checkpoints = new();

	private const int CheckpointInterval = 64;

	/// <summary>地表群系加权随机表。Evil 条目在运行时解析为 Corruption 或 Crimson。</summary>
	private static readonly (BiomeType type, int weight)[] SurfaceWeights = {
		(BiomeType.Forest, 40),
		(BiomeType.Snow, 15),
		(BiomeType.Jungle, 15),
		(BiomeType.Desert, 12),
		(BiomeType.Beach, 8),
		(BiomeType.Corruption, 6),
	};

	/// <summary>各类群系的默认宽度范围。</summary>
	private static readonly Dictionary<BiomeType, (int min, int max)> WidthRanges = new()
	{
		{ BiomeType.Forest, (400, 800) },
		{ BiomeType.Snow, (300, 700) },
		{ BiomeType.Jungle, (400, 800) },
		{ BiomeType.Desert, (300, 600) },
		{ BiomeType.Beach, (150, 250) },
		{ BiomeType.Ocean, (250, 400) },
		{ BiomeType.Corruption, (200, 400) },
		{ BiomeType.Crimson, (200, 400) },
	};

	public BiomeStream(int seed, bool crimson)
	{
		_seed = seed;
		_crimson = crimson;
	}

	/// <summary>获取全局 X 坐标的群系类型。</summary>
	public BiomeType GetBiome(long globalX) => FindSegment(globalX).Type;

	/// <summary>获取全局 X 坐标所属的群系段。</summary>
	public BiomeSegment GetSegment(long globalX) => FindSegment(globalX);

	/// <summary>
	/// 获取全局 X 坐标处的地下子群系类型。
	/// Granite/Marble 作为地下嵌入群系，不影响地表群系流。
	/// </summary>
	public BiomeType GetUndergroundSubBiome(long globalX, int depthFromSurface)
	{
		if (depthFromSurface < 30)
			return BiomeType.Forest;

		int hash = Hash(globalX, 700);
		int roll = hash % 100;
		if (roll < 5)
			return BiomeType.Granite;
		if (roll < 10)
			return BiomeType.Marble;
		return BiomeType.Forest;
	}

	private BiomeSegment FindSegment(long globalX)
	{
		if (globalX >= 0)
			return FindSegmentPositive(globalX);
		else
			return FindSegmentNegative(globalX);
	}

	private BiomeSegment FindSegmentPositive(long globalX)
	{
		// 从最近的里程碑开始搜索
		long bestStartX = 0;
		long bestMilestone = 0;

		foreach (var kvp in _checkpoints)
		{
			if (kvp.Key >= 0 && kvp.Value <= globalX && kvp.Value > bestStartX)
			{
				bestStartX = kvp.Value;
				bestMilestone = kvp.Key;
			}
		}

		long segIdx = bestMilestone;
		long currentX = bestStartX;

		while (true)
		{
			BiomeSegment seg = GetOrCreateSegment(segIdx);
			if (globalX < seg.StartX + seg.Width)
				return seg;
			currentX = seg.StartX + seg.Width;
			segIdx++;

			// 记录里程碑
			if (segIdx % CheckpointInterval == 0 && !_checkpoints.ContainsKey(segIdx))
				_checkpoints[segIdx] = currentX;
		}
	}

	private BiomeSegment FindSegmentNegative(long globalX)
	{
		// 负方向：从 segment -1 开始向左
		// 找最近的里程碑（startX 最接近 globalX 但 >= globalX 的）
		long bestStartX = 0; // segment 0 的 startX
		long bestMilestone = 0;

		foreach (var kvp in _checkpoints)
		{
			if (kvp.Key < 0 && kvp.Value <= globalX && kvp.Value > bestStartX)
			{
				bestStartX = kvp.Value;
				bestMilestone = kvp.Key;
			}
		}

		// 如果没有负方向里程碑，从 segment 0 开始向左搜索
		long segIdx = bestMilestone == 0 ? -1 : bestMilestone;

		while (true)
		{
			BiomeSegment seg = GetOrCreateSegment(segIdx);
			if (globalX >= seg.StartX)
				return seg;
			segIdx--;

			// 记录里程碑
			if (segIdx < 0 && (-segIdx) % CheckpointInterval == 0 && !_checkpoints.ContainsKey(segIdx))
				_checkpoints[segIdx] = seg.StartX;
		}
	}

	private BiomeSegment GetOrCreateSegment(long segmentIndex)
	{
		if (_cache.TryGetValue(segmentIndex, out var cached))
			return cached;

		if (segmentIndex >= 0)
			return CreatePositiveSegment(segmentIndex);
		else
			return CreateNegativeSegment(segmentIndex);
	}

	private BiomeSegment CreatePositiveSegment(long segmentIndex)
	{
		long startX;
		BiomeType prevType;

		if (segmentIndex == 0)
		{
			startX = 0;
			prevType = BiomeType.Forest;
		}
		else
		{
			BiomeSegment prev = GetOrCreateSegment(segmentIndex - 1);
			startX = prev.StartX + prev.Width;
			prevType = prev.Type;
		}

		BiomeType type = DetermineBiomeType(prevType, segmentIndex);
		int width = GetBiomeWidth(type, segmentIndex);

		var seg = new BiomeSegment(startX, width, type, segmentIndex);
		_cache[segmentIndex] = seg;
		return seg;
	}

	private BiomeSegment CreateNegativeSegment(long segmentIndex)
	{
		// 负方向：segment -1 紧邻 segment 0 的左侧
		BiomeSegment next = GetOrCreateSegment(segmentIndex + 1);
		BiomeType nextType = next.Type;

		// 前一段（更接近 0 的一侧）的类型作为"后驱"
		BiomeType afterType = segmentIndex + 1 == 0 ? BiomeType.Forest : nextType;

		BiomeType type = DetermineBiomeTypeForNegative(afterType, segmentIndex);
		int width = GetBiomeWidth(type, segmentIndex);

		long startX = next.StartX - width;
		var seg = new BiomeSegment(startX, width, type, segmentIndex);
		_cache[segmentIndex] = seg;
		return seg;
	}

	/// <summary>正方向：根据前一群系类型 + 加权随机确定当前群系类型。</summary>
	private BiomeType DetermineBiomeType(BiomeType prevType, long segmentIndex)
	{
		// Ocean 后面强制 Beach（回到岸上）
		if (prevType == BiomeType.Ocean)
			return BiomeType.Beach;

		// Beach 后面：如果 Beach 前面是 Ocean，说明这是"回归 Beach"（Ocean→Beach→Land），
		// 接下来正常滚动；否则是"前置 Beach"（Land→Beach→Ocean），接下来强制 Ocean
		if (prevType == BiomeType.Beach)
		{
			if (segmentIndex >= 2)
			{
				BiomeSegment prevPrev = GetOrCreateSegment(segmentIndex - 2);
				if (prevPrev.Type == BiomeType.Ocean)
					return RollBiomeType(segmentIndex);
			}
			return BiomeType.Ocean;
		}

		return RollBiomeType(segmentIndex);
	}

	/// <summary>负方向：根据后一群系类型 + 加权随机确定当前群系类型。</summary>
	private BiomeType DetermineBiomeTypeForNegative(BiomeType afterType, long segmentIndex)
	{
		// 如果右边是 Ocean，此段必须是 Beach
		if (afterType == BiomeType.Ocean)
			return BiomeType.Beach;

		// 如果右边是 Beach：检查 Beach 右边（segmentIndex+2）的类型
		// 如果是 Ocean，说明 Beach 是"前置 Beach"（Land→Beach→Ocean），此段正常滚动
		// 如果不是 Ocean，说明 Beach 是"回归 Beach"（Ocean→Beach→Land），此段必须是 Ocean
		if (afterType == BiomeType.Beach)
		{
			BiomeSegment afterAfter = GetOrCreateSegment(segmentIndex + 2);
			if (afterAfter.Type == BiomeType.Ocean)
				return RollBiomeType(segmentIndex);
			return BiomeType.Ocean;
		}

		return RollBiomeType(segmentIndex);
	}

	/// <summary>加权随机选择群系类型（不含邻接规则）。</summary>
	private BiomeType RollBiomeType(long segmentIndex)
	{
		int totalWeight = 0;
		foreach (var (_, w) in SurfaceWeights)
			totalWeight += w;

		int roll = Hash(segmentIndex, 600) % totalWeight;
		int cumulative = 0;
		foreach (var (type, weight) in SurfaceWeights)
		{
			cumulative += weight;
			if (roll < cumulative)
			{
				// Corruption → 根据 _crimson 解析
				if (type == BiomeType.Corruption)
					return _crimson ? BiomeType.Crimson : BiomeType.Corruption;
				return type;
			}
		}

		return BiomeType.Forest;
	}

	private int GetBiomeWidth(BiomeType type, long segmentIndex)
	{
		var (min, max) = WidthRanges.GetValueOrDefault(type, (200, 600));
		return HashRange(segmentIndex, 601, min, max);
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

public struct BiomeSegment
{
	public long StartX;
	public int Width;
	public BiomeType Type;
	public long SegmentIndex;

	public BiomeSegment(long startX, int width, BiomeType type, long segmentIndex)
	{
		StartX = startX;
		Width = width;
		Type = type;
		SegmentIndex = segmentIndex;
	}
}