using Terraria;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;
using TerrariaInfiniteWorld.Core.Biomes;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>
/// 初始建图第17项，按区域的雪带和底缘确定本区块的雪、冰和基础墙。
/// </summary>
public sealed class IceBiomePass : BiomePass
{
	public IceBiomePass(bool regional = false) : base("Generate Ice Biome", BiomeType.Snow, 2.0,
		regional ? PassCategory.TerrainShape : PassCategory.BiomeMaterial,
		regional ? PassReadScope.GlobalLogicalWorld : PassReadScope.TargetChunkOnly,
		PassWriteScope.TargetChunkOnly,
		regional ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		if (ctx.Chunk.GeneratorVersion >= ChunkGenerator.RegionalSnowVersion)
		{
			RegionalTerrain region = ctx.TerrainProfile.RegionAt(ctx.ChunkStartX);
			RegionalTerrain.RegionalSnow snow = region.Snow;
			int start = ChunkGeometry.FloorMod(ctx.ChunkStartX, region.Settings.Width);
			for (int y = 0; y < ctx.Geometry.Height; y++)
			{
				int row = ctx.GlobalY(y);
				for (int x = 0; x < ctx.Geometry.Width; x++)
				{
					int column = start + x;
					if (snow.Contains(column, row)) ctx.BiomeMap[x, y] = BiomeType.Snow;
					if (!snow.WritesMaterial(column, row)) continue;
					TileSnapshot tile = ctx.Chunk[x, y];
					tile.TileType = tile.TileType switch
					{
						TileID.Dirt or TileID.Grass or TileID.CorruptGrass or TileID.ClayBlock or TileID.Sand => TileID.SnowBlock,
						TileID.Stone => TileID.IceBlock,
						_ => tile.TileType
					};
					if (tile.WallType == WallID.DirtUnsafe) tile.WallType = WallID.SnowWallUnsafe;
					ctx.Chunk.SetTileWithoutDirty(x, y, tile);
				}
			}
		}
		else ApplyLegacy(ctx);
	}

	private static void ApplyLegacy(ChunkGenContext ctx)
	{
		BiomeData biome = BiomeRegistry.Get(BiomeType.Snow);
		int w = ctx.Geometry.Width;
		int h = ctx.Geometry.Height;
		int maxSnowY = WorldGen.remixWorldGen ? ctx.MaxTilesY - 250 : ctx.LavaLine;
		int maxApplyY = maxSnowY - 140;

		for (int x = 0; x < w; x++)
		{
			long globalX = ctx.GlobalX(x);
			if (ctx.BiomeStream.GetBiome(globalX) != biome.Type)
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
