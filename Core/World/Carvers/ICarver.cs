using System;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World.Carvers;

/// <summary>
/// 2D 洞穴雕刻器接口。对应 Minecraft WorldCarver。
///
/// MC 的关键设计：
///   - carve() 接收 ChunkAccess、getBiome 函数、RandomSource
///   - isStartChunk() 判断是否在起始 Chunk 生成洞穴
///   - canReplaceBlock() 判断方块是否可被替换
///   - CarveSkipChecker 控制雕刻形状
///
/// 2D 适配：
///   - 去掉 3D 椭球 `carveEllipsoid`，用 hash-based 2D 洞穴路径替代
///   - 直接使用 ChunkGenContext（包含 Tile 访问、Biome、HashRange）
///   - 洞穴生成受当前 Chunk X 范围裁剪
///
/// 对应 MC: net.minecraft.world.level.levelgen.carver.WorldCarver
/// </summary>
public interface ICarver
{
	/// <summary>
	/// 判断当前 Chunk 是否应该成为洞穴的起始点。
	/// 对应 MC WorldCarver.isStartChunk()。
	/// </summary>
	bool IsStartChunk(ChunkGenContext ctx);

	/// <summary>
	/// 在当前 Chunk 中雕刻洞穴。
	/// 对应 MC WorldCarver.carve(CarvingContext, C, ChunkAccess, Function, RandomSource, Aquifer, ChunkPos, CarvingMask)。
	/// </summary>
	void Carve(ChunkGenContext ctx);

	/// <summary>
	/// 判断指定 tile 是否可被洞穴替换。
	/// 对应 MC WorldCarver.canReplaceBlock()。
	/// </summary>
	bool CanReplaceTile(ChunkGenContext ctx, int localX, int y);
}

/// <summary>
/// 洞穴雕刻配置基类。对应 MC CarverConfiguration。
/// </summary>
public class CarverConfig
{
	/// <summary>每 Chunk 生成洞穴的概率。对应 MC CaveCarverConfiguration.probability。</summary>
	public float Probability { get; set; } = 0.15f;

	/// <summary>洞穴最小 Y。</summary>
	public int MinY { get; set; }

	/// <summary>洞穴最大 Y。</summary>
	public int MaxY { get; set; }

	/// <summary>水平半径（格数）。</summary>
	public float HorizontalRadius { get; set; } = 3.0f;

	/// <summary>垂直半径（格数）。</summary>
	public float VerticalRadius { get; set; } = 4.0f;

	/// <summary>洞穴分支长度（步数）。</summary>
	public int BranchLength { get; set; } = 80;

	/// <summary>洞穴分支数量。</summary>
	public int BranchCount { get; set; } = 3;

	public CarverConfig(int minY, int maxY)
	{
		MinY = minY;
		MaxY = maxY;
	}
}