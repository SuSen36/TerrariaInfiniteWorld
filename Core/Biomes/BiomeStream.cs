using System;
using System.Collections.Generic;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Biomes;

/// <summary>
/// 群系流。给定任意 globalX，确定性地返回群系类型和段信息。
/// 群系查询的唯一权威实现，按段顺序确定性产出群系与段信息。
///
/// 设计原则：
///   - 群系以段（Segment）为单位顺序排列，每段 = (群系类型, 宽度)
///   - 段序号 0 从 globalX=0 开始，正方向 +1,+2,...，负方向 -1,-2,...
///   - Ocean 两侧必须紧邻 Beach（自动强制）
///   - Corruption/Crimson 世界级互斥（构造时确定）
///   - Mushroom 不出现在地表流中（原版蘑菇群系是地下群系）
///   - Granite/Marble 不出现在地表流中（原版是地下嵌入群系）
///
/// 参考原版 WorldGen.cs 中群系分布逻辑：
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
	private readonly ClimateNoise _climate;

	// v6 群系宽度取决于段类型，旧存档须保留从原点累积的真实边界。
	private readonly List<BiomeSegment> _legacyRight = new();
	private readonly List<BiomeSegment> _legacyLeft = new();

	/// <summary>
	/// 候选地表群系列表。气候参数最近点查询会从这些 biome 中选择。
	/// Evil 条目在运行时解析为 Corruption 或 Crimson。
	/// </summary>
	private static readonly BiomeType[] SurfaceBiomeCandidates = {
		BiomeType.Forest,
		BiomeType.Snow,
		BiomeType.Jungle,
		BiomeType.Desert,
		BiomeType.Corruption,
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

	/// <summary>大陆性阈值：低于此值 → Ocean/Beach 区域。</summary>
	private const double OceanContinentalnessThreshold = 0.15;

	/// <summary>大陆性阈值：低于此值 → Beach 过渡带。</summary>
	private const double BeachContinentalnessThreshold = 0.25;

	internal bool DirectSampling { get; }
	internal TerrainProfile? SnowTerrain { get; set; }

	private const int RegionWidth = 512;
	private const int ShoreWidth = 128;

	public BiomeStream(int seed, bool crimson, bool directSampling = true)
	{
		_seed = seed;
		_crimson = crimson;
		DirectSampling = directSampling;
		_climate = new ClimateNoise(seed, directSampling);
	}

	/// <summary>获取全局 X 坐标的群系类型。</summary>
	public BiomeType GetBiome(long globalX) => FindSegment(globalX).Type;

	/// <summary>获取指定 X 处的气候参数。</summary>
	public (double temp, double humid, double cont) GetClimate(long globalX) => _climate.GetAll(globalX);

	/// <summary>获取全局 X 坐标所属的群系段。</summary>
	public BiomeSegment GetSegment(long globalX) => FindSegment(globalX);

	/// <summary>
	/// 地形参数混合信息：左右 biome 和混合系数。
	/// t = 0 表示完全在左侧 biome，t = 1 表示完全在右侧 biome。
	/// 在过渡带内 t 从 0 线性过渡到 1。
	/// </summary>
	public readonly struct ParamsBlend
	{
		public readonly BiomeType Left;
		public readonly BiomeType Right;
		public readonly double T;

		public ParamsBlend(BiomeType left, BiomeType right, double t)
		{
			Left = left;
			Right = right;
			T = t;
		}
	}

	/// <summary>
	/// 获取指定 X 处的地形参数混合信息。
	/// 靠近左边界时向左 biome 偏，靠近右边界时向右 biome 偏，段中间返回当前 biome。
	/// blendWidth 是过渡带的半宽（单侧宽度）。
	///
	/// 对应 Minecraft biome 参数平滑过渡的思想，2D 版本。
	/// </summary>
	public ParamsBlend GetTerrainParamsBlend(long globalX, int blendWidth)
	{
		BiomeSegment current = FindSegment(globalX);
		long distToLeft = globalX - current.StartX;
		long distToRight = current.StartX + current.Width - globalX - 1;

		if (distToLeft >= blendWidth && distToRight >= blendWidth)
		{
			// 段内部，完全使用当前 biome 参数
			return new ParamsBlend(current.Type, current.Type, 0.0);
		}

		if (distToLeft < blendWidth)
		{
			// 靠近左边界，向左邻居混合
			BiomeSegment leftNeighbor = FindSegment(current.StartX - 1);
			double posInBlend = globalX - (leftNeighbor.StartX + leftNeighbor.Width - blendWidth);
			double t = Math.Clamp(posInBlend / (2 * blendWidth), 0.0, 1.0);
			return new ParamsBlend(leftNeighbor.Type, current.Type, t);
		}
		else
		{
			// 靠近右边界，向右邻居混合
			BiomeSegment rightNeighbor = FindSegment(current.StartX + current.Width);
			double posInBlend = globalX - (current.StartX + current.Width - blendWidth);
			double t = Math.Clamp(posInBlend / (2 * blendWidth), 0.0, 1.0);
			return new ParamsBlend(current.Type, rightNeighbor.Type, t);
		}
	}

	/// <summary>
	/// 带二维边界扰动的群系查询。
	/// 对应 Minecraft BiomeManager 的四角落最近点扰动思想的二维版本。
	/// 边界不再是直线，而是基于种子确定性扰动的不规则曲线。
	///
	/// 算法：
	///   1. 找到 globalX 所在的 biome 段及其左右邻居
	///   2. 基于 (globalX, depthLayer) 所在的扰动网格单元，计算四个角点的偏移位置
	///   3. 选择距离最近的角点，并返回该角点所属的 biome
	///
	/// 所有查询必须通过此入口以保证一致性。
	/// </summary>
	public BiomeType GetBiomeAt(long globalX, int depthFromSurface)
	{
		BiomeType biome = GetBackgroundBiomeAt(globalX, depthFromSurface);
		if (SnowTerrain != null)
		{
			RegionalTerrain region = SnowTerrain.RegionAt(globalX);
			int column = ChunkGeometry.FloorMod(globalX, region.Settings.Width);
			long y = (long)(int)region.Surface[column] + depthFromSurface;
			if (y >= 0 && y <= region.Snow.Bottom && region.Snow.Contains(column, (int)y)) biome = BiomeType.Snow;
		}
		return biome;
	}

	internal BiomeType GetBackgroundBiomeAt(long globalX, int depthFromSurface)
	{
		int depthLayer = GetDepthLayer(depthFromSurface);
		BiomeSegment current = FindClimateSegment(globalX);

		// 远离边界时直接返回当前段 biome
		long distToLeft = globalX - current.StartX;
		long distToRight = current.StartX + current.Width - globalX - 1;
		long fuzzRadius = FuzzRadiusByLayer(depthLayer);

		if (distToLeft >= fuzzRadius && distToRight >= fuzzRadius)
		{
			// 段内部：仍然加轻微扰动，避免完全笔直的内部过渡
			return current.Type;
		}

		// 边界附近：四角落最近点扰动
		return GetBiomeNearBoundary(globalX, depthLayer, current, fuzzRadius);
	}

	/// <summary>
	/// 将深度映射为层索引。每层有独立的扰动偏移，使边界呈二维不规则形状。
	/// 0 = 地表层，1~3 = 地下各层，4 = 地狱层。
	/// </summary>
	private static int GetDepthLayer(int depthFromSurface)
	{
		if (depthFromSurface < 0) return 0;
		if (depthFromSurface < 40) return 0;
		if (depthFromSurface < 120) return 1;
		if (depthFromSurface < 250) return 2;
		if (depthFromSurface < 500) return 3;
		return 4;
	}

	/// <summary>每层的扰动半径（边界过渡带宽度）。</summary>
	private static int FuzzRadiusByLayer(int depthLayer)
	{
		return depthLayer switch
		{
			0 => 20,
			1 => 30,
			2 => 40,
			3 => 50,
			_ => 60
		};
	}

	/// <summary>
	/// 边界附近的四角落最近点扰动查询。
	/// 对应 Minecraft BiomeManager 的 Quart 最近点思想，二维版本。
	/// 以边界为中心，左右各 fuzzRadius 范围作为过渡单元。
	/// 单元的四个角点各有一个随机偏移，查询点距离哪个角点近就属于该侧。
	/// </summary>
	private BiomeType GetBiomeNearBoundary(long globalX, int depthLayer, BiomeSegment current, long fuzzRadius)
	{
		// 确定左、右段
		long distToLeft = globalX - current.StartX;
		BiomeSegment leftSeg, rightSeg;
		long boundaryX;

		if (distToLeft < fuzzRadius)
		{
			leftSeg = FindClimateSegment(current.StartX - 1);
			rightSeg = current;
			boundaryX = current.StartX;
		}
		else
		{
			leftSeg = current;
			rightSeg = FindClimateSegment(current.StartX + current.Width);
			boundaryX = current.StartX + current.Width;
		}

		// 单元坐标：单元左边界 = boundaryX - fuzzRadius
		// 单元宽度 = 2 * fuzzRadius，单元高度 = 层高（虚拟 80）
		double unitLeft = DirectSampling ? -fuzzRadius : boundaryX - fuzzRadius;
		double unitBottom = depthLayer * 80.0;
		double unitTop = (depthLayer + 1) * 80.0;

		// 查询点的 Y 虚拟坐标：用 globalX 和 depthLayer 哈希出层内位置
		double queryX = DirectSampling ? globalX - boundaryX : globalX;
		double queryY = unitBottom + (Hash(globalX ^ ((long)depthLayer << 16), 800) & 0xFFFF) / 65535.0 * 80.0;

		// 四个角点基准位置 + 随机偏移
		// 种子由边界位置+深度层决定，保证稳定
		long seedX = boundaryX;
		int seedY = depthLayer;

		(double x, double y) c00 = (unitLeft + FuzzOffset(seedX, seedY, 0), unitBottom + FuzzOffset(seedX, seedY, 1));
		(double x, double y) c10 = (unitLeft + 2 * fuzzRadius + FuzzOffset(seedX, seedY, 2), unitBottom + FuzzOffset(seedX, seedY, 3));
		(double x, double y) c01 = (unitLeft + FuzzOffset(seedX, seedY, 4), unitTop + FuzzOffset(seedX, seedY, 5));
		(double x, double y) c11 = (unitLeft + 2 * fuzzRadius + FuzzOffset(seedX, seedY, 6), unitTop + FuzzOffset(seedX, seedY, 7));

		// 到四个角点的距离平方
		double d00 = DistSq(queryX, queryY, c00);
		double d10 = DistSq(queryX, queryY, c10);
		double d01 = DistSq(queryX, queryY, c01);
		double d11 = DistSq(queryX, queryY, c11);

		// 找最近角点：左侧角点 (0,0) (0,1) → left biome，右侧角点 (1,0) (1,1) → right biome
		double minDist = d00;
		BiomeType nearest = leftSeg.Type;

		if (d10 < minDist) { minDist = d10; nearest = rightSeg.Type; }
		if (d01 < minDist) { minDist = d01; nearest = leftSeg.Type; }
		if (d11 < minDist) { nearest = rightSeg.Type; }

		return nearest;
	}

	private static double DistSq(double x, double y, (double x, double y) p)
	{
		double dx = x - p.x;
		double dy = y - p.y;
		return dx * dx + dy * dy;
	}

	/// <summary>
	/// 生成 [-maxOffset, maxOffset] 范围内的确定性随机偏移。
	/// maxOffset 取 fuzzRadius 的一半，避免偏移过大导致边界翻转。
	/// </summary>
	private double FuzzOffset(long seedX, int seedY, int salt)
	{
		long combined = seedX ^ ((long)seedY << 24) ^ ((long)salt << 40);
		int h = Hash(combined, 950);
		return (h / (double)int.MaxValue - 0.5) * 2.0 * 15.0; // ±15
	}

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
		BiomeSegment segment = FindClimateSegment(globalX);
		if (SnowTerrain != null)
		{
			RegionalTerrain region = SnowTerrain.RegionAt(globalX);
			int x = ChunkGeometry.FloorMod(globalX, region.Settings.Width);
			(int start, int end) = region.Snow.SurfaceRun(x);
			int before = (int)Math.Min(x - start, globalX - segment.StartX);
			int after = Math.Min(end - x, segment.Width - (int)(globalX - segment.StartX));
			segment.StartX = globalX - before;
			segment.Width = before + after;
			if (region.Snow.Contains(x, (int)region.Surface[x])) segment.Type = BiomeType.Snow;
		}
		return segment;
	}

	private BiomeSegment FindClimateSegment(long globalX)
	{
		BiomeSegment segment;
		if (DirectSampling)
		{
			long index = ChunkGeometry.FloorDiv(globalX, RegionWidth);
			long start = index * RegionWidth;
			long center = start + RegionWidth / 2;
			int offset = (int)(globalX - start);
			BiomeType type = RollBiomeType(center);
			segment = new BiomeSegment(start, RegionWidth, type, index * 3);
			if (type == BiomeType.Ocean)
			{
				segment = new BiomeSegment(start + ShoreWidth, RegionWidth - 2 * ShoreWidth, type, index * 3 + 1);
				if (offset < ShoreWidth)
					segment = new BiomeSegment(start, ShoreWidth, BiomeType.Beach, index * 3);
				else if (offset >= RegionWidth - ShoreWidth)
					segment = new BiomeSegment(start + RegionWidth - ShoreWidth, ShoreWidth, BiomeType.Beach, index * 3 + 2);
			}
		}
		else
		{
			segment = FindLegacySegment(globalX);
		}
		return segment;
	}

	private BiomeSegment FindLegacySegment(long globalX)
	{
		bool left = globalX < 0;
		List<BiomeSegment> segments = left ? _legacyLeft : _legacyRight;
		long edge = 0;
		if (segments.Count > 0)
		{
			BiomeSegment last = segments[^1];
			edge = left ? last.StartX : last.StartX + last.Width;
		}
		while (left ? globalX < edge : globalX >= edge)
		{
			long index = left ? -1L - segments.Count : segments.Count;
			BiomeType type = RollBiomeType(EstimateSegmentCenterX(index));
			int width = GetBiomeWidth(type, index);
			segments.Add(new BiomeSegment(left ? edge - width : edge, width, type, index));
			edge += left ? -width : width;
		}

		int low = 0;
		int high = segments.Count - 1;
		while (low < high)
		{
			int middle = low + (high - low) / 2;
			BiomeSegment segment = segments[middle];
			if (left ? globalX < segment.StartX : globalX >= segment.StartX + segment.Width)
				low = middle + 1;
			else
				high = middle;
		}
		return segments[low];
	}

	private BiomeType RollBiomeType(long centerX)
	{
		(double temp, double humid, double cont) = _climate.GetAll(centerX);
		if (cont < OceanContinentalnessThreshold) return BiomeType.Ocean;
		if (cont < BeachContinentalnessThreshold) return BiomeType.Beach;

		bool crimson = _crimson;
		if (SnowTerrain?.Regions is { BothEvils: true } regions)
			crimson = regions.CrimsonLeft == (ChunkGeometry.FloorMod(centerX, regions.Width) < regions.Width / 2);
		BiomeType best = BiomeType.Forest;
		double bestDist = double.MaxValue;

		foreach (BiomeType candidate in SurfaceBiomeCandidates)
		{
			if (candidate == BiomeType.Snow && SnowTerrain != null) continue;
			BiomeType resolved = candidate == BiomeType.Corruption
				? (crimson ? BiomeType.Crimson : BiomeType.Corruption)
				: candidate;
			BiomeData data = BiomeRegistry.Get(resolved);

			double dt = temp - data.Temperature;
			double dh = humid - data.Humidity;
			double dc = (cont - data.Continentalness) * 0.5;

			double distSq = dt * dt + dh * dh + dc * dc;
			if (distSq < bestDist)
			{
				bestDist = distSq;
				best = resolved;
			}
		}

		return best;
	}

	/// <summary>
	/// 估算指定段的中心 X 坐标（用平均宽度近似）。
	/// 用于气候参数查询，不需要精确——气候是大尺度平滑的。
	/// </summary>
	private long EstimateSegmentCenterX(long segmentIndex)
	{
		const int avgWidth = 400;
		return segmentIndex * avgWidth + avgWidth / 2;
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