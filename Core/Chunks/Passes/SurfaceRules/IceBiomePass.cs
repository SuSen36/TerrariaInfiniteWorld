using Terraria;
using TerrariaInfiniteWorld.Core.Biomes;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>
/// 群系 Pass: vanilla "Generate Ice Biome" (order #8)。
/// 参考本地 SRC 1.4.4.9 `WorldGen.cs` 中 `AddGenerationPass("Generate Ice Biome")`。
/// 当前仍保留 BiomeData 作为 snow 群系的统一替换承载层，
/// 先对齐原版“雪地有纵向深度范围，不是整列所有 y 都生效”这一点。
/// </summary>
public sealed class IceBiomePass : BiomePass
{
	public IceBiomePass() : base("Generate Ice Biome", BiomeType.Snow, 2.0)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		BiomeData biome = BiomeRegistry.Get(BiomeType.Snow);
		int w = ctx.Geometry.Width;
		int h = ctx.Geometry.Height;
		int maxSnowY = WorldGen.remixWorldGen ? ctx.MaxTilesY - 250 : ctx.LavaLine;
		int maxApplyY = maxSnowY - 140;

		for (int x = 0; x < w; x++)
		{
			long globalX = ctx.GlobalX(x);
			if (ctx.BiomeRegionMap.GetBiome(globalX) != biome.Type)
				continue;

			int rockLayerY = ctx.RockLayerY[x];
			for (int y = 0; y < h; y++)
			{
				int globalY = ctx.GlobalY(y);
				if (globalY > maxApplyY)
				{
					continue;
				}

				ctx.BiomeMap[x, y] = BiomeType.Snow;

				TileSnapshot tile = ctx.Chunk[x, y];
				bool modified = false;
				if (globalY < rockLayerY)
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
				{
					ctx.Chunk.SetTileWithoutDirty(x, y, tile);
				}
			}
		}
	}
}
