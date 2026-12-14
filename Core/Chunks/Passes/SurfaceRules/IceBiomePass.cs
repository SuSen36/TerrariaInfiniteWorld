using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.World;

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
		RegionalTerrain.RegionalSnow snow = ctx.Region.Snow;
		ReadOnlySpan<(int Left, int Right)> tailRowBounds = snow.TailRowBounds;
		int fringe = snow.Fringe;
		int startColumn = ctx.RegionStartX;
		int endColumn = startColumn + ctx.Geometry.Width;
		int firstRow = Math.Max(0, ctx.ChunkStartY);
		int endRow = Math.Min(ctx.GlobalY(ctx.Geometry.Height), fringe + tailRowBounds.Length);
		for (int row = firstRow; row < endRow; row++)
		{
			(int left, int right) = snow.Row(row);
			if (left >= right) (left, right) = (endColumn, startColumn);
			int firstColumn = left;
			int rowEndColumn = right;
			bool isTailRow = row >= fringe;
			if (isTailRow)
			{
				// 尾巴可以越过当前行的雪带和 Snow.Bottom，biome 仍按雪带边界标记。
				(int tailLeft, int tailRight) = tailRowBounds[row - fringe];
				firstColumn = Math.Min(firstColumn, tailLeft);
				rowEndColumn = Math.Max(rowEndColumn, tailRight);
			}

			firstColumn = Math.Max(startColumn, firstColumn);
			rowEndColumn = Math.Min(endColumn, rowEndColumn);
			int y = ctx.LocalY(row);
			for (int column = firstColumn; column < rowEndColumn; column++)
			{
				int x = column - startColumn;
				if (column >= left && column < right) ctx.BiomeMap[x, y] = BiomeType.Snow;
				if (isTailRow && !snow.WritesMaterial(column, row)) continue;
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
}
