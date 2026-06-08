using TerrariaInfiniteWorld.Core.World;
using TerrariaInfiniteWorld.Core.Biomes;

namespace TerrariaInfiniteWorld.Core.Chunks;

/// <summary>
/// 区块生成上下文。在管线执行期间传递给每个 ChunkGenPass。
/// 包含 chunk 数据、几何参数、群系映射、地表/岩层高度和确定性哈希工具。
/// </summary>
public sealed class ChunkGenContext
{
	public ChunkCoord Coord { get; }
	public ChunkGeometry Geometry { get; }
	public ChunkData Chunk { get; }
	public int Seed { get; }

	public long ChunkStartX { get; }
	public int ChunkStartY { get; }

	// --- 群系系统 ---
	public BiomeRegionMap BiomeRegionMap { get; }

	/// <summary>chunk 内每个 Tile 的群系标记。索引: [x, y]，x∈[0,Width), y∈[0,Height)。</summary>
	public BiomeType[,] BiomeMap { get; }

	// --- 地表/岩层高度 ---
	/// <summary>精确地表边界数组（全局 Y 坐标，double）。索引: [x]，x∈[0,Width)。</summary>
	public double[] SurfaceY { get; }

	/// <summary>取整后的地表边界数组（全局 Y 坐标，int）。索引: [x]，x∈[0,Width)。</summary>
	public int[] SurfaceYInt { get; }

	/// <summary>岩层边界数组（全局 Y 坐标，int）。索引: [x]，x∈[0,Width)。</summary>
	public int[] RockLayerY { get; }

	// --- 世界全局参数 ---
	/// <summary>世界总高度（Tile 数），用于比例计算。</summary>
	public int MaxTilesY { get; }

	/// <summary>地表基准 Y（对应原版 WorldGen.worldSurface）。</summary>
	public double WorldSurfaceBase { get; }

	/// <summary>岩层基准 Y（对应原版 WorldGen.rockLayer）。</summary>
	public double RockLayerBase { get; }

	/// <summary>水面线 Y（对应原版 WorldGen.waterLine）。</summary>
	public int WaterLine { get; }

	/// <summary>岩浆线 Y（对应原版 WorldGen.lavaLine）。</summary>
	public int LavaLine { get; }

	public ChunkGenContext(
		ChunkCoord coord,
		ChunkGeometry geometry,
		ChunkData chunk,
		int seed,
		BiomeRegionMap biomeRegionMap,
		int maxTilesY,
		double worldSurfaceBase,
		double rockLayerBase,
		int waterLine,
		int lavaLine)
	{
		Coord = coord;
		Geometry = geometry;
		Chunk = chunk;
		Seed = seed;
		ChunkStartX = geometry.GetChunkStartX(coord);
		ChunkStartY = geometry.GetChunkStartY(coord);
		BiomeRegionMap = biomeRegionMap;
		BiomeMap = new BiomeType[geometry.Width, geometry.Height];
		SurfaceY = new double[geometry.Width];
		SurfaceYInt = new int[geometry.Width];
		RockLayerY = new int[geometry.Width];
		MaxTilesY = maxTilesY;
		WorldSurfaceBase = worldSurfaceBase;
		RockLayerBase = rockLayerBase;
		WaterLine = waterLine;
		LavaLine = lavaLine;
	}

	// --- 坐标转换 ---

	/// <summary>将 chunk 内局部 X 转换为全局 X。</summary>
	public long GlobalX(int localX) => ChunkStartX + localX;

	/// <summary>将 chunk 内局部 Y 转换为全局 Y。</summary>
	public int GlobalY(int localY) => ChunkStartY + localY;

	// --- 确定性哈希工具 ---

	/// <summary>
	/// 确定性哈希，返回 [0, int.MaxValue) 范围内的值。
	/// 用于替代原版 genRand 的顺序随机，实现 chunk-local 确定性生成。
	/// </summary>
	public int Hash(long value, int salt)
	{
		unchecked
		{
			long v = value;
			v ^= (long)salt * 1103515245L;
			v ^= Seed * 2147483647L;
			v = (v ^ (v >> 30)) * -4658895280553007687L;
			v = (v ^ (v >> 27)) * -7723592293110705685L;
			v ^= v >> 31;
			return (int)(v & int.MaxValue);
		}
	}

	/// <summary>
	/// 确定性范围哈希，返回 [min, max) 范围内的值。
	/// </summary>
	public int HashRange(long value, int salt, int min, int max)
	{
		return min + Hash(value, salt) % (max - min);
	}

	/// <summary>
	/// 确定性噪声哈希，返回 [-1, 1] 范围内的 double 值。
	/// </summary>
	public double HashNoise(long value, int salt)
	{
		return (Hash(value, salt) / (double)int.MaxValue) * 2.0 - 1.0;
	}
}