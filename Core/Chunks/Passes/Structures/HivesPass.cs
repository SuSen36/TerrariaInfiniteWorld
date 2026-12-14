using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;

/// <summary>
/// 蜂巢。对应原版 WorldGen.cs:12022 的 AddGenerationPass("Hives") 与其调用的
/// HiveBiome / HoneyPatchBiome（Terraria.GameContent.Biomes）。
///
/// 原版形态：撒点次数 = 1 + rand(5n, 8n)（n = maxTilesX / 4200），每次由 HiveBiome
/// 在泥土/丛林草占比 ≥ 75% 的位置凿 rand(2,5) 条隧道，每条隧道由 rand(2,5) 段
/// CreateHiveTunnel 串成；隧道内核是蜂蜜液体 + 蜂巢墙，外壳是蜂巢块；每个端点再凿一个
/// 封死的蜜块（2x2 蜂蜜被蜂巢块包住），最后一个端点做幼虫台；撒点成功后还会在
/// 30..90 格距离上追加 0..4 个蜜块斑块。
///
/// 区域生成在第49项登记蜂巢和幼虫位置。第98项读取当时的地形重建支撑并放置幼虫。
/// 旧版按固定间隔重放蜂巢，在建巢时直接放置幼虫。
/// </summary>
public sealed partial class HivesPass : StructurePass
{
	/// <summary>
	/// 候选点的列间隔。原版撒点数 ≈ 1 + 6.5n（n = 8400/4200 = 2，取 rand(5n,8n) 的均值），
	/// 即大世界约 14 个；蜂巢总数与世界宽度成正比，所以「宽度 / 数量」这个间隔可直接平移到无限世界。
	/// </summary>
	private static readonly int BandSpacing = ComputeBandSpacing();

	/// <summary>
	/// 蜂巢的外接半径：隧道半径上限 21 加漂移，蜜块斑块再向外 90 + 8。
	/// 相邻 chunk 靠它判断某个 band 的蜂巢是否可能压到自己身上。
	/// </summary>
	private const int BboxRadius = 112;

	/// <summary>中心点下沉量：避免蜂巢顶部核心破到岩石层边界上，破坏地下带的分层观感。</summary>
	private const int BandTopMargin = 40;

	/// <summary>离地狱顶的余量：原版隧道在 maxTilesY - 250 处强制终止，再留 50 格缓冲。</summary>
	private const int UnderworldGuard = 300;

	// band 派生的三组随机流盐值：位置 / 深度 / 形态各自独立，改一处不会连带抖动另外两处。
	/// <summary>原版 RandomWorldPoint 的深度跨度：以地表与岩层中点为界的 ±300。</summary>
	private const int DepthSpread = 300;
	private const int SaltCenterX = 4400;
	private const int SaltCenterY = 4401;
	private const int SaltShape = 4402;

	internal enum Observation
	{
		Hive,
		Larva
	}

	private readonly Observation _observation;
	private readonly int _regionalVersion;

	public HivesPass() : this(0)
	{
	}

	public HivesPass(int regionalVersion)
		: this(regionalVersion == ChunkGenerator.RegionalLarvaVersion ? Observation.Larva : Observation.Hive, regionalVersion)
	{
	}

	internal HivesPass(Observation observation, int regionalVersion)
		: base(observation == Observation.Larva ? "Larva" : "Hives",
			observation == Observation.Larva ? StructureType.Custom : StructureType.Hive,
			priority: observation == Observation.Larva ? 60 : 40,
			weight: observation == Observation.Larva ? 0.3 : 1.0,
			category: observation == Observation.Larva ? PassCategory.ResourceAndObject : regionalVersion > 0 ? PassCategory.TerrainShape : PassCategory.StructureAndMacro,
			writeScope: observation == Observation.Hive && regionalVersion <= 0 ? PassWriteScope.CrossChunkDirectWrite : PassWriteScope.TargetChunkOnly,
			randomMode: observation == Observation.Larva && regionalVersion <= 0 ? PassRandomMode.DeterministicHashApproximation : PassRandomMode.CoordinateSeeded)
	{
		_observation = observation;
		_regionalVersion = regionalVersion;
	}

	public override void Apply(ChunkGenContext ctx)
	{
		RegionalTerrain region = ctx.Region;
		int version = _regionalVersion;
		BatchField layer;
		lock (region.GenerationLock)
		{
			layer = region.GenerationInput(ctx, version);
			if (!layer.Published)
			{
				if (version == ChunkGenerator.RegionalHivesVersion) GenerateHives(layer);
				else if (version == ChunkGenerator.RegionalLarvaVersion) PlaceHiveLarvae(layer);
				else throw new ArgumentOutOfRangeException(nameof(version));
				layer.Publish();
			}
		}
		layer.Project(ctx);
		if (_observation != Observation.Larva) region.ProjectStructures(ctx, version);
	}

	private void ApplyLegacy(ChunkGenContext ctx)
	{
		long chunkMinX = ctx.ChunkStartX;
		long chunkMaxX = chunkMinX + ctx.Geometry.Width;

		// 只有外接范围可能压到本 chunk 的 band 才需要重放；间隔 600 时通常只有 0~1 个。
		long firstBand = FloorDiv(chunkMinX - BboxRadius, BandSpacing);
		long lastBand = FloorDiv(chunkMaxX + BboxRadius, BandSpacing);

		for (long band = firstBand; band <= lastBand; band++)
		{
			// 候选点在 band 内抖动：原版是"撒 10000 次随机点，落在丛林的才成功"，
			// 换成一维后由 band 内偏移承担同样的不均匀分布。
			long centerX = band * BandSpacing + ctx.HashRange(band, SaltCenterX, 0, BandSpacing);

			// 原版靠 HiveBiome 内部的泥土/丛林草占比检查把蜂巢限制在丛林；
			// 区块版直接问群系地图，成本更低，且跨 chunk 结果一致。
			if (ctx.BiomeStream.GetBiomeAt(centerX, 0) != BiomeType.Jungle)
				continue;

			int centerY = PickCenterY(ctx, band);
			if (centerY < 0)
				continue;

			CarveHive(ctx, band, centerX, centerY);
		}
	}

	private static int ComputeBandSpacing()
	{
		double n = GenDensity.VanillaLargeMaxTilesX / 4200.0;
		double count = 1.0 + 6.5 * n;
		return Math.Max(1, (int)Math.Round(GenDensity.VanillaLargeMaxTilesX / count));
	}

	private static int PickCenterY(ChunkGenContext ctx, long band)
	{
		// 原版 Hives 的撒点是 RandomWorldPoint((worldSurface + rockLayer) >> 1, 20, 300, 20)，
		// 也就是「地表与岩层的中点 ±300」。这里保持同样的中点与跨度：
		// 用岩层底到地狱顶的整段会把蜂巢系统性地压到岩层以下，与原版观感不符。
		int surfaceBase = (int)ctx.WorldSurfaceBase;
		int rockBase = (int)ctx.RockLayerBase;
		if (surfaceBase <= 0 || rockBase <= surfaceBase)
		{
			return -1;
		}

		int midDepth = (surfaceBase + rockBase) >> 1;
		int minY = Math.Max(1, midDepth - DepthSpread);
		int maxY = Math.Min(ctx.MaxTilesY - 1, midDepth + DepthSpread);
		if (maxY <= minY)
		{
			return -1;
		}

		return ctx.HashRange(band, SaltCenterY, minY, maxY);
	}

	private static void CarveHive(ChunkGenContext ctx, long band, long centerX, int centerY)
	{
		var rng = new BandRandom(ctx.Hash(band, SaltShape));

		// 原版：rand(2,5) 条隧道，每条由 rand(2,5) 段 CreateHiveTunnel 串起来。
		int tunnels = rng.Next(2, 5);
		double x = centerX;
		double y = centerY;

		for (int t = 0; t < tunnels; t++)
		{
			int segments = rng.Next(2, 5);
			for (int s = 0; s < segments; s++)
				CarveTunnel(ctx, ref rng, ref x, ref y);

			// 每个端点都凿一个封死的蜜块：外圈蜂巢块、内圈 2x2 蜂蜜。
			// 这是原版唯一的蜂蜜来源——玩家必须挖开外壳蜂蜜才会流出来。
			PlaceBlockedHoneyCube(ctx, RoundToLong(x), (int)Math.Round(y));
		}

		// 原版只在最后一个端点做幼虫台：3x3 空腔 + 蜂巢地板，
		// 幼虫站的正是这块地板，没有地板幼虫会悬空。
		long standX = RoundToLong(x);
		int standY = (int)Math.Round(y);
		ClearLarvaStand(ctx, standX, standY);
		PlaceLarva(ctx, standX, standY);

		// 原版撒点成功后追加 0..4 个蜜块斑块，位置在蜂巢外 30..90 格。
		int patches = rng.Next(0, 5);
		for (int i = 0; i < patches; i++)
		{
			double angle = rng.NextDouble() * Math.PI * 2.0;
			double distance = 30.0 + rng.NextDouble() * 60.0;
			long patchX = centerX + RoundToLong(Math.Cos(angle) * distance);
			int patchY = centerY + (int)Math.Round(Math.Sin(angle) * distance);
			PlaceHoneyPatch(ctx, patchX, patchY);
		}
	}

	/// <summary>
	/// 单段隧道。原版 CreateHiveTunnel：起始半径 rand(12,21)、步数 rand(10,21)，
	/// 半径每步 ±20% 抖动，速度初始 ±2 且每步叠加 ±0.5 的加速度，因此虫室是弯曲的。
	/// </summary>
	private static void CarveTunnel(ChunkGenContext ctx, ref BandRandom rng, ref double x, ref double y)
	{
		double radiusBase = rng.Next(12, 21);
		double steps = rng.Next(10, 21);
		double radius = radiusBase;

		double vx = rng.Next(-10, 11) * 0.2;
		double vy = rng.Next(-10, 11) * 0.2;

		double px = x;
		double py = y;

		while (radius > 0.0 && steps > 0.0)
		{
			// 原版在接近地狱顶时提前收手，避免把蜂巢凿进灰烬层。
			if (py > ctx.MaxTilesY - 250)
				steps = 0.0;

			radius = radiusBase * (1.0 + rng.Next(-20, 20) * 0.01);
			steps -= 1.0;

			long x0 = (long)Math.Floor(px - radius);
			long x1 = (long)Math.Ceiling(px + radius);
			int y0 = (int)Math.Floor(py - radius);
			int y1 = (int)Math.Ceiling(py + radius);

			for (long gx = x0; gx < x1; gx++)
			{
				for (int gy = y0; gy < y1; gy++)
				{
					double dx = Math.Abs(gx - px);
					double dy = Math.Abs(gy - py);
					double distance = Math.Sqrt(dx * dx + dy * dy);

					// 随机流必须与 chunk 裁剪无关：整块方形无条件抽样，只有落在本 chunk 的格子才落笔。
					// 否则相邻 chunk 的随机序列会错位，接缝两侧的蜂巢形状就对不上。
					double coreJitter = 1.0 + rng.Next(-10, 11) * 0.005;
					if (distance < radiusBase * 0.4 * coreJitter)
					{
						// 内核：蜂巢墙 + 蜂蜜。原版只有 1/3 概率灌满，其余留空腔，
						// 所以蜂巢内部是"蜂窝状"而不是一整池蜂蜜。
						bool filled = rng.Next(3) == 0;
						FillHiveCore(ctx, gx, gy, filled);
					}
					else
					{
						double shellJitter = 1.0 + rng.Next(-10, 11) * 0.005;
						if (distance < radiusBase * 0.75 * shellJitter)
						{
							// 外壳：只有原本不是蜂巢墙的格子才盖成蜂巢块，
							// 这样内核与外壳的边界不会互相覆盖。
							FillHiveShell(ctx, gx, gy);
						}
					}

					double wallJitter = 1.0 + rng.Next(-10, 11) * 0.005;
					if (distance < radiusBase * 0.6 * wallJitter)
						PaintHiveWall(ctx, gx, gy);
				}
			}

			px += vx;
			py += vy;
			// 原版每轮迭代把步数减两次，这里保持同样的收敛速度，否则隧道会长一倍。
			steps -= 1.0;
			vy += rng.Next(-10, 11) * 0.05;
			vx += rng.Next(-10, 11) * 0.05;
		}

		x = px;
		y = py;
	}

	private static void PlaceBlockedHoneyCube(ChunkGenContext ctx, long x, int y)
	{
		// 4x4 方块：内 2x2 是蜂蜜液体，外圈是蜂巢块。
		for (long i = x - 1; i <= x + 2; i++)
		{
			for (int j = y - 1; j <= y + 2; j++)
			{
				if (i >= x && i <= x + 1 && j >= y && j <= y + 1)
					FillHiveCore(ctx, i, j, filled: true);
				else
					FillHiveShell(ctx, i, j);
			}
		}
	}

	private static void ClearLarvaStand(ChunkGenContext ctx, long x, int y)
	{
		// 3 宽 × 3 高：上面三格清空（不动液体，原版 active(false) 也不动），
		// 底下一格铺蜂巢块当作幼虫的地板。
		for (long i = x - 1; i <= x + 1; i++)
		{
			for (int j = y - 2; j <= y + 1; j++)
			{
				if (j == y + 1)
					// 地板必须无条件盖实：FillHiveShell 会因为墙已经是蜂巢墙而跳过，
					// 那样幼虫就会悬在半空。
					SetTileIfInside(ctx, i, j, TileID.Hive);
				else
					ClearTileOnly(ctx, i, j);
			}
		}
	}

	private static void PlaceLarva(ChunkGenContext ctx, long x, int y)
	{
		// 幼虫踩在刚铺的蜂巢地板上（y + 1 是地板，y 就是它站的格子）。
		// 原版把坐标交给 GenVars.larvaX/larvaY 由后续 "Larva" pass 统一落笔；
		// 区块版没有 GenVars，直接在这里落一格，避免蜂巢挖开是空的。
		SetTileIfInside(ctx, x, y, TileID.Larva);
	}

	private static void PlaceHoneyPatch(ChunkGenContext ctx, long centerX, int centerY)
	{
		// 原版 HoneyPatchBiome：半径 8 的蜜块圆盘，中心挖出 4x3 的蜂蜜池，池底铺泥。
		// 这里省略"向下找 80 格实体"的搜索——斑块本身就嵌在岩石层里，天然被实体包住。
		for (long dx = -8; dx <= 8; dx++)
		{
			for (int dy = -8; dy <= 8; dy++)
			{
				if (dx * dx + dy * dy > 64)
					continue;

				double nx = dx / 4.0;
				double ny = dy / 3.0;
				if (nx * nx + ny * ny <= 1.0)
					SetLiquidIfInside(ctx, centerX + dx, centerY + dy, byte.MaxValue);
				else
					SetTileIfInside(ctx, centerX + dx, centerY + dy, TileID.HoneyBlock);
			}
		}
	}

	private static void FillHiveCore(ChunkGenContext ctx, long gx, int gy, bool filled)
	{
		if (!TryGetCell(ctx, gx, gy, out int lx, out int ly))
			return;

		var tile = ctx.Chunk[lx, ly];
		tile.HasTile = false;
		tile.TileType = 0;
		// 原版空腔会带"honey 标记但液体量为 0"的中间态；
		// 区块模型里没有这个中间态，直接按量决定液体种类，避免序列化出量 0 的蜂蜜。
		tile.LiquidAmount = filled ? byte.MaxValue : (byte)0;
		tile.LiquidType = (ushort)(filled ? LiquidID.Honey : LiquidID.Water);
		tile.WallType = WallID.HiveUnsafe;
		tile.Slope = 0;
		tile.HalfBlock = false;
		ctx.Chunk.SetTileWithoutDirty(lx, ly, tile);
	}

	private static void FillHiveShell(ChunkGenContext ctx, long gx, int gy)
	{
		if (!TryGetCell(ctx, gx, gy, out int lx, out int ly))
			return;

		var tile = ctx.Chunk[lx, ly];
		// 已经是蜂巢墙的格子是被内核打穿过的，再盖成实体就把内部空腔填死了。
		if (tile.WallType == WallID.HiveUnsafe)
			return;

		tile.HasTile = true;
		tile.TileType = TileID.Hive;
		tile.LiquidAmount = 0;
		tile.LiquidType = (ushort)LiquidID.Water;
		tile.Slope = 0;
		tile.HalfBlock = false;
		ctx.Chunk.SetTileWithoutDirty(lx, ly, tile);
	}

	private static void PaintHiveWall(ChunkGenContext ctx, long gx, int gy)
	{
		if (!TryGetCell(ctx, gx, gy, out int lx, out int ly))
			return;

		var tile = ctx.Chunk[lx, ly];
		tile.WallType = WallID.HiveUnsafe;
		ctx.Chunk.SetTileWithoutDirty(lx, ly, tile);
	}

	private static void SetTileIfInside(ChunkGenContext ctx, long gx, int gy, ushort tileType)
	{
		if (!TryGetCell(ctx, gx, gy, out int lx, out int ly))
			return;

		var tile = ctx.Chunk[lx, ly];
		tile.HasTile = true;
		tile.TileType = tileType;
		tile.LiquidAmount = 0;
		tile.LiquidType = (ushort)LiquidID.Water;
		tile.Slope = 0;
		tile.HalfBlock = false;
		ctx.Chunk.SetTileWithoutDirty(lx, ly, tile);
	}

	private static void SetLiquidIfInside(ChunkGenContext ctx, long gx, int gy, byte amount)
	{
		if (!TryGetCell(ctx, gx, gy, out int lx, out int ly))
			return;

		var tile = ctx.Chunk[lx, ly];
		tile.HasTile = false;
		tile.TileType = 0;
		tile.LiquidAmount = amount;
		tile.LiquidType = (ushort)(amount > 0 ? LiquidID.Honey : LiquidID.Water);
		tile.Slope = 0;
		tile.HalfBlock = false;
		ctx.Chunk.SetTileWithoutDirty(lx, ly, tile);
	}

	private static void ClearTileOnly(ChunkGenContext ctx, long gx, int gy)
	{
		if (!TryGetCell(ctx, gx, gy, out int lx, out int ly))
			return;

		var tile = ctx.Chunk[lx, ly];
		tile.HasTile = false;
		tile.TileType = 0;
		ctx.Chunk.SetTileWithoutDirty(lx, ly, tile);
	}

	private static bool TryGetCell(ChunkGenContext ctx, long gx, int gy, out int lx, out int ly)
	{
		lx = (int)(gx - ctx.ChunkStartX);
		ly = gy - ctx.ChunkStartY;
		return lx >= 0 && lx < ctx.Geometry.Width && ly >= 0 && ly < ctx.Geometry.Height;
	}

	private static long RoundToLong(double value) => (long)Math.Floor(value + 0.5);

	private static long FloorDiv(long value, long divisor)
	{
		long quotient = value / divisor;
		if (value % divisor != 0 && (value < 0) != (divisor < 0))
			quotient--;
		return quotient;
	}

	/// <summary>
	/// band 内的确定性伪随机流。不用 ctx.HashRange 逐点取值，是因为隧道形态需要
	/// "顺序消费"的随机序列；用 band 索引播种保证同一 band 在任何 chunk 里重放出同一形状。
	/// </summary>
	private struct BandRandom
	{
		private ulong _state;

		public BandRandom(int seed)
		{
			unchecked
			{
				_state = ((ulong)(uint)seed << 32) ^ (uint)seed ^ 0x9E3779B97F4A7C15UL;
				if (_state == 0UL)
					_state = 0x9E3779B97F4A7C15UL;
			}
		}

		public int Next(int maxExclusive) => Next(0, maxExclusive);

		public int Next(int minInclusive, int maxExclusive)
		{
			if (maxExclusive <= minInclusive)
				return minInclusive;
			return minInclusive + (int)(NextUInt() % (uint)(maxExclusive - minInclusive));
		}

		public double NextDouble() => (NextUInt() >> 8) * (1.0 / 16777216.0);

		private uint NextUInt()
		{
			unchecked
			{
				_state ^= _state >> 12;
				_state ^= _state << 25;
				_state ^= _state >> 27;
				return (uint)((_state * 2685821657736338717UL) >> 32);
			}
		}
	}
}
