using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Structure Pass: vanilla "Pyramids" (order #33).
/// Simplified desert pyramid: deterministic hash decides placement in desert biome,
/// then places a triangular sandstone brick pyramid buried underground with a
/// small gold brick room at the top.
/// </summary>
public sealed class PyramidsPass : StructurePass
{
	public PyramidsPass() : base("Pyramids", StructureType.Pyramid, priority: 80, 1.0)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// Only place in Desert biome
		long globalX = ctx.GlobalX(ctx.Geometry.Width / 2);
		if (ctx.BiomeRegionMap.GetBiome(globalX) != BiomeType.Desert)
			return;

		// About 1 in 12 chunks gets a pyramid
		if (ctx.Hash(ctx.ChunkStartX, 3300) % 12 != 0)
			return;

		int w = ctx.Geometry.Width;
		int h = ctx.Geometry.Height;

		// Pick a random X position, keeping margin for the pyramid width
		const int halfBase = 15;
		int centerX = ctx.HashRange(ctx.ChunkStartX, 3301, halfBase + 2, w - halfBase - 2);

		// Top of the pyramid is just below surface
		int surfaceAtCenter = ctx.SurfaceYInt[centerX];
		int topY = surfaceAtCenter + 5;
		// Convert to local Y
		int localTopY = topY - ctx.ChunkStartY;

		// Pyramid height
		const int pyramidHeight = 15;

		// Check bounds
		int localBottomY = localTopY + pyramidHeight;
		if (localTopY < 0 || localBottomY >= h)
			return;

		// Place the pyramid: triangle of Sandstone Brick
		for (int row = 0; row < pyramidHeight; row++)
		{
			int rowHalfWidth = halfBase * (pyramidHeight - row) / pyramidHeight;
			int y = localTopY + row;

			for (int dx = -rowHalfWidth; dx <= rowHalfWidth; dx++)
			{
				int x = centerX + dx;
				if (x < 0 || x >= w || y < 0 || y >= h)
					continue;

				// Determine if this is an interior tile (hollow inside)
				int innerMargin = 2;
				bool isEdgeRow = row < innerMargin || row >= pyramidHeight - innerMargin;
				bool isEdgeCol = dx <= -rowHalfWidth + innerMargin || dx >= rowHalfWidth - innerMargin;
				bool isInterior = !isEdgeRow && !isEdgeCol;

				if (isInterior)
				{
					// Clear interior (air)
					ctx.Chunk.SetTileWithoutDirty(x, y, new TileSnapshot());
				}
				else
				{
					// Sandstone Brick wall
					ctx.Chunk.SetTileWithoutDirty(x, y, new TileSnapshot
					{
						HasTile = true,
						TileType = TileID.SandstoneBrick,
					});
				}
			}
		}

		// Small room at the top with Gold Brick floor
		int roomY = localTopY + 1;
		int roomHalfWidth = 3;
		for (int dx = -roomHalfWidth; dx <= roomHalfWidth; dx++)
		{
			int x = centerX + dx;
			if (x < 0 || x >= w)
				continue;

			// Gold Brick floor
			if (roomY + 2 < h)
			{
				ctx.Chunk.SetTileWithoutDirty(x, roomY + 2, new TileSnapshot
				{
					HasTile = true,
					TileType = TileID.GoldBrick,
				});
			}

			// Clear room interior
			for (int ry = 0; ry < 2; ry++)
			{
				int y = roomY + ry;
				if (y >= 0 && y < h)
					ctx.Chunk.SetTileWithoutDirty(x, y, new TileSnapshot());
			}
		}
	}
}
