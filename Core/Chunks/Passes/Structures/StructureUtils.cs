using System.Collections.Generic;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;

/// <summary>
/// 结构构建的共享工具方法。
/// </summary>
internal static class StructureUtils
{
	/// <summary>
	/// 结构构建器注册表。映射 StructureType → IStructure，用于跨 Chunk 结构回放。
	/// 对应 MC 的 Structure.Piece 注册。
	/// </summary>
	private static readonly Dictionary<StructureType, IStructure> _builders = new();

	internal static void RegisterBuilder(StructureType type, IStructure builder)
	{
		_builders[type] = builder;
	}

	/// <summary>
	/// 回放结构构建。用于跨 Chunk 放置已在其他 Chunk 注册的结构。
	/// 对应 MC StructureStart.placeInChunk() → StructurePiece.postProcess()。
	/// </summary>
	internal static bool TryReplayBuild(StructureType type, ChunkGenContext ctx, long originX, int originY, int seed, long chunkMinX, long chunkMaxX)
	{
		if (_builders.TryGetValue(type, out var builder))
		{
			builder.Build(ctx, originX, originY, seed, chunkMinX, chunkMaxX);
			return true;
		}
		return false;
	}

	internal static bool IsInChunkX(long globalX, long chunkMinX, long chunkMaxX)
		=> globalX >= chunkMinX && globalX < chunkMaxX;

	internal static void SetTile(ChunkGenContext ctx, int localX, int localY, ushort tileType)
	{
		if (localX < 0 || localX >= ctx.Geometry.Width || localY < 0 || localY >= ctx.Geometry.Height)
			return;

		var tile = ctx.Chunk[localX, localY];
		tile.HasTile = true;
		tile.TileType = tileType;
		ctx.Chunk.SetTileWithoutDirty(localX, localY, tile);
	}

	internal static void ClearTile(ChunkGenContext ctx, int localX, int localY)
	{
		if (localX < 0 || localX >= ctx.Geometry.Width || localY < 0 || localY >= ctx.Geometry.Height)
			return;

		var tile = ctx.Chunk[localX, localY];
		tile.HasTile = false;
		tile.TileType = 0;
		ctx.Chunk.SetTileWithoutDirty(localX, localY, tile);
	}

	internal static void SetWall(ChunkGenContext ctx, int localX, int localY, ushort wallType)
	{
		if (localX < 0 || localX >= ctx.Geometry.Width || localY < 0 || localY >= ctx.Geometry.Height)
			return;

		var tile = ctx.Chunk[localX, localY];
		tile.WallType = wallType;
		ctx.Chunk.SetTileWithoutDirty(localX, localY, tile);
	}
}