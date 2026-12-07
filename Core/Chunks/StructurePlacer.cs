using System;
using System.Collections.Generic;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

/// <summary>
/// 结构跨区块放置器。对应 Minecraft StructureStart.placeInChunk() 的 2D 版本。
///
/// 核心流程（对应 MC）：
///   1. 结构在起源 Chunk 生成时，创建 StructureOrigin 并记录到 originChunk.StructureOrigins
///   2. 相邻 Chunk 生成时，检查是否有 StructureOrigin 的 BoundingBox 与当前 Chunk 相交
///   3. 相交的结构通过 StructurePlacer.PlaceIntoChunk() 只放置落在当前 Chunk X 范围内的 tile
///   4. 引用计数管理：每个受影响的 Chunk 记录 StructureReference
///
/// 对应 MC:
///   - StructureStart.placeInChunk() → PlaceIntoChunk()
///   - StructurePiece.postProcess() → 各结构类型的放置回调
///   - StructureStart.isCloseToChunk() → IsCloseToChunk()
/// </summary>
public static class StructurePlacer
{
	/// <summary>
	/// 结构放置委托。接收目标 Chunk 的 X 范围，只放置落在范围内的 tile。
	/// 对应 MC StructurePiece.postProcess()。
	/// </summary>
	/// <param name="ctx">目标 Chunk 的生成上下文</param>
	/// <param name="origin">结构起源信息</param>
	/// <param name="chunkMinX">当前 Chunk 的全局 X 左边界（含）</param>
	/// <param name="chunkMaxX">当前 Chunk 的全局 X 右边界（不含）</param>
	public delegate void PlaceStructureDelegate(
		ChunkGenContext ctx, StructureOrigin origin, long chunkMinX, long chunkMaxX);

	/// <summary>
	/// 将结构放置到目标 Chunk 中。只放置与当前 Chunk X 范围相交的 tile。
	/// 对应 MC StructureStart.placeInChunk()。
	/// </summary>
	/// <param name="ctx">目标 Chunk 的生成上下文</param>
	/// <param name="origin">结构起源信息</param>
	/// <param name="placer">结构放置回调</param>
	public static void PlaceIntoChunk(ChunkGenContext ctx, StructureOrigin origin, PlaceStructureDelegate placer)
	{
		long chunkMinX = ctx.ChunkStartX;
		long chunkMaxX = ctx.ChunkStartX + ctx.Geometry.Width;

		// 只放置与当前 Chunk 相交的部分（对应 MC piece.getBoundingBox().intersects(chunkBox)）
		if (!origin.IntersectsX(chunkMinX, ctx.Geometry.Width))
			return;

		placer(ctx, origin, chunkMinX, chunkMaxX);
	}

	/// <summary>
	/// 检查结构是否靠近目标 Chunk（距离在指定范围内）。
	/// 对应 MC StructurePiece.isCloseToChunk()。
	/// </summary>
	public static bool IsCloseToChunk(StructureOrigin origin, long chunkStartX, int chunkWidth, int distance)
	{
		long chunkMinX = chunkStartX - distance;
		long chunkMaxX = chunkStartX + chunkWidth + distance;
		return origin.GlobalXStart < chunkMaxX && origin.GlobalXEnd > chunkMinX;
	}

	/// <summary>
	/// 从结构起源列表中筛选与当前 Chunk 相交的结构。
	/// 对应 MC 的"遍历所有 StructureStart，检查 intersects"。
	/// </summary>
	public static IEnumerable<StructureOrigin> FindIntersecting(
		IEnumerable<StructureOrigin> origins, long chunkStartX, int chunkWidth)
	{
		foreach (var origin in origins)
		{
			if (origin.IntersectsX(chunkStartX, chunkWidth))
				yield return origin;
		}
	}

	/// <summary>
	/// 在目标 Chunk 中记录结构引用。
	/// 对应 MC StructureReference 的创建。
	/// </summary>
	public static void RecordReference(ChunkData targetChunk, StructureOrigin origin)
	{
		targetChunk.StructureReferences.Add(new StructureReference(
			origin.Type, origin.OriginX / 200, origin.OriginX));
	}
}

/// <summary>
/// 结构包围盒。对应 Minecraft StructurePiece.BoundingBox 的 2D 版本。
/// </summary>
public readonly struct StructureBoundingBox
{
	public long MinX { get; }
	public long MaxX { get; } // 不含
	public int MinY { get; }
	public int MaxY { get; } // 不含

	public StructureBoundingBox(long minX, long maxX, int minY, int maxY)
	{
		MinX = minX;
		MaxX = maxX;
		MinY = minY;
		MaxY = maxY;
	}

	/// <summary>判断是否与指定 Chunk 的 X 范围相交。</summary>
	public bool IntersectsX(long chunkStartX, int chunkWidth)
		=> MinX < chunkStartX + chunkWidth && MaxX > chunkStartX;

	/// <summary>判断全局坐标是否在包围盒内。</summary>
	public bool Contains(long globalX, int globalY)
		=> globalX >= MinX && globalX < MaxX && globalY >= MinY && globalY < MaxY;

	/// <summary>从 StructureOrigin 创建包围盒。</summary>
	public static StructureBoundingBox FromOrigin(StructureOrigin origin)
		=> new(origin.GlobalXStart, origin.GlobalXEnd, origin.OriginY - origin.Height / 2, origin.OriginY + origin.Height / 2);
}