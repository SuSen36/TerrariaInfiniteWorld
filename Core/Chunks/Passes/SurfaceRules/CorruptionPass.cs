using System;
using System.Collections.Generic;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>区域生成依据实际丛林草和冰雪边界选址。旧版按群系替换表处理。</summary>
public sealed partial class CorruptionPass : BiomePass
{
	private readonly bool _regional;

	public CorruptionPass() : this(false)
	{
	}

	public CorruptionPass(bool regional) : base("Corruption", BiomeType.Corruption, 2.0,
		category: regional ? PassCategory.TerrainShape : PassCategory.BiomeMaterial,
		readScope: regional ? PassReadScope.GlobalLogicalWorld : PassReadScope.TargetChunkOnly,
		randomMode: regional ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
	{
		_regional = regional;
	}

	public override void Apply(ChunkGenContext ctx)
	{
		RegionalTerrain region = ctx.Region;
		const int version = ChunkGenerator.RegionalCorruptionVersion;
		BatchField layer;
		lock (region.GenerationLock)
		{
			layer = region.GenerationInput(ctx, version);
			if (!layer.Published)
			{
				GenerateCorruption(layer);
				layer.Publish();
			}
		}
		layer.Project(ctx);
		region.ApplyCorruptionSurface(ctx);
	}

	internal static (int JungleLeft, int JungleRight, int IceLeft, int IceRight) FindBiomeBounds(
		IRegionalPassContext input, IEnumerable<ChunkCoord> jungleOwners)
	{
		RegionalTerrain region = input.Region;
		ChunkGeometry geometry = input.Geometry;
		int width = region.Settings.Width;
		int surface = region.WorldLayers.Surface;
		int jungleLeft = width, jungleRight = 0, iceLeft = width, iceRight = 0;
		// 普通世界的丛林草来自 Jungle 留下的泥。蜂蜜世界还会转换普通草地。
		HashSet<ChunkCoord> candidates = new(jungleOwners);
		for (int y = 0; y < surface; y++)
		{
			(int left, int right) = region.Snow.Row(y);
			if (region.Settings.NotTheBees || y >= region.Snow.Fringe) (left, right) = (0, width);
			for (int x = Math.Max(0, left); x < Math.Min(width, right); x += geometry.Width - geometry.GetLocalX(x))
				candidates.Add(geometry.GetChunkCoord(x, y));
		}
		foreach (ChunkCoord owner in candidates)
		{
			int top = geometry.GetChunkStartY(owner);
			if (top >= surface) continue;
			int left = checked((int)geometry.GetChunkStartX(owner));
			int end = Math.Min(width, left + geometry.Width);
			for (int x = left; x < end; x++)
			{
				bool checkJungle = x < jungleLeft || x > jungleRight;
				bool checkIce = x < iceLeft || x > iceRight;
				if (!checkJungle && !checkIce) continue;
				foreach (ref readonly TileSnapshot tile in input.ReadStoneColumn(x, top, surface - top))
				{
					if (!tile.HasTile) continue;
					if (checkJungle && tile.TileType == TileID.JungleGrass)
					{
						jungleLeft = Math.Min(x, jungleLeft);
						jungleRight = Math.Max(x, jungleRight);
						checkJungle = false;
					}
					else if (checkIce && tile.TileType is TileID.SnowBlock or TileID.IceBlock)
					{
						iceLeft = Math.Min(x, iceLeft);
						iceRight = Math.Max(x, iceRight);
						checkIce = false;
					}
					if (!checkJungle && !checkIce) break;
				}
			}
		}
		return (jungleLeft, jungleRight, iceLeft, iceRight);
	}

	private void ApplyLegacy(ChunkGenContext ctx)
	{
		int w = ctx.Geometry.Width;
		int h = ctx.Geometry.Height;

		for (int x = 0; x < w; x++)
		{
			long globalX = ctx.GlobalX(x);
			BiomeType biomeType = ctx.BiomeStream.GetBiome(globalX);
			if (biomeType != BiomeType.Corruption && biomeType != BiomeType.Crimson)
				continue;

			BiomeData biome = BiomeRegistry.Get(biomeType);
			int surfaceY = ctx.SurfaceYInt[x];
			int rockLayerY = ctx.RockLayerY[x];

			for (int y = 0; y < h; y++)
			{
				int globalY = ctx.GlobalY(y);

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
