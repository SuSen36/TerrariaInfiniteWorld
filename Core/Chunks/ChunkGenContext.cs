using TerrariaInfiniteWorld.Core.Generation;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

/// <summary>
/// chunk 生成上下文。在每个 <see cref="ChunkGenPass"/> 执行时传入，
/// 提供对当前 chunk 数据、世界参数、地形查询和确定性哈希工具的访问。
/// <para/>
/// 模组可以通过此上下文读取地形信息、放置/修改图格、调用 TileRunner 等。
/// </summary>
public sealed class ChunkGenContext
{
	private readonly DeterministicTerrainGenerator _generator;

	/// <summary>当前正在生成的 chunk 数据。</summary>
	public ChunkData Chunk { get; }

	/// <summary>当前 chunk 的坐标。</summary>
	public ChunkCoord Coord { get; }

	/// <summary>chunk 几何工具。</summary>
	public ChunkGeometry Geometry { get; }

	/// <summary>当前 chunk 左上角的全局 X 坐标。</summary>
	public long ChunkStartX { get; }

	/// <summary>当前 chunk 左上角的全局 Y 坐标。</summary>
	public int ChunkStartY { get; }

	internal ChunkGenContext(DeterministicTerrainGenerator generator, ChunkData chunk,
		ChunkCoord coord, ChunkGeometry geometry)
	{
		_generator = generator;
		Chunk = chunk;
		Coord = coord;
		Geometry = geometry;
		ChunkStartX = geometry.GetChunkStartX(coord);
		ChunkStartY = geometry.GetChunkStartY(coord);
	}
	
	// --- 确定性哈希工具 ---

	/// <summary>确定性哈希，返回 [0, int.MaxValue) 范围的值。</summary>
	public int Hash(long value, int salt) => _generator.Hash(value, salt);

	/// <summary>确定性哈希，返回 [min, max) 范围的整数。</summary>
	public int HashRange(long value, int salt, int min, int max) => _generator.HashRange(value, salt, min, max);

	/// <summary>在 [min, max) 内生成值，跳过 [exLow, exHigh) 区间。等价于在 [min, exLow) ∪ [exHigh, max) 内均匀随机。</summary>
	public int HashRangeSplit(long value, int salt, int min, int max, int exLow, int exHigh) => _generator.HashRangeSplit(value, salt, min, max, exLow, exHigh);

	/// <summary>确定性哈希，返回 [0.0, 1.0) 范围的双精度浮点数。</summary>
	public double HashDouble(long value, int salt) => (uint)_generator.Hash(value, salt) / (double)uint.MaxValue;

	/// <summary>
	/// 采样几何分布的计数。
	/// 模拟原版 while(random.Next(N) == 0) count++ 的效果。
	/// </summary>
	public int SampleGeometricCount(long globalX, int salt, int probability)
		=> _generator.SampleGeometricCount(globalX, salt, probability);

	/// <summary>
	/// 采样几何分布的累加和。
	/// 模拟原版 while(random.Next(N) == 0) sum += random.Next(min, max) 的效果。
	/// </summary>
	public int SampleGeometricSum(long globalX, int salt, int probability, int min, int max)
		=> _generator.SampleGeometricSum(globalX, salt, probability, min, max);

	// --- 地形查询 ---

	/// <summary>
	/// 确定性计算指定全局 X 坐标的地表高度（worldSurface）。
	/// 使用分段边界缓存，查询复杂度 O(segment 长度)。
	/// </summary>
	public double GetWorldSurface(long globalX) => _generator.GetWorldSurface(globalX);

	/// <summary>
	/// 确定性计算指定全局 X 坐标的岩石层高度（rockLayer）。
	/// </summary>
	public double GetRockLayer(long globalX) => _generator.GetRockLayer(globalX);

	/// <summary>
	/// 获取指定全局 X 坐标的群系类型。
	/// 使用 Markov 链分配，Ocean 后必定接 Beach，Corruption 与 Crimson 不接壤。
	/// </summary>
	public BiomeType GetBiome(long globalX) => _generator.GetBiome(globalX);

	// --- 世界坐标 ↔ chunk 局部坐标转换 ---

	/// <summary>
	/// 将全局 X 坐标转换为当前 chunk 的局部 X 坐标。
	/// 如果 worldX 不在当前 chunk 范围内，返回 -1。
	/// </summary>
	public int WorldToLocalX(long worldX)
	{
		if (worldX < ChunkStartX || worldX >= ChunkStartX + Geometry.Width) return -1;
		return (int)(worldX - ChunkStartX);
	}

	/// <summary>
	/// 将全局 X 坐标转换为当前 chunk 的局部 X 坐标，不做范围检查。
	/// 用于已知 worldX 在范围内的快速路径。
	/// </summary>
	public int WorldToLocalXUnchecked(long worldX) => (int)(worldX - ChunkStartX);

	// --- TileRunner ---

	/// <summary>
	/// 移植自原版 WorldGen.TileRunner。从起点开始随机游走，在路径上放置/移除图格。
	/// </summary>
	/// <param name="startX">局部 X 起点</param>
	/// <param name="startY">局部 Y 起点</param>
	/// <param name="strength">影响每步半径</param>
	/// <param name="steps">游走步数</param>
	/// <param name="tileType">-1=挖空, -2=水洞穴, &gt;=0=放置图格类型</param>
	/// <param name="addTile">true=可在空气中放置</param>
	/// <param name="overRide">true=覆盖已有图格类型</param>
	public void ApplyTileRunner(int startX, int startY, int strength, int steps,
		int tileType, bool addTile = false, bool overRide = true)
	{
		_generator.ApplyTileRunner(Chunk, startX, startY, strength, steps, tileType, Geometry, addTile, overRide);
	}
}
