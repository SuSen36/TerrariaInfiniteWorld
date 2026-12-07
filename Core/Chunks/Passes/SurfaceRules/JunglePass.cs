using TerrariaInfiniteWorld.Core.Biomes;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

public sealed class JunglePass : BiomePass
{
	public JunglePass(bool regional = false) : base("JunglePass", BiomeType.Jungle, 2.0,
		regional ? PassCategory.TerrainShape : PassCategory.BiomeMaterial,
		regional ? PassReadScope.GlobalLogicalWorld : PassReadScope.TargetChunkOnly, PassWriteScope.TargetChunkOnly,
		regional ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		if (ctx.Chunk.GeneratorVersion >= ChunkGenerator.RegionalJungleVersion)
			ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyJungle(ctx);
		else ApplyLegacy(ctx);
	}

	private static void ApplyLegacy(ChunkGenContext ctx)
	{
		BiomeData biome = BiomeRegistry.Get(BiomeType.Jungle);
		int w = ctx.Geometry.Width;
		int h = ctx.Geometry.Height;

		for (int x = 0; x < w; x++)
		{
			long globalX = ctx.GlobalX(x);
			if (ctx.BiomeStream.GetBiome(globalX) != BiomeType.Jungle)
				continue;

			int rockLayerY = ctx.RockLayerY[x];

			for (int y = 0; y < h; y++)
			{
				int globalY = ctx.GlobalY(y);

				// 标记群系
				ctx.BiomeMap[x, y] = BiomeType.Jungle;

				TileSnapshot tile = ctx.Chunk[x, y];
				bool modified = false;

				if (globalY < rockLayerY)
				{
					// 泥土层：替换图格和墙壁
					if (tile.HasTile && biome.DirtLayerTileReplacements.TryGetValue(tile.TileType, out ushort dirtTile))
					{
						tile.TileType = dirtTile;
						modified = true;
					}
					if (biome.DirtLayerWallReplacements.TryGetValue(tile.WallType, out ushort dirtWall))
					{
						tile.WallType = dirtWall;
						modified = true;
					}
				}
				else
				{
					// 岩石层：替换图格和墙壁
					if (tile.HasTile && biome.RockLayerTileReplacements.TryGetValue(tile.TileType, out ushort rockTile))
					{
						tile.TileType = rockTile;
						modified = true;
					}
					if (biome.RockLayerWallReplacements.TryGetValue(tile.WallType, out ushort rockWall))
					{
						tile.WallType = rockWall;
						modified = true;
					}
				}

				if (modified)
					ctx.Chunk.SetTileWithoutDirty(x, y, tile);
			}
		}
	}
}
