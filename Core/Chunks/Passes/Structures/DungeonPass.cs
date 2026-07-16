using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;

/// <summary>
/// Structure Pass: vanilla "Dungeon" (order #24).
/// Minimal placeholder: places blue dungeon walls in a deterministic dungeon
/// structure band. The underlying biome remains unchanged because dungeon is a
/// structure, not a biome.
/// </summary>
public sealed class DungeonPass : StructurePass
{
	public DungeonPass() : base("Dungeon", StructureType.Dungeon, priority: 100, 2.0)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		int w = ctx.Geometry.Width;
		int h = ctx.Geometry.Height;
		long globalX = ctx.GlobalX(w / 2);
		BiomeType biome = ctx.BiomeRegionMap.GetBiome(globalX);
		if (biome != BiomeType.Beach && biome != BiomeType.Ocean)
			return;

		if (ctx.Hash(ctx.ChunkStartX, 2400) % 16 != 0)
			return;

		const int halfWidth = 18;
		int centerX = ctx.HashRange(ctx.ChunkStartX, 2401, halfWidth, w - halfWidth);
		int minLocalX = centerX - halfWidth;
		int maxLocalX = centerX + halfWidth;
		int entranceY = ctx.SurfaceYInt[centerX] + 10;

		for (int x = minLocalX; x <= maxLocalX; x++)
		{
			for (int y = 0; y < h; y++)
			{
				int globalY = ctx.GlobalY(y);
				if (globalY < Math.Max(entranceY, ctx.RockLayerY[x]))
					continue;

				// Place blue brick walls as visual indicator in the rock layer
				TileSnapshot tile = ctx.Chunk[x, y];
				if (tile.WallType == 0)
				{
					tile.WallType = WallID.BlueDungeon;
					ctx.Chunk.SetTileWithoutDirty(x, y, tile);
				}
			}
		}
	}
}
