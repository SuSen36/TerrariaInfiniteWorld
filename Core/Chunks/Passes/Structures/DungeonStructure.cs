using System;
using static TerrariaInfiniteWorld.Core.Chunks.Passes.Structures.StructureUtils;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;

/// <summary>
/// 地牢结构本身。纯方块放置。
/// 对应原版: WorldGen.MakeDungeon() Line 27868-29000+
/// 旧存档路径 `ApplyLegacy` 使用的简化实现：入口竖井 + 地下房间 + 走廊 + 墙壁。
/// 当前版本（v41+）的 `DungeonPass` 走 `RegionalTerrain.Dungeon.cs` 的完整移植，不经此类。
/// </summary>
public sealed class DungeonStructure : IStructure
{
	// 地牢砖块使用蓝色 (41, 7), 绿色 (43, 8), 粉色 (44, 9)
	// 这里使用蓝色风格
	private const int DungeonBrick = 41;
	private const int DungeonWall = 7;

	public void Build(ChunkGenContext ctx, long originX, int originY, int seed, long chunkMinX, long chunkMaxX)
	{
		int w = ctx.Geometry.Width;
		int h = ctx.Geometry.Height;
		int centerX = (int)(originX - ctx.ChunkStartX);
		int entranceY = originY;
		int salt = 0;

		// 只放置落在当前 Chunk X 范围内的方块
		bool InChunkX(int dx) => originX + dx >= chunkMinX && originX + dx < chunkMaxX;

		// ==================== Phase 1: 入口竖井 ====================
		// 对应原版: dungeon entrance 地表到岩层

		int shaftWidth = ctx.HashRange(seed, salt++, 4, 7);
		int rockLayerY = ctx.RockLayerY[centerX];
		int shaftBottom = Math.Max(entranceY + 10, rockLayerY);

		for (int y = entranceY; y <= shaftBottom; y++)
		{
			int ly = y - ctx.ChunkStartY;
			if (ly < 0 || ly >= h)
				continue;

			// 竖井两侧墙壁
			for (int dx = -shaftWidth - 1; dx <= shaftWidth + 1; dx++)
			{
				if (!InChunkX(dx))
					continue;

				int lx = centerX + dx;
				if (lx < 0 || lx >= w)
					continue;

				bool isEdge = dx == -shaftWidth - 1 || dx == shaftWidth + 1;
				bool isTop = y == entranceY;
				bool isBottom = y == shaftBottom;

				if (isEdge)
				{
					SetTile(ctx, lx, ly, DungeonBrick);
					SetWall(ctx, lx, ly, DungeonWall);
				}
				else if (isTop || isBottom)
				{
					SetTile(ctx, lx, ly, DungeonBrick);
				}
				else
				{
					// 竖井内部：清空 + 墙壁
					ClearTile(ctx, lx, ly);
					SetWall(ctx, lx, ly, DungeonWall);
				}
			}

			// 入口处不封顶
			if (y == entranceY)
			{
				for (int dx = -1; dx <= 1; dx++)
				{
					if (!InChunkX(dx))
						continue;
					int lx = centerX + dx;
					if (lx >= 0 && lx < w)
						ClearTile(ctx, lx, ly);
				}
			}
		}

		// ==================== Phase 2: 地下房间 ====================
		// 对应原版: DungeonRoom + DungeonHalls 循环

		int roomCount = ctx.HashRange(seed, salt++, 3, 6);
		int currentX = centerX;
		int currentY = shaftBottom + ctx.HashRange(seed, salt++, 5, 15);

		for (int r = 0; r < roomCount; r++)
		{
			int roomWidth = ctx.HashRange(seed, salt++, 8, 16);
			int roomHeight = ctx.HashRange(seed, salt++, 6, 12);
			int roomDir = (r % 2 == 0) ? 1 : -1;
			int roomX = currentX + roomDir * ctx.HashRange(seed, salt++, roomWidth, roomWidth + 10);
			int roomY = currentY + ctx.HashRange(seed, salt++, -5, 5);

			// 房间体
			for (int dy = 0; dy < roomHeight; dy++)
			{
				int ly = roomY + dy - ctx.ChunkStartY;
				if (ly < 0 || ly >= h)
					continue;

				for (int dx = 0; dx < roomWidth; dx++)
				{
					int globalDx = roomX - centerX + dx;
					if (!InChunkX(globalDx))
						continue;

					int lx = roomX + dx;
					if (lx < 0 || lx >= w)
						continue;

					bool isEdge = dx == 0 || dx == roomWidth - 1 || dy == 0 || dy == roomHeight - 1;

					if (isEdge)
					{
						SetTile(ctx, lx, ly, DungeonBrick);
						SetWall(ctx, lx, ly, DungeonWall);
					}
					else
					{
						ClearTile(ctx, lx, ly);
						SetWall(ctx, lx, ly, DungeonWall);
					}
				}
			}

			// 走廊连接
			int hallStartX = currentX;
			int hallStartY = currentY;
			int hallEndX = roomX + roomWidth / 2;
			int hallEndY = roomY - 1;

			int hallWidth = ctx.HashRange(seed, salt++, 3, 5);
			int hx = Math.Min(hallStartX, hallEndX);
			int hxEnd = Math.Max(hallStartX, hallEndX);
			int hy = Math.Min(hallStartY, hallEndY);
			int hyEnd = Math.Max(hallStartY, hallEndY);

			// 水平段
			for (int hhx = hx; hhx <= hxEnd; hhx++)
			{
				for (int hdy = -hallWidth / 2; hdy <= hallWidth / 2; hdy++)
				{
					int ly = hallStartY + hdy - ctx.ChunkStartY;
					int globalDx = hhx - centerX;
					if (!InChunkX(globalDx))
						continue;
					int lx = hhx;
					if (lx < 0 || lx >= w || ly < 0 || ly >= h)
						continue;

					bool isEdge = hdy == -hallWidth / 2 || hdy == hallWidth / 2;
					if (isEdge)
					{
						SetTile(ctx, lx, ly, DungeonBrick);
						SetWall(ctx, lx, ly, DungeonWall);
					}
					else
					{
						ClearTile(ctx, lx, ly);
						SetWall(ctx, lx, ly, DungeonWall);
					}
				}
			}

			// 垂直段
			for (int hhy = hy; hhy <= hyEnd; hhy++)
			{
				for (int hdx = -hallWidth / 2; hdx <= hallWidth / 2; hdx++)
				{
					int ly = hhy - ctx.ChunkStartY;
					int globalDx = hallEndX + hdx - centerX;
					if (!InChunkX(globalDx))
						continue;
					int lx = hallEndX + hdx;
					if (lx < 0 || lx >= w || ly < 0 || ly >= h)
						continue;

					bool isEdge = hdx == -hallWidth / 2 || hdx == hallWidth / 2;
					if (isEdge)
					{
						SetTile(ctx, lx, ly, DungeonBrick);
						SetWall(ctx, lx, ly, DungeonWall);
					}
					else
					{
						ClearTile(ctx, lx, ly);
						SetWall(ctx, lx, ly, DungeonWall);
					}
				}
			}

			currentX = roomX + roomWidth / 2;
			currentY = roomY + roomHeight / 2;
		}

		// ==================== Phase 3: 地牢区域内墙壁填充 ====================
		// 在岩层以下没有实心墙的地方填充 dungeon 墙

		for (int y = shaftBottom + 1; y < shaftBottom + 60; y++)
		{
			int ly = y - ctx.ChunkStartY;
			if (ly < 0 || ly >= h)
				continue;

			for (int dx = -20; dx <= 20; dx++)
			{
				if (!InChunkX(dx))
					continue;
				int lx = centerX + dx;
				if (lx < 0 || lx >= w)
					continue;

				var tile = ctx.Chunk[lx, ly];
				if (tile.WallType == 0 && !tile.HasTile)
				{
					tile.WallType = DungeonWall;
					ctx.Chunk.SetTileWithoutDirty(lx, ly, tile);
				}
			}
		}
	}
}