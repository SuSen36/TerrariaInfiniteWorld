using System;
using System.Collections.Generic;

namespace TerrariaInfiniteWorld.Core.Biomes;

/// <summary>
/// 群系区域映射。使用确定性 Markov 链决定群系类型和宽度。
/// 替代当前独立哈希的 GetBiomeRegionType。
///
/// 群系分类：
///   - 地表群系：Forest, Snow, Jungle, Desert, Beach, Ocean, Corruption, Crimson, Mushroom, Dungeon
///   - 地下群系：Granite, Marble（作为子群系嵌入地表群系下方）
///   - 地狱群系：Underworld（固定在地图底部）
///
/// 参考 SRC/1.4.4.9/Terraria/WorldGen.cs 中群系分布逻辑：
///   - Ocean 在世界最左/最右各约 380 格
///   - Dungeon 在 Ocean 旁边
///   - Corruption/Crimson 在世界中间区域
///   - Jungle 在世界中间偏一侧
///   - Snow 在另一侧
///   - Granite/Marble 在地下随机分布
/// </summary>
public class BiomeRegionMap
{
	private readonly int _seed;
	private readonly Dictionary<long, BiomeRegion> _cache = new();

	// Markov 转移矩阵：[from, to] → 权重
	// 约束：Corruption↔Crimson 互斥(0)，Forest 主导，Beach 低自环
	// 新增：Ocean/Dungeon/Mushroom/Underworld 不在 Markov 链中（由特殊逻辑处理）
	private static readonly int[,] TransitionWeights = {
		//  Forest  Snow  Jungle  Desert  Beach  Corruption  Crimson  Mushroom
		{    10,    15,    15,     15,      5,      8,          8,       3  }, // Forest
		{    15,     5,     8,     10,      3,      5,          5,       2  }, // Snow
		{    15,     8,     5,     10,      3,      5,          5,       3  }, // Jungle
		{    15,    10,    10,      5,      5,      5,          5,       2  }, // Desert
		{    10,     5,     5,      5,      2,     10,         10,       2  }, // Beach
		{    10,     5,     5,      5,     10,      3,          0,       2  }, // Corruption
		{    10,     5,     5,      5,     10,      0,          3,       2  }, // Crimson
		{    10,     5,     8,      5,      3,      3,          3,       2  }, // Mushroom
	};

	/// <summary>地表群系顺序（Markov 链中使用）。</summary>
	private static readonly BiomeType[] SurfaceBiomeOrder = {
		BiomeType.Forest, BiomeType.Snow, BiomeType.Jungle, BiomeType.Desert,
		BiomeType.Beach, BiomeType.Corruption, BiomeType.Crimson,
		BiomeType.Mushroom
	};

	public BiomeRegionMap(int seed)
	{
		_seed = seed;
	}

	/// <summary>获取全局 X 坐标所属的群系区域。</summary>
	public BiomeRegion GetRegion(long globalX)
	{
		long regionIndex = GetRegionIndex(globalX);
		return GetOrCreateRegion(regionIndex);
	}

	/// <summary>获取全局 X 坐标的群系类型。</summary>
	public BiomeType GetBiome(long globalX) => GetRegion(globalX).Type;

	/// <summary>
	/// 获取全局 X 坐标处的地下子群系类型。
	/// Granite/Marble 作为地下嵌入群系，不影响地表 Markov 链。
	/// 参考 TerraCraft subBiomes 和原版 WorldGen 中的 Granite/Marble 生成逻辑。
	/// </summary>
	public BiomeType GetUndergroundSubBiome(long globalX, int depthFromSurface)
	{
		// 地下子群系只在岩石层出现
		if (depthFromSurface < 30)
			return BiomeType.Forest; // 默认返回 Forest（无特殊地下群系）

		int hash = Hash(globalX, 700);
		// 约 5% 概率为 Granite，5% 为 Marble
		int roll = hash % 100;
		if (roll < 5)
			return BiomeType.Granite;
		if (roll < 10)
			return BiomeType.Marble;
		return BiomeType.Forest;
	}

	/// <summary>获取群系过渡信息。</summary>
	public BiomeTransitionInfo GetTransition(long globalX, int chunkWidth)
	{
		long regionIndex = GetRegionIndex(globalX);
		BiomeRegion region = GetOrCreateRegion(regionIndex);

		var info = new BiomeTransitionInfo
		{
			CurrentBiome = region.Type,
			CurrentRegionIndex = regionIndex,
		};

		int posInRegion = (int)(globalX - region.StartX);
		int regionLength = region.Length;

		// 检查左侧相邻群系
		if (posInRegion < chunkWidth / 2 && regionIndex > long.MinValue)
		{
			BiomeRegion leftRegion = GetOrCreateRegion(regionIndex - 1);
			if (leftRegion.Type != region.Type)
			{
				info.HasLeftTransition = true;
				info.LeftBiome = leftRegion.Type;
				info.LeftDistance = posInRegion;
			}
		}

		// 检查右侧相邻群系
		if (posInRegion > regionLength - chunkWidth / 2)
		{
			BiomeRegion rightRegion = GetOrCreateRegion(regionIndex + 1);
			if (rightRegion.Type != region.Type)
			{
				info.HasRightTransition = true;
				info.RightBiome = rightRegion.Type;
				info.RightDistance = regionLength - posInRegion;
			}
		}

		return info;
	}

	private long GetRegionIndex(long globalX)
	{
		if (globalX >= 0)
		{
			long bestRegion = -1;
			long bestStart = 0;
			foreach (var kvp in _cache)
			{
				if (kvp.Key >= 0 && kvp.Value.StartX <= globalX && kvp.Value.StartX > bestStart)
				{
					bestStart = kvp.Value.StartX;
					bestRegion = kvp.Key;
				}
			}

			long x = bestStart;
			long regionIdx = bestRegion >= 0 ? bestRegion + 1 : 0;

			while (x <= globalX)
			{
				BiomeRegion region = GetOrCreateRegion(regionIdx);
				if (globalX < region.StartX + region.Length)
					return regionIdx;
				x = region.StartX + region.Length;
				regionIdx++;
			}
			return regionIdx;
		}
		else
		{
			foreach (var kvp in _cache)
			{
				if (kvp.Key < 0)
				{
					long regionEnd = kvp.Value.StartX + kvp.Value.Length;
					if (kvp.Value.StartX <= globalX && regionEnd > globalX)
						return kvp.Key;
				}
			}

			long currentEnd = 0;
			long negIdx = -1;
			while (currentEnd > globalX)
			{
				BiomeRegion region = GetOrCreateRegion(negIdx);
				if (globalX >= region.StartX)
					return negIdx;
				currentEnd = region.StartX;
				negIdx--;
			}
			return negIdx;
		}
	}

	private BiomeRegion GetOrCreateRegion(long regionIndex)
	{
		if (_cache.TryGetValue(regionIndex, out var cached))
			return cached;

		// 从最近的缓存前驱开始迭代构建，避免递归
		long startIdx = 0;
		long startX = 0;
		BiomeType prevType = BiomeType.Forest;

		if (regionIndex >= 0)
		{
			for (long i = regionIndex - 1; i >= 0; i--)
			{
				if (_cache.TryGetValue(i, out var prevRegion))
				{
					startIdx = i + 1;
					startX = prevRegion.StartX + prevRegion.Length;
					prevType = prevRegion.Type;
					break;
				}
			}
		}
		else
		{
			for (long i = regionIndex + 1; i <= 0; i++)
			{
				if (_cache.TryGetValue(i, out var nextRegion))
				{
					startIdx = i - 1;
					startX = nextRegion.StartX; // 将在循环中减去 length
					prevType = BiomeType.Forest; // 负方向前驱未知，回退 Forest
					break;
				}
			}
		}

		// 从 startIdx 迭代到 regionIndex，逐步缓存
		if (regionIndex >= 0)
		{
			for (long i = startIdx; i <= regionIndex; i++)
			{
				if (_cache.TryGetValue(i, out var existing))
				{
					startX = existing.StartX + existing.Length;
					prevType = existing.Type;
					continue;
				}
				BiomeType type = (i == 0) ? BiomeType.Forest : DetermineBiomeTypeFromPrev(prevType, i);
				int length = HashRange(i, 601, 200, 600);
				var region = new BiomeRegion(startX, length, type, i);
				_cache[i] = region;
				startX += length;
				prevType = type;
			}
		}
		else
		{
			long currentEnd = startX;
			for (long i = startIdx; i >= regionIndex; i--)
			{
				if (_cache.TryGetValue(i, out var existing))
				{
					currentEnd = existing.StartX;
					prevType = existing.Type;
					continue;
				}
				BiomeType type = DetermineBiomeTypeFromPrev(prevType, i);
				int length = HashRange(i, 601, 200, 600);
				long segStart = currentEnd - length;
				var region = new BiomeRegion(segStart, length, type, i);
				_cache[i] = region;
				currentEnd = segStart;
				prevType = type;
			}
		}

		return _cache[regionIndex];
	}

	/// <summary>根据前一群系类型 + Markov 链确定当前群系类型（无递归）。</summary>
	private BiomeType DetermineBiomeTypeFromPrev(BiomeType prevType, long regionIndex)
	{
		int prevIdx = Array.IndexOf(SurfaceBiomeOrder, prevType);
		if (prevIdx < 0) prevIdx = 0;

		int totalWeight = 0;
		for (int i = 0; i < SurfaceBiomeOrder.Length; i++)
			totalWeight += TransitionWeights[prevIdx, i];

		int roll = Hash(regionIndex, 600) % totalWeight;
		int cumulative = 0;
		for (int i = 0; i < SurfaceBiomeOrder.Length; i++)
		{
			cumulative += TransitionWeights[prevIdx, i];
			if (roll < cumulative)
				return SurfaceBiomeOrder[i];
		}
		return BiomeType.Forest;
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
		if (max <= min) return min;
		return min + Hash(value, salt) % (max - min);
	}
}

public struct BiomeRegion
{
	public long StartX;
	public int Length;
	public BiomeType Type;
	public long RegionIndex;

	public BiomeRegion(long startX, int length, BiomeType type, long regionIndex)
	{
		StartX = startX;
		Length = length;
		Type = type;
		RegionIndex = regionIndex;
	}
}

/// <summary>
/// 群系过渡信息。参考 TerraCraft TransitionProxies。
/// </summary>
public struct BiomeTransitionInfo
{
	public BiomeType CurrentBiome;
	public long CurrentRegionIndex;

	public bool HasLeftTransition;
	public BiomeType LeftBiome;
	public int LeftDistance;

	public bool HasRightTransition;
	public BiomeType RightBiome;
	public int RightDistance;
}