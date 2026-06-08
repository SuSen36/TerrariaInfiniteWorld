using System;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// 洞穴 Pass：使用多种算法雕刻洞穴。
/// 参考 TerraCraft generateCaves，包含 3 种洞穴算法：
///   1. 全域 Perlin 洞穴（_makeCavePerlin）— 2D 噪声场产生细密孔洞网络
///   2. 水平 Perlin 隧道（_makeCaveHorizontal）— 3 段式 Perlin 产生粗细变化的水平隧道
///   3. 随机方向洞穴（_makeCaveRandomDirection）— Worm/Runner 式蜿蜒洞穴
/// 在地形填充和群系结算之后执行，避免洞穴被群系替换覆盖。
/// </summary>
public sealed class CavePass : ChunkGenPass
{
	private readonly int _seed;
	private readonly int _maxTilesY;
	private readonly double _worldSurfaceBase;

	// --- 水平隧道参数（参考 TerraCraft _makeCaveHorizontal）---
	// 主体隧道：密度 120（每 chunk 约 120 条），Y 范围 30~250，半径 10~13
	private const int HorizontalMainDensity = 120;
	private const int HorizontalMainYMin = 30;
	private const int HorizontalMainYMax = 250;
	private const int HorizontalMainRadiusMin = 10;
	private const int HorizontalMainRadiusMax = 13;

	// 大型隧道：密度 26，Y 范围 100~250，半径 13~15
	private const int HorizontalLargeDensity = 26;
	private const int HorizontalLargeYMin = 100;
	private const int HorizontalLargeYMax = 250;
	private const int HorizontalLargeRadiusMin = 13;
	private const int HorizontalLargeRadiusMax = 15;

	// 3 段式 Perlin 参数
	// 主体: scaleX=0.01, octaves=8, persistence=0.5, amplitude=60
	private const double BodyScaleX = 0.01;
	private const int BodyOctaves = 8;
	private const double BodyPersistence = 0.5;
	private const double BodyAmplitude = 60.0;
	// 顶部收缩: scaleX=0.15, amplitude=10
	private const double TopScaleX = 0.15;
	private const double TopAmplitude = 10.0;
	// 底部收缩: scaleX=0.30, amplitude=2
	private const double BottomScaleX = 0.30;
	private const double BottomAmplitude = 2.0;

	public CavePass(int seed, int maxTilesY, double worldSurfaceBase) : base("Cave", 100.0)
	{
		_seed = seed;
		_maxTilesY = maxTilesY;
		_worldSurfaceBase = worldSurfaceBase;
	}

	public override void Apply(ChunkGenContext ctx)
	{
		int width = ctx.Geometry.Width;
		int height = ctx.Geometry.Height;

		// 阶段1：全域 Perlin 洞穴（_makeCavePerlin）
		GeneratePerlinCaves(ctx);

		// 阶段2：水平 Perlin 隧道（_makeCaveHorizontal）
		GenerateHorizontalTunnels(ctx);

		// 阶段3：随机方向洞穴（_makeCaveRandomDirection）
		GenerateRandomDirectionCaves(ctx);
	}

	// ============================================================
	// 阶段1：全域 Perlin 洞穴（参考 TerraCraft _makeCavePerlin）
	// ============================================================

	/// <summary>
	/// 使用 2D Perlin 噪声场雕刻遍布整个区块的细小孔洞网络。
	/// TerraCraft 参数：scaleX=0.03125, scaleY=0.041, caveRate 阈值 0.41
	/// 地表附近 fadeIn（避免破坏地表），地底 fadeOut（避免过深）。
	/// </summary>
	private void GeneratePerlinCaves(ChunkGenContext ctx)
	{
		int width = ctx.Geometry.Width;
		int height = ctx.Geometry.Height;

		for (int x = 0; x < width; x++)
		{
			long globalX = ctx.GlobalX(x);
			int surfaceYInt = ctx.SurfaceYInt[x];

			for (int y = 0; y < height; y++)
			{
				int globalY = ctx.GlobalY(y);

				// 只雕刻地表以下一定深度
				if (globalY < surfaceYInt + 10)
					continue;

				// 不雕刻地狱区域（熔岩线以下）
				if (globalY >= ctx.LavaLine)
					continue;

				double noise = Perlin2D(globalX * 0.03125, globalY * 0.041, _seed);
				double value = noise * 0.5 + 0.5; // 映射到 [0, 1]

				// 阈值 0.41 以下为洞穴（参考 TerraCraft _makeCavePerlin）
				if (value < 0.41)
				{
					TileSnapshot tile = ctx.Chunk[x, y];
					tile.HasTile = false;
					tile.TileType = 0;
					tile.FrameX = 0;
					tile.FrameY = 0;
					ctx.Chunk.SetTileWithoutDirty(x, y, tile);
				}
			}
		}
	}

	// ============================================================
	// 阶段2：水平 Perlin 隧道（参考 TerraCraft _makeCaveHorizontal）
	// ============================================================

	/// <summary>
	/// 使用 3 段式 1D Perlin 噪声生成水平隧道。
	/// 
	/// 算法核心（TerraCraft ChunkGenerator.lua _makeCaveHorizontal）：
	///   对每条隧道：
	///     1. 用 Perlin1D(scaleX=0.01, octaves=8) 计算隧道中心线的 Y 偏移曲线
	///        → 产生随 X 起伏的天然隧道走向
	///     2. 隧道半径 = baseRadius - topTaper - bottomTaper
	///        - topTaper: Perlin1D(scaleX=0.15) * 10 → 顶部收缩
	///        - bottomTaper: Perlin1D(scaleX=0.30) * 2 → 底部收缩
	///     3. 在隧道中心线上下半径范围内挖空图格
	///
	///   分两轮执行：
	///     - 主体隧道：密度高(120)，半径较小(10-13)，分布浅(30-250)
	///     - 大型隧道：密度低(26)，半径较大(13-15)，分布深(100-250)
	/// </summary>
	private void GenerateHorizontalTunnels(ChunkGenContext ctx)
	{
		int width = ctx.Geometry.Width;
		int height = ctx.Geometry.Height;

		// 第一轮：主体水平隧道
		GenerateHorizontalTunnelBatch(ctx,
			HorizontalMainDensity, HorizontalMainYMin, HorizontalMainYMax,
			HorizontalMainRadiusMin, HorizontalMainRadiusMax, 0);

		// 第二轮：大型水平隧道
		GenerateHorizontalTunnelBatch(ctx,
			HorizontalLargeDensity, HorizontalLargeYMin, HorizontalLargeYMax,
			HorizontalLargeRadiusMin, HorizontalLargeRadiusMax, 1000);
	}

	/// <summary>
	/// 生成一批水平隧道。每条隧道由确定性哈希决定其参数，
	/// 然后用 3 段式 Perlin 噪声计算实际形状并挖空。
	/// </summary>
	private void GenerateHorizontalTunnelBatch(ChunkGenContext ctx, int density,
		int yMin, int yMax, int radiusMin, int radiusMax, int batchOffset)
	{
		int width = ctx.Geometry.Width;
		int height = ctx.Geometry.Height;

		for (int i = 0; i < density; i++)
		{
			int salt = batchOffset + i;

			// 确定性哈希决定隧道参数
			long hashInput = ctx.Coord.X * 100000L + i;
			// 隧道在 chunk 内的基准 Y 位置（局部坐标空间）
			int baseLocalY = HashRange(hashInput, salt + 100, yMin, height - yMax);
			int radius = HashRange(hashInput, salt + 101, radiusMin, radiusMax + 1);

			// 对该隧道的每一列 X 计算 3 段 Perlin 并挖空
			for (int x = 0; x < width; x++)
			{
				long globalX = ctx.GlobalX(x);
				int surfaceYInt = ctx.SurfaceYInt[x];

				// 主体 Perlin：隧道中心 Y 偏移（octaves 叠加）
				double bodyOffset = Perlin1DOctaves(
					globalX * BodyScaleX, _seed + salt + 200,
					BodyOctaves, BodyPersistence) * BodyAmplitude;

				// 顶部收缩
				double topTaper = Math.Abs(
					Perlin1D(globalX * TopScaleX, _seed + salt + 300)) * TopAmplitude;

				// 底部收缩
				double bottomTaper = Math.Abs(
					Perlin1D(globalX * BottomScaleX, _seed + salt + 400)) * BottomAmplitude;

				// 实际有效半径
				double effectiveRadius = radius - topTaper - bottomTaper;
				if (effectiveRadius < 2.0)
					continue;

				// 隧道中心 Y（全局坐标空间）
				double tunnelCenterY = baseLocalY + ctx.ChunkStartY + bodyOffset;

				// 在隧道半径范围内挖空
				int minY = Math.Max(0, (int)(tunnelCenterY - effectiveRadius) - ctx.ChunkStartY);
				int maxY = Math.Min(height - 1, (int)(tunnelCenterY + effectiveRadius) - ctx.ChunkStartY);

				for (int y = minY; y <= maxY; y++)
				{
					int globalY = ctx.GlobalY(y);

					// 不破坏地表
					if (globalY < surfaceYInt + 5)
						continue;

					// 不雕刻地狱
					if (globalY >= ctx.LavaLine)
						continue;

					// 椭圆形距离判定（水平隧道是扁椭圆）
					double dy = globalY - tunnelCenterY;
					// 水平方向压缩系数，使隧道呈扁平状
					double normalizedDist = (dy * dy) / (effectiveRadius * effectiveRadius);

					if (normalizedDist < 1.0)
					{
						TileSnapshot tile = ctx.Chunk[x, y];
						// 沙子不挖空（同原版 TileRunner 行为）
						if (tile.TileType == Terraria.ID.TileID.Sand)
							continue;

						tile.HasTile = false;
						tile.TileType = 0;
						tile.FrameX = 0;
						tile.FrameY = 0;
						ctx.Chunk.SetTileWithoutDirty(x, y, tile);
					}
				}
			}
		}
	}

	// ============================================================
	// 阶段3：随机方向洞穴（参考 TerraCraft _makeCaveRandomDirection）
	// ============================================================

	/// <summary>
	/// 使用 Worm/Runner 式随机游走生成蜿蜒洞穴。
	/// 
	/// TerraCraft 算法（_makeCaveRandomDirection）：
	///   - 将 chunk 划分为 4x4 网格（每格 256 单位，对应我们 50x37.5 格）
	///   - 每个网格内随机选一个起点
	///   - 从起点开始随机游走（类似 TileRunner 但方向更自由）
	///   - 仅在 surfaceLine+30 以下生成
	///   - 游走步数和半径由配置决定
	///
	/// 我们适配为 chunk-local 版本：
	///   - 网格大小按比例缩放到 chunk 尺寸
	///   - 每个网格用确定性哈希决定起点和方向
	/// </summary>
	private void GenerateRandomDirectionCaves(ChunkGenContext ctx)
	{
		int width = ctx.Geometry.Width;
		int height = ctx.Geometry.Height;

		// 网格大小：将 chunk 划分为约 4x4 的网格
		int gridW = Math.Max(1, width / 4);
		int gridH = Math.Max(1, height / 4);

		// 每个网格尝试生成一条随机方向洞穴
		for (int gx = 0; gx < 4; gx++)
		{
			for (int gy = 0; gy < 4; gy++)
			{
				int gridIndex = gy * 4 + gx;
				long gridHash = ctx.Coord.X * 5000L + gridIndex;

				// 约一半的网格会生成洞穴（概率控制）
				if (Hash(gridHash, 5000) % 3 != 0)
					continue;

				// 网格内随机起点
				int startX = gx * gridW + HashRange(gridHash, 5001, 0, gridW);
				int startY = gy * gridH + HashRange(gridHash, 5002, 0, gridH);

				int globalY = ctx.GlobalY(startY);
				int surfaceYInt = ctx.SurfaceYInt[Math.Min(startX, width - 1)];

				// 仅在地表以下生成
				if (globalY < surfaceYInt + 30)
					continue;

				// 不在地狱中生成
				if (globalY >= ctx.LavaLine)
					continue;

				// 隧道参数
				int strength = HashRange(gridHash, 5003, 4, 10);
				int steps = HashRange(gridHash, 5004, 15, 60);

				ApplyWormRunner(ctx, startX, startY, strength, steps, gridHash);
			}
		}
	}

	/// <summary>
	/// Worm/Runner 式随机游走洞穴。
	/// 与 TileRunner 类似但方向变化更自由，模拟自然蜿蜒的洞穴。
	/// </summary>
	private void ApplyWormRunner(ChunkGenContext ctx, int startX, int startY,
		int strength, int steps, long hashBase)
	{
		int width = ctx.Geometry.Width;
		int height = ctx.Geometry.Height;

		double x = startX;
		double y = startY;

		// 初始方向：更自由的初始角度（不限制在 [-1,1]）
		double dirX = (Hash(hashBase, 5100) % 21 - 10) * 0.15;
		double dirY = (Hash(hashBase + 1, 5101) % 21 - 10) * 0.15;

		double remainingSteps = steps;

		while (strength > 0.0 && remainingSteps > 0.0)
		{
			double currentRadius = strength * (remainingSteps / steps);
			remainingSteps -= 1.0;

			int minX = Math.Max(0, (int)(x - currentRadius * 0.5));
			int maxX = Math.Min(width - 1, (int)(x + currentRadius * 0.5));
			int minY = Math.Max(0, (int)(y - currentRadius * 0.5));
			int maxY = Math.Min(height - 1, (int)(y + currentRadius * 0.5));

			for (int k = minX; k <= maxX; k++)
			{
				for (int l = minY; l <= maxY; l++)
				{
					long cellHash = ((long)startX << 20) | ((long)startY << 8) | (k * 1000 + l);
					double jitter = 1.0 + (Hash(cellHash, 5120) % 21 - 10) * 0.015;
					if (Math.Abs(k - x) + Math.Abs(l - y) >= currentRadius * 0.5 * jitter)
						continue;

					int globalY = ctx.GlobalY(l);
					int surfaceYInt = ctx.SurfaceYInt[Math.Min(k, width - 1)];

					// 不破坏地表和地狱
					if (globalY < surfaceYInt + 3 || globalY >= ctx.LavaLine)
						continue;

					TileSnapshot tile = ctx.Chunk[k, l];
					if (tile.TileType == Terraria.ID.TileID.Sand)
						continue;

					tile.HasTile = false;
					tile.TileType = 0;
					tile.FrameX = 0;
					tile.FrameY = 0;
					ctx.Chunk.SetTileWithoutDirty(k, l, tile);
				}
			}

			x += dirX;
			y += dirY;

			// 方向随机偏移（比 TileRunner 更剧烈的方向变化）
			dirX += (Hash(hashBase + (int)remainingSteps, 5201) % 21 - 10) * 0.08;
			if (dirX > 1.5) dirX = 1.5;
			if (dirX < -1.5) dirX = -1.5;

			dirY += (Hash(hashBase + (int)remainingSteps + 1, 5202) % 21 - 10) * 0.08;
			if (dirY > 1.5) dirY = 1.5;
			if (dirY < -1.5) dirY = -1.5;
		}
	}

	// ============================================================
	// 噪声工具方法
	// ============================================================

	/// <summary>1D Perlin 噪声（单倍频）</summary>
	private static double Perlin1D(double x, int seed)
	{
		int xi = (int)Math.Floor(x);
		double xf = x - xi;
		double u = xf * xf * (3 - 2 * xf); // 平滑插值

		double a = HashNoise1D(xi, seed);
		double b = HashNoise1D(xi + 1, seed);

		return a + u * (b - a);
	}

	/// <summary>
	/// 多八度 1D Perlin 噪声（分形叠加）。
	/// 参考 TerraCraft 的多 octave Perlin 实现。
	/// 每层 octave 的频率翻倍、振幅乘以 persistence。
	/// </summary>
	private static double Perlin1DOctaves(double x, int seed, int octaves, double persistence)
	{
		double total = 0.0;
		double amplitude = 1.0;
		double frequency = 1.0;
		double maxAmplitude = 0.0;

		for (int i = 0; i < octaves; i++)
		{
			total += Perlin1D(x * frequency, seed + i * 100) * amplitude;
			maxAmplitude += amplitude;
			amplitude *= persistence;
			frequency *= 2.0;
		}

		return total / maxAmplitude; // 归一化到约 [-1, 1]
	}

	/// <summary>2D Perlin 噪声</summary>
	private static double Perlin2D(double x, double y, int seed)
	{
		int xi = (int)Math.Floor(x);
		int yi = (int)Math.Floor(y);
		double xf = x - xi;
		double yf = y - yi;

		double u = xf * xf * (3 - 2 * xf);
		double v = yf * yf * (3 - 2 * yf);

		double aa = HashNoise2D(xi, yi, seed);
		double ba = HashNoise2D(xi + 1, yi, seed);
		double ab = HashNoise2D(xi, yi + 1, seed);
		double bb = HashNoise2D(xi + 1, yi + 1, seed);

		double x1 = aa + u * (ba - aa);
		double x2 = ab + u * (bb - ab);

		return x1 + v * (x2 - x1);
	}

	private static double HashNoise1D(long x, int seed)
	{
		unchecked
		{
			long v = x;
			v ^= (long)seed * 1103515245L;
			v = (v ^ (v >> 30)) * -4658895280553007687L;
			v = (v ^ (v >> 27)) * -7723592293110705685L;
			v ^= v >> 31;
			return ((int)(v & int.MaxValue) / (double)int.MaxValue) * 2.0 - 1.0;
		}
	}

	private static double HashNoise2D(int x, int y, int seed)
	{
		unchecked
		{
			long v = x * 73856093L ^ y * 19349663L;
			v ^= (long)seed * 1103515245L;
			v = (v ^ (v >> 30)) * -4658895280553007687L;
			v = (v ^ (v >> 27)) * -7723592293110705685L;
			v ^= v >> 31;
			return ((int)(v & int.MaxValue) / (double)int.MaxValue) * 2.0 - 1.0;
		}
	}

	private int Hash(long value, int salt)
	{
		unchecked
		{
			long v = value;
			v ^= (long)salt * 1103515245L;
			v ^= _seed * 2147483647L;
			v = (v ^ (v >> 30)) * -4658895280553007687L;
			v = (v ^ (v >> 27)) * -7723592293110705685L;
			v ^= v >> 31;
			return (int)(v & int.MaxValue);
		}
	}

	private int HashRange(long value, int salt, int min, int max)
	{
		if (max <= min) return min;
		return min + Hash(value, salt) % (max - min);
	}
}
