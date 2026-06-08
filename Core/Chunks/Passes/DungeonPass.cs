using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Structure Pass: vanilla "Dungeon" (order #24).
/// Minimal placeholder: marks dungeon biome tiles and places blue brick walls
/// in the underground area as a visual indicator. Full dungeon generation is
/// complex and will be implemented later.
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

		for (int x = 0; x < w; x++)
		{
			long globalX = ctx.GlobalX(x);
			if (ctx.BiomeRegionMap.GetBiome(globalX) != BiomeType.Dungeon)
				continue;

			int surfaceY = ctx.SurfaceYInt[x];

			for (int y = 0; y < h; y++)
			{
				int globalY = ctx.GlobalY(y);

				// Only process underground tiles
				if (globalY <= surfaceY)
					continue;

				// Mark biome
				ctx.BiomeMap[x, y] = BiomeType.Dungeon;

				// Place blue brick walls as visual indicator in the rock layer
				if (globalY >= ctx.RockLayerY[x])
				{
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
}
