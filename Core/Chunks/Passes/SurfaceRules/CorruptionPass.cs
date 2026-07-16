using TerrariaInfiniteWorld.Core.Biomes;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>
/// 群系 Pass: vanilla "Corruption" (order #22)。
/// 参考本地 SRC 1.4.4.9 `WorldGen.cs` 中 `AddGenerationPass("Corruption")`：
/// 原版同一个 pass 会根据世界邪恶类型处理腐化或猩红。
/// 当前无限世界实现按列扫描，同时处理 Corruption/Crimson 两种群系，
/// 用 BiomeData 替换表近似原版的材质转换。
/// </summary>
public sealed class CorruptionPass : BiomePass
{
	public CorruptionPass() : base("Corruption", BiomeType.Corruption, 2.0)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		int w = ctx.Geometry.Width;
		int h = ctx.Geometry.Height;

		for (int x = 0; x < w; x++)
		{
			long globalX = ctx.GlobalX(x);
			BiomeType biomeType = ctx.BiomeRegionMap.GetBiome(globalX);
			if (biomeType != BiomeType.Corruption && biomeType != BiomeType.Crimson)
				continue;

			BiomeData biome = BiomeRegistry.Get(biomeType);
			int surfaceY = ctx.SurfaceYInt[x];
			int rockLayerY = ctx.RockLayerY[x];

			for (int y = 0; y < h; y++)
			{
				int globalY = ctx.GlobalY(y);

				// 标记群系
				ctx.BiomeMap[x, y] = biomeType;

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
