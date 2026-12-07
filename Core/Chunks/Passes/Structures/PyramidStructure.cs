using System;
using static TerrariaInfiniteWorld.Core.Chunks.Passes.Structures.StructureUtils;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;

/// <summary>
/// 金字塔结构本身。纯方块放置，不关心位置选择/概率/群系。
/// 对应 Minecraft DesertPyramidPiece.postProcess() 的 2D 版本。
///
/// 对应原版: WorldGen.Pyramid() Line 20178-20419
/// </summary>
public sealed class PyramidStructure : IStructure
{
	private const int SandstoneBrick = 151;
	private const int SandstoneWall = 34;
	private const int Sand = 53;

	public void Build(ChunkGenContext ctx, long originX, int originY, int seed, long chunkMinX, long chunkMaxX)
	{
		int w = ctx.Geometry.Width;
		int h = ctx.Geometry.Height;
		int centerX = (int)(originX - ctx.ChunkStartX);
		int topY = originY;
		int salt = 0;

		// ==================== Phase 1: 金字塔主体 ====================
		// 对应原版 Line 20178-20192

		int pyramidHeight = ctx.HashRange(seed, salt++, 9, 13);
		int halfWidth = 1;
		int bottomY = topY + ctx.HashRange(seed, salt++, 75, 125);

		for (int y = topY; y < bottomY; y++)
		{
			for (int dx = -halfWidth; dx < halfWidth - 1; dx++)
			{
				int lx = centerX + dx;
				int ly = y - ctx.ChunkStartY;
				if (lx < 0 || lx >= w || ly < 0 || ly >= h)
					continue;
				SetTile(ctx, lx, ly, SandstoneBrick);
			}
			halfWidth++;
		}

		// ==================== Phase 2: 内部沙岩墙 ====================
		// 对应原版 Line 20193-20214

		int maxHalfWidth = halfWidth;
		for (int mx = centerX - maxHalfWidth - 5; mx <= centerX + maxHalfWidth + 5; mx++)
		{
			for (int ny = topY - 1; ny <= bottomY + 1; ny++)
			{
				int lx = mx;
				int ly = ny - ctx.ChunkStartY;
				if (lx < 0 || lx >= w || ly < 0 || ly >= h)
					continue;

				bool allBrick = true;
				for (int dx = -1; dx <= 1 && allBrick; dx++)
				{
					for (int dy = -1; dy <= 1 && allBrick; dy++)
					{
						int cx = lx + dx;
						int cy = (ny + dy) - ctx.ChunkStartY;
						if (cx < 0 || cx >= w || cy < 0 || cy >= h || ctx.Chunk[cx, cy].TileType != SandstoneBrick)
							allBrick = false;
					}
				}
				if (allBrick)
					SetWall(ctx, lx, ly, SandstoneWall);
			}
		}

		// ==================== Phase 3: 锯齿形入口隧道 ====================
		// 对应原版 Line 20215-20252

		int tunnelDir = ctx.HashRange(seed, salt++, 0, 2) == 0 ? 1 : -1;
		int tunnelX = centerX - pyramidHeight * tunnelDir;
		int tunnelY = topY + pyramidHeight;
		int tunnelHeight = ctx.HashRange(seed, salt++, 5, 8);

		bool continueTunnel = true;
		int tunnelLength = ctx.HashRange(seed, salt++, 20, 30);

		while (continueTunnel)
		{
			continueTunnel = false;
			bool foundSand = false;

			for (int ty = tunnelY; ty <= tunnelY + tunnelHeight; ty++)
			{
				int lx = tunnelX;
				int ly = ty - ctx.ChunkStartY;
				if (lx < 0 || lx >= w || ly < 0 || ly >= h)
					continue;

				if (ly - 1 >= 0 && ctx.Chunk[lx, ly - 1].TileType == Sand)
					foundSand = true;

				if (ctx.Chunk[lx, ly].TileType == SandstoneBrick)
				{
					if (ly + 1 < h)
						SetWall(ctx, lx, ly + 1, SandstoneWall);
					if (lx + tunnelDir >= 0 && lx + tunnelDir < w)
						SetWall(ctx, lx + tunnelDir, ly, SandstoneWall);
					ClearTile(ctx, lx, ly);
					continueTunnel = true;
				}

				if (foundSand)
					SetTile(ctx, lx, ly, Sand);
			}
			tunnelX -= tunnelDir;
		}

		// ==================== Phase 4: 主隧道 + 宝箱室 ====================
		// 对应原版 Line 20253-20374

		tunnelX = centerX - pyramidHeight * tunnelDir;
		bool firstPass = true;
		bool secondPass = false;
		continueTunnel = true;

		while (continueTunnel)
		{
			for (int ty = tunnelY; ty <= tunnelY + tunnelHeight; ty++)
			{
				int lx = tunnelX;
				int ly = ty - ctx.ChunkStartY;
				if (lx >= 0 && lx < w && ly >= 0 && ly < h)
					ClearTile(ctx, lx, ly);
			}

			tunnelX += tunnelDir;
			tunnelY++;
			tunnelLength--;

			if (tunnelY >= bottomY - tunnelHeight * 2)
				tunnelLength = 10;

			if (tunnelLength <= 0)
			{
				bool isRoom = false;
				if (!firstPass && !secondPass)
				{
					secondPass = true;
					isRoom = true;

					int roomWidth = ctx.HashRange(seed, salt++, 7, 13);
					int roomDepth = ctx.HashRange(seed, salt++, 23, 28);
					int roomTunnelX = tunnelX;
					int roomDepthRemaining = roomDepth;

					while (roomDepthRemaining > 0)
					{
						for (int ty = tunnelY - roomWidth + tunnelHeight; ty <= tunnelY + tunnelHeight; ty++)
						{
							int lx = roomTunnelX;
							int ly = ty - ctx.ChunkStartY;
							if (lx < 0 || lx >= w || ly < 0 || ly >= h)
								continue;

							if (roomDepthRemaining == roomDepth || roomDepthRemaining == 1)
							{
								if (ty >= tunnelY - roomWidth + tunnelHeight + 2)
									ClearTile(ctx, lx, ly);
							}
							else if (roomDepthRemaining == roomDepth - 1 || roomDepthRemaining == 2
								|| roomDepthRemaining == roomDepth - 2 || roomDepthRemaining == 3)
							{
								if (ty >= tunnelY - roomWidth + tunnelHeight + 1)
									ClearTile(ctx, lx, ly);
							}
							else
							{
								ClearTile(ctx, lx, ly);
							}
						}
						roomDepthRemaining--;
						roomTunnelX += tunnelDir;
					}
				}

				if (firstPass)
				{
					firstPass = false;
					tunnelDir *= -1;
					tunnelLength = ctx.HashRange(seed, salt++, 15, 20);
				}
				else if (isRoom)
				{
					tunnelLength = ctx.HashRange(seed, salt++, 10, 15);
				}
				else
				{
					tunnelDir *= -1;
					tunnelLength = ctx.HashRange(seed, salt++, 20, 40);
				}
			}

			if (tunnelY >= bottomY - tunnelHeight)
				continueTunnel = false;
		}

		// ==================== Phase 5: 最终隧道 ====================
		// 对应原版 Line 20375-20419

		int finalTopCount = ctx.HashRange(seed, salt++, 100, 200);
		int finalBottomCount = ctx.HashRange(seed, salt++, 500, 800);
		continueTunnel = true;
		int finalWidth = tunnelHeight;
		tunnelLength = ctx.HashRange(seed, salt++, 10, 50);

		if (tunnelDir == 1)
			tunnelX -= finalWidth;

		int finalExtra = ctx.HashRange(seed, salt++, 5, 10);

		while (continueTunnel)
		{
			finalTopCount--;
			finalBottomCount--;
			tunnelLength--;

			int leftJitter = ctx.HashRange(seed, salt++, 0, 2);
			int rightJitter = ctx.HashRange(seed, salt++, 0, 2);

			for (int tx = tunnelX - finalExtra - leftJitter;
				tx <= tunnelX + finalWidth + finalExtra + rightJitter;
				tx++)
			{
				int ly = tunnelY - ctx.ChunkStartY;
				if (tx < 0 || tx >= w || ly < 0 || ly >= h)
					continue;

				if (tx >= tunnelX && tx <= tunnelX + finalWidth)
					ClearTile(ctx, tx, ly);
				else
					SetTile(ctx, tx, ly, SandstoneBrick);

				if (tx >= tunnelX - 1 && tx <= tunnelX + 1 + finalWidth)
					SetWall(ctx, tx, ly, SandstoneWall);
			}

			tunnelY++;
			tunnelX += tunnelDir;

			if (finalTopCount <= 0)
			{
				continueTunnel = false;
				for (int tx = tunnelX + 1; tx <= tunnelX + finalWidth - 1; tx++)
				{
					int ly = tunnelY - ctx.ChunkStartY;
					if (tx < 0 || tx >= w || ly < 0 || ly >= h)
						continue;
					if (ctx.Chunk[tx, ly].HasTile)
						continueTunnel = true;
				}
				if (finalBottomCount > 0)
					continueTunnel = true;
			}
		}
	}
}