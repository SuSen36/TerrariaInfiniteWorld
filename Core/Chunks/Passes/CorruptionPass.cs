using TerrariaInfiniteWorld.Core.Biomes;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// Placeholder Pass: vanilla "Corruption" (order #22).
/// 腐化群系生成：草地→腐化草地，石头→暗影石，沙子→黑沙，冰→腐化冰。
/// 参考 SRC/1.4.4.9/Terraria/WorldGen.cs line 9991。
/// 原版 Corruption pass 使用随机 Chasm 生成器放置腐化裂隙。
/// 此实现按列扫描，通过 BiomeRegionMap 判断群系，通过 BiomeData 替换表替换图格。
/// </summary>
public sealed class CorruptionPass : BiomePass
{
	public CorruptionPass() : base("Corruption", BiomeType.Corruption, 2.0)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		BiomeData biome = BiomeRegistry.Get(BiomeType.Corruption);
		int w = ctx.Geometry.Width;
		int h = ctx.Geometry.Height;

		for (int x = 0; x < w; x++)
		{
			long globalX = ctx.GlobalX(x);
			if (ctx.BiomeRegionMap.GetBiome(globalX) != BiomeType.Corruption)
				continue;

			int surfaceY = ctx.SurfaceYInt[x];
			int rockLayerY = ctx.RockLayerY[x];

			for (int y = 0; y < h; y++)
			{
				int globalY = ctx.GlobalY(y);

				// 标记群系
				ctx.BiomeMap[x, y] = BiomeType.Corruption;

				TileSnapshot tile = ctx.Chunk[x, y];
				bool modified = false;

				// 地表替换（仅地表行）
				if (globalY == surfaceY)
				{
					if (tile.HasTile && biome.SurfaceTileReplacements.TryGetValue(tile.TileType, out ushort surfTile))
					{
						tile.TileType = surfTile;
						modified = true;
					}
				}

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
