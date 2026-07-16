using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>
/// 群系 Pass: vanilla "Full Desert" (order #12)。
/// 参考本地 SRC 1.4.4.9 `WorldGen.cs` 中 `AddGenerationPass("Full Desert")`
/// 和 `DesertBiome.Place(...)`：原版会一次性放置地表沙漠和地下沙漠结构。
/// 当前无限世界实现使用确定性的按列近似，恢复出整段沙漠材质与地下沙漠主体轮廓。
/// </summary>
public sealed class FullDesertPass : BiomePass
{
	public FullDesertPass() : base("Full Desert", BiomeType.Desert, 2.0f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		BiomeData biome = BiomeRegistry.Get(BiomeType.Desert);
		int w = ctx.Geometry.Width;
		int h = ctx.Geometry.Height;

		for (int x = 0; x < w; x++)
		{
			long globalX = ctx.GlobalX(x);
			if (ctx.BiomeRegionMap.GetBiome(globalX) != BiomeType.Desert)
				continue;

			BiomeRegion region = ctx.BiomeRegionMap.GetRegion(globalX);
			long regionCenterX = region.StartX + region.Length / 2;
			double halfRegionWidth = Math.Max(1.0, region.Length * 0.5);
			double edgeFactor = Math.Abs(globalX - regionCenterX) / halfRegionWidth;
			if (edgeFactor > 1.0)
				edgeFactor = 1.0;

			double interiorFactor = 1.0 - edgeFactor;
			int surfaceY = ctx.SurfaceYInt[x];
			int rockLayerY = ctx.RockLayerY[x];
			int desertBottomY = rockLayerY + 30 + (int)(interiorFactor * 60.0);
			int chamberTopY = surfaceY + 14 + (int)((1.0 - interiorFactor) * 8.0);
			int chamberBottomY = desertBottomY - 6;
			int chamberCenterY = (chamberTopY + chamberBottomY) / 2;
			int chamberHalfHeight = Math.Max(8, (chamberBottomY - chamberTopY) / 2);
			int chamberHalfWidth = Math.Max(14, Math.Min(region.Length / 4, 70));
			double chamberX = (globalX - regionCenterX) / (double)chamberHalfWidth;

			for (int y = 0; y < h; y++)
			{
				int globalY = ctx.GlobalY(y);
				ctx.BiomeMap[x, y] = BiomeType.Desert;

				TileSnapshot tile = ctx.Chunk[x, y];
				bool modified = false;

				if (globalY == surfaceY && tile.HasTile && biome.SurfaceTileReplacements.TryGetValue(tile.TileType, out ushort surfaceTile))
				{
					tile.TileType = surfaceTile;
					modified = true;
				}

				bool inUndergroundDesert = globalY > surfaceY && globalY <= desertBottomY;
				if (inUndergroundDesert && chamberBottomY > chamberTopY)
				{
					double chamberY = (globalY - chamberCenterY) / (double)chamberHalfHeight;
					bool carveInterior = interiorFactor > 0.2 && chamberX * chamberX + chamberY * chamberY < 1.0;
					if (carveInterior)
					{
						tile = new TileSnapshot
						{
							WallType = globalY < rockLayerY ? WallID.Sandstone : WallID.HardenedSand,
						};
						modified = true;
					}
					else if (globalY < rockLayerY)
					{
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
				}
				else if (globalY < rockLayerY)
				{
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
