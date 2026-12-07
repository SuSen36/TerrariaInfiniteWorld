namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;

/// <summary>
/// 结构构建接口。负责纯方块放置，不关心概率、群系、间距等放置逻辑。
/// 对应 Minecraft StructurePiece.postProcess() 的 2D 版本。
/// </summary>
public interface IStructure
{
	/// <summary>
	/// 在给定位置构建结构，只放置落在 [chunkMinX, chunkMaxX) 范围内的方块。
	/// </summary>
	/// <param name="ctx">生成上下文</param>
	/// <param name="originX">结构中心的全局 X 坐标</param>
	/// <param name="originY">结构顶部的 Y 坐标</param>
	/// <param name="seed">确定性种子</param>
	/// <param name="chunkMinX">当前 Chunk 的全局 X 左边界（含）</param>
	/// <param name="chunkMaxX">当前 Chunk 的全局 X 右边界（不含）</param>
	void Build(ChunkGenContext ctx, long originX, int originY, int seed, long chunkMinX, long chunkMaxX);
}