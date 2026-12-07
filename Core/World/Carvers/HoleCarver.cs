using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World.Carvers;

/// <summary>
/// 2D 小型空洞雕刻器。对应 Minecraft CanyonWorldCarver 的简化 2D 版本。
///
/// MC 的 CanyonWorldCarver 生成 3D 峡谷裂缝。
/// 本类生成 2D 小空洞（类似原版 WorldGen 的 Small Holes pass）。
///
/// 算法：在 Chunk 内随机位置生成圆形空洞，模拟原版"小洞"。
///
/// 对应 MC: net.minecraft.world.level.levelgen.carver.CanyonWorldCarver
/// </summary>
public sealed class HoleCarver : ICarver
{
	private readonly CarverConfig _config;
	private readonly int _seed;

	public HoleCarver(CarverConfig config, int seed)
	{
		_config = config;
		_seed = seed;
	}

	public bool IsStartChunk(ChunkGenContext ctx)
	{
		// 小洞密度更高
		long chunkIndex = ctx.Coord.X;
		double hash = ctx.HashRange(chunkIndex, _seed, 0, 1000) / 1000.0;
		return hash < _config.Probability;
	}

	public bool CanReplaceTile(ChunkGenContext ctx, int localX, int y)
	{
		TileSnapshot tile = ctx.Chunk[localX, y];
		if (!tile.HasTile) return false;

		ushort type = tile.TileType;
		return type == TileID.Stone || type == TileID.Dirt || type == TileID.Mud
			|| type == TileID.ClayBlock || type == TileID.Silt || type == TileID.Slush;
	}

	public void Carve(ChunkGenContext ctx)
	{
		long chunkStartX = ctx.ChunkStartX;
		int width = ctx.Geometry.Width;
		int surfaceY = ctx.SurfaceYInt[0];

		// 对应 MC CanyonWorldCarver: 生成多个峡谷
		int holeCount = ctx.HashRange(ctx.Coord.X, _seed + 2, 3, 12);

		for (int h = 0; h < holeCount; h++)
		{
			int salt = _seed + 200 + h * 17;

			// 随机位置
			int localX = ctx.HashRange(ctx.Coord.X, salt, 2, width - 2);
			int y = ctx.HashRange(ctx.Coord.X, salt + 1, _config.MinY, _config.MaxY);

			// 随机半径
			int radius = ctx.HashRange(ctx.Coord.X, salt + 2, 1, (int)_config.HorizontalRadius + 1);

			// 雕刻圆形空洞
			for (int dx = -radius; dx <= radius; dx++)
			{
				for (int dy = -radius; dy <= radius; dy++)
				{
					int tx = localX + dx;
					int ty = y + dy;

					if (tx < 0 || tx >= width || ty < 0 || ty >= ctx.Geometry.Height)
						continue;

					if (dx * dx + dy * dy > radius * radius)
						continue;

					if (CanReplaceTile(ctx, tx, ty))
					{
						ctx.SetTile(tx, ty, new TileSnapshot());
					}
				}
			}
		}
	}
}