using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.NoiseTerrain;

/// <summary>
/// 当前版本按全局 X 查区域列剖面，保留母本地表与岩层的不同取整方式。
/// </summary>
public sealed class TerrainPass : ChunkGenPass
{
	public TerrainPass()
		: base("Terrain", 449.3721923828125,
			category: PassCategory.TerrainShape,
			readScope: PassReadScope.GlobalLogicalWorld,
			writeScope: PassWriteScope.TargetChunkOnly,
			randomMode: PassRandomMode.DeterministicHashApproximation)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		long chunkStartX = ctx.ChunkStartX;
		int width = ctx.Geometry.Width;

		ctx.TerrainProfile.FillColumnStates(chunkStartX, width, ctx.SurfaceY, ctx.SurfaceYInt, ctx.RockLayerY,
			ctx.Chunk.GeneratorVersion >= ChunkGenerator.VanillaTileWritesVersion);

		// 填充列
		for (int x = 0; x < width; x++)
		{
			FillColumn(ctx, x, ctx.SurfaceY[x], ctx.RockLayerY[x]);
		}

		// 应用 ITerrainModifier 后处理链（对应 MC DensityFunction 组合管线）
		ApplySurfaceModifier(ctx);
	}

	private static void ApplySurfaceModifier(ChunkGenContext ctx)
	{
		ITerrainModifier? modifier = ctx.SurfaceModifier;
		if (modifier == null)
			return;

		int width = ctx.Geometry.Width;
		int height = ctx.Geometry.Height;

		for (int x = 0; x < width; x++)
		{
			long globalX = ctx.GlobalX(x);
			// 对每列的地表高度应用修正器
			// 修正器输出的是偏移量，加到当前地表高度上
			double offset = modifier.Compute(new TerrainContext(globalX, ctx.SurfaceYInt[x]));
			double newSurface = ctx.SurfaceY[x] + offset;
			ctx.SurfaceY[x] = newSurface;
			ctx.SurfaceYInt[x] = ctx.Chunk.GeneratorVersion >= ChunkGenerator.VanillaTileWritesVersion
				? (int)newSurface : (int)Math.Round(newSurface);

			// 重新填充该列（用修正后的地表高度）
			FillColumn(ctx, x, newSurface, ctx.RockLayerY[x]);
		}
	}

	private static void FillColumn(ChunkGenContext ctx, int x, double worldSurface, double rockLayer)
	{
		if (ctx.Chunk.GeneratorVersion >= ChunkGenerator.VanillaTileWritesVersion)
		{
			TileSnapshot[] tiles = ctx.Chunk.GenerationTiles;
			int stride = ctx.Chunk.Width;
			int surface = (int)worldSurface;
			for (int y = 0; y < ctx.Geometry.Height; y++)
			{
				int globalY = ctx.GlobalY(y);
				// 空气格也必须重置 active 与帧，同时保留其余未激活元数据。
				ref TileSnapshot tile = ref tiles[y * stride + x];
				tile.HasTile = globalY >= surface;
				if (tile.HasTile)
					tile.TileType = globalY < rockLayer ? TileID.Dirt : TileID.Stone;
				tile.FrameX = -1;
				tile.FrameY = -1;
			}
		}
		else
		{
			for (int y = 0; y < ctx.Geometry.Height; y++)
			{
				int globalY = ctx.GlobalY(y);
				if (globalY < (int)worldSurface)
					continue;

				bool isStone = globalY >= (int)rockLayer;
				bool isSurface = globalY == (int)worldSurface;

				TileSnapshot tile = new()
				{
					HasTile = true,
					TileType = isSurface ? TileID.Grass : isStone ? TileID.Stone : TileID.Dirt,
					FrameX = -1,
					FrameY = -1
				};

				if (globalY > (int)worldSurface)
					tile.WallType = isStone ? WallID.CaveUnsafe : WallID.DirtUnsafe;

				ctx.Chunk.SetTileWithoutDirty(x, y, tile);
			}
		}
	}

}
