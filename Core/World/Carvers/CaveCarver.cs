using System;
using Terraria;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World.Carvers;

/// <summary>
/// 2D 洞穴雕刻器。对应 Minecraft CaveWorldCarver。
///
/// MC 算法（3D）：
///   - 在 Chunk 内随机起点，生成多条 Perlin 蠕虫路径
///   - 随机有 1/4 概率生成"房间"（加宽区域）
///   - 每条路径由多段组成，每段改变方向和厚度
///   - carveEllipsoid() 在路径上雕刻椭球
///
/// 2D 适配算法：
///   - 在 Chunk 内随机起点，生成 hash-based 确定性蠕虫路径
///   - 路径沿 Y 方向延伸，随机转向 +/- 1 格
///   - 每步雕刻以当前点为中心的圆形空洞
///   - 分支概率：每条主路径有概率产生分支
///
/// 对应 MC: net.minecraft.world.level.levelgen.carver.CaveWorldCarver
/// </summary>
public sealed class CaveCarver : ICarver
{
	private readonly CarverConfig _config;
	private readonly int _seed;

	public CaveCarver(CarverConfig config, int seed)
	{
		_config = config;
		_seed = seed;
	}

	public bool IsStartChunk(ChunkGenContext ctx)
	{
		// 对应 MC isStartChunk：随机概率决定
		long chunkIndex = ctx.Coord.X;
		double hash = ctx.HashRange(chunkIndex, _seed, 0, 1000) / 1000.0;
		return hash < _config.Probability;
	}

	public bool CanReplaceTile(ChunkGenContext ctx, int localX, int y)
	{
		// 对应 MC canReplaceBlock：检查 replaceable 集合
		// 只替换石头、泥土、泥沙等天然方块，不替换矿石、沙子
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
		int height = ctx.Geometry.Height;
		int surfaceY = ctx.SurfaceYInt[0];

		// 对应 MC: 分支数量 = random.nextInt(random.nextInt(caveBound) + 1) + 1
		int branchCount = ctx.HashRange(ctx.Coord.X, _seed + 1, 1, _config.BranchCount + 1);

		for (int b = 0; b < branchCount; b++)
		{
			CarveBranch(ctx, chunkStartX, width, surfaceY, b);
		}
	}

	private void CarveBranch(ChunkGenContext ctx, long chunkStartX, int width, int surfaceY, int branchIndex)
	{
		int salt = _seed + 100 + branchIndex * 13;

		// 随机起点：X 在 Chunk 内，Y 在 [minY, maxY] 范围
		int startLocalX = ctx.HashRange(ctx.Coord.X, salt, 0, width);
		int startY = ctx.HashRange(ctx.Coord.X, salt + 1, _config.MinY, _config.MaxY);
		long startGlobalX = chunkStartX + startLocalX;

		// 当前位置
		long currentX = startGlobalX;
		double currentY = startY;

		// 初始方向（向下为主）
		double dirX = 0, dirY = -1;
		double radius = _config.HorizontalRadius;

		// 对应 MC: 分支长度
		int branchLength = ctx.HashRange(ctx.Coord.X, salt + 2, 30, _config.BranchLength);

		// 对应 MC: 1/4 概率生成"房间"（加宽区域）
		bool isRoom = ctx.HashRange(ctx.Coord.X, salt + 3, 0, 4) == 0;
		if (isRoom)
		{
			radius *= 2.0;
			branchLength = ctx.HashRange(ctx.Coord.X, salt + 4, 20, 50);
		}

		int stepsInDirection = 0;
		int maxStepsInDirection = ctx.HashRange(ctx.Coord.X, salt + 5, 3, 12);

		for (int step = 0; step < branchLength; step++)
		{
			// 方向变化：随机微调（对应 MC 的 Perlin 蠕虫方向变化）
			stepsInDirection++;
			if (stepsInDirection >= maxStepsInDirection)
			{
				stepsInDirection = 0;
				maxStepsInDirection = ctx.HashRange(ctx.Coord.X, salt + step + 6, 3, 12);

				// 小角度转向
				double angleChange = (ctx.HashRange(ctx.Coord.X, salt + step + 7, -30, 31)) * Math.PI / 180.0;
				double cos = Math.Cos(angleChange), sin = Math.Sin(angleChange);
				double newDirX = dirX * cos - dirY * sin;
				double newDirY = dirX * sin + dirY * cos;
				dirX = newDirX;
				dirY = newDirY;
			}

			// 移动
			currentX += (long)Math.Round(dirX);
			currentY += dirY;

			// 边界检查
			if (currentY < _config.MinY || currentY > _config.MaxY)
				break;

			// 雕刻当前点周围的空洞
			int localX = (int)(currentX - chunkStartX);
			int cY = (int)Math.Round(currentY);

			// 在范围内雕刻圆形空洞
			int r = (int)Math.Ceiling(radius);
			for (int dx = -r; dx <= r; dx++)
			{
				for (int dy = -r; dy <= r; dy++)
				{
					int tx = localX + dx;
					int ty = cY + dy;

					if (tx < 0 || tx >= width || ty < 0 || ty >= Main.maxTilesY)
						continue;

					// 圆形检查
					if (dx * dx + dy * dy > r * r)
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