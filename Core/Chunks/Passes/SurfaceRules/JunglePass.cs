using TerrariaInfiniteWorld.Core.Biomes;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>
/// 群系 Pass: vanilla "JunglePass" (order #10)。
/// 丛林群系生成：泥土→泥块，草地→丛林草地，墙壁→丛林墙壁。
/// 参考 SRC/1.4.4.9/Terraria.GameContent.Biomes/JunglePass.cs。
/// 原版 JunglePass 使用 TileRunner 放置泥块和丛林隧道。
/// 此实现按列扫描，通过 BiomeRegionMap 判断群系，通过 BiomeData 替换表替换图格。
/// </summary>
public sealed class JunglePass : BiomePass
{
	public JunglePass() : base("JunglePass", BiomeType.Jungle, 2.0)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		BiomeData biome = BiomeRegistry.Get(BiomeType.Jungle);
		int w = ctx.Geometry.Width;
		int h = ctx.Geometry.Height;

		for (int x = 0; x < w; x++)
		{
			long globalX = ctx.GlobalX(x);
			if (ctx.BiomeRegionMap.GetBiome(globalX) != BiomeType.Jungle)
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
