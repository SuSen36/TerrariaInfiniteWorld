using System;
using System.Collections.Generic;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Features;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;

/// <summary>
/// 丛林神庙放置器。对应原版 "Jungle Temple"（WorldGen.cs L11932-12022 → makeTemple L26739）。
///
/// 三个观察边界只共享实现类型，不合并调度：先建造神庙，随后布置内部，最后展开祭坛。
/// 区域路径分别消费版本 56、76、110 的结果，旧版本在对应边界保留原有的简化算法。
/// 祭坛单格占位与后续展开分离；区域祭坛读取 TempleState，而非扫描图格。
///
/// legacy 为什么不再是"世界唯一"：
///   原版这个 Pass 全世界只跑一次：按 dungeonSide 取反侧、在岩层与 Main.maxTilesY-500 之间
///   随机挑一点（L11941-L11948），要求候选列是丛林草（L11991）才 makeTemple，且带 2M 次重试
///   与失败兜底（L12011-12019）。无限世界既没有"世界宽度"可以按比例定位，也没有"只剩一座"的
///   语义，所以 legacy 把唯一坐标换成**等间距候选锚点**：每 AnchorSpacingTiles（8400 格）有一个候选
///   chunk，锚点列落在丛林群系才生成——候选不等于必然生成。
///   8400 格约等于原版大世界宽度的一半，保证地平线之外才可能撞见下一座，密度观感接近原版。
///
/// legacy 跨 chunk 规则：起源只由锚点 chunk 创建并登记；邻 chunk 一律重放（注册表命中、或按锚点坐标
///   重新推导），所有写入都裁剪到 [chunkMinX, chunkMaxX)，不做跨 chunk 直写。
/// </summary>
public sealed partial class JungleTemplePass : StructurePass
{
	internal enum Observation
	{
		Shell,
		Furnishing,
		Altars
	}

	// 226 = TileID.LihzahrdBrick；87 = WallID.LihzahrdBrickUnsafe；237 = TileID.LihzahrdAltar。
	private const ushort LihzahrdBrickTile = 226;
	private const ushort LihzahrdBrickWall = 87;
	private const ushort LihzahrdAltarTile = 237;

	// 8400 格的候选间距：约等于原版大世界宽度的一半，也保证同一屏内不会出现两座。
	private const int AnchorSpacingTiles = 8400;

	// 结构宽 112 < chunk 宽 200，最多跨进相邻一个 chunk；±3 足够覆盖注册表查询。
	private const int SearchRadiusChunks = 3;

	private const int TempleWidth = 112;
	private const int TempleHeight = 104;
	private const int HalfWidth = TempleWidth / 2;
	private const int ShellThickness = 6;
	private const int CorridorHalfWidth = 2;
	private const int FloorThickness = 2;

	private const int SaltAnchorX = 7100;
	private const int SaltAnchorY = 7101;
	private const int SaltLayout = 7102;
	private const int SaltFloor1 = 7103;
	private const int SaltFloor2 = 7104;
	private const int SaltCorridor = 7105;
	private const int SaltDoor = 7106;

	private readonly Observation _observation;
	private readonly int _regionalVersion;

	public JungleTemplePass() : this(0)
	{
	}

	public JungleTemplePass(int regionalVersion)
		: this(regionalVersion == ChunkGenerator.RegionalTempleVersion ? Observation.Furnishing : Observation.Shell, regionalVersion)
	{
	}

	internal JungleTemplePass(Observation observation, int regionalVersion)
		: base(observation switch
		{
			Observation.Furnishing => "Temple",
			Observation.Altars => "Lihzahrd Altars",
			_ => "Jungle Temple"
		}, StructureType.JungleTemple,
		priority: observation == Observation.Furnishing && regionalVersion <= 0 ? 95 : 90,
		weight: observation == Observation.Altars || (observation == Observation.Furnishing && regionalVersion <= 0) ? 0.5 : 1.5,
		category: observation != Observation.Altars && regionalVersion > 0 ? PassCategory.TerrainShape : PassCategory.StructureAndMacro,
		readScope: observation != Observation.Shell && regionalVersion <= 0 ? PassReadScope.TargetChunkOnly : PassReadScope.GlobalLogicalWorld,
		writeScope: observation == Observation.Shell && regionalVersion <= 0 ? PassWriteScope.CrossChunkDirectWrite : PassWriteScope.TargetChunkOnly,
		randomMode: observation != Observation.Shell && regionalVersion <= 0 ? PassRandomMode.DeterministicHashApproximation : PassRandomMode.CoordinateSeeded)
	{
		_observation = observation;
		_regionalVersion = regionalVersion;
	}

	public override void Apply(ChunkGenContext ctx)
	{
		RegionalTerrain region = ctx.Region;
		if (_observation == Observation.Altars)
		{
			ILateGrowthContext input;
			lock (region.GenerationLock)
			{
				input = (ILateGrowthContext)region.FeatureInput(ctx, _regionalVersion);
				if (!input.Published)
				{
					PlaceAltars(input);
					input.Publish();
				}
			}
			foreach ((int index, TileSnapshot tile) in input.ChangesFor(ctx.RegionOwner))
				ctx.Chunk.SetTileWithoutDirty(index / ctx.Geometry.Height, index % ctx.Geometry.Height, tile);
			input.ProjectWater(ctx);
		}
		else
		{
			int version = _regionalVersion;
			BatchField layer;
			lock (region.GenerationLock)
			{
				layer = region.GenerationInput(ctx, version);
				if (!layer.Published)
				{
					if (version == ChunkGenerator.RegionalJungleTempleVersion) Generate(layer);
					else if (version == ChunkGenerator.RegionalTempleVersion) GenerateTemple(layer);
					else throw new ArgumentOutOfRangeException(nameof(version));
					layer.Publish();
				}
			}
			layer.Project(ctx);
			region.ProjectStructures(ctx, version);
		}
	}

	internal static void PlaceAltars(ILateGrowthContext input)
	{
		input.PrepareCoastalFraming();
		GlobalTilePosition altar = input.Region.TempleState?.Altar ?? throw new InvalidOperationException("Missing Jungle Temple altar origin.");
		int left = ChunkGeometry.FloorMod(altar.X, input.Region.Settings.Width);
		for (int dx = 0; dx < 3; dx++)
		{
			for (int dy = 0; dy < 2; dy++)
			{
				ref TileSnapshot tile = ref input.Cell(left + dx, altar.Y + dy, true);
				tile.HasTile = true;
				tile.TileType = LihzahrdAltarTile;
				tile.FrameX = (short)(dx * 18);
				tile.FrameY = (short)(dy * 18);
			}
			ref TileSnapshot support = ref input.Cell(left + dx, altar.Y + 2, true);
			support.HasTile = true;
			support.Slope = 0;
			support.HalfBlock = false;
			support.TileType = LihzahrdBrickTile;
		}
		for (int dx = 0; dx < 3; dx++)
		for (int dy = 0; dy < 2; dy++) input.FrameDecorationSquare(left + dx, altar.Y + dy);
	}

	private void ApplyLegacy(ChunkGenContext ctx)
	{
		int w = ctx.Geometry.Width;
		var handled = new HashSet<(long X, int Y)>();

		long spacing = SpacingChunks(w);
		long baseSlot = FloorDiv(ctx.Coord.X, spacing) * spacing;

		// 归属判定：只有锚点 chunk 自己创建起源。先做这一步，是为了让 OriginRegistry 里
		// "这座神庙在哪"始终只有一个事实来源，邻居无论谁先生成都只能读它、不能改写它。
		for (int d = -1; d <= 1; d++)
		{
			long slot = baseSlot + d * spacing;
			if (slot != ctx.Coord.X)
				continue;
			if (!TryResolveAnchor(ctx, slot, out long anchorX, out int anchorY, out int layoutSeed))
				continue;
			handled.Add((anchorX, anchorY));
			PlaceAsOrigin(ctx, anchorX, anchorY, TempleWidth, TempleHeight, layoutSeed, BuildTemple);
		}

		// 邻居先于本 chunk 生成时，起源已经在注册表里：直接重放注册表事实，
		// 不要再叠加一份本地推导，否则同一座神庙会被写两遍引用。
		foreach (var origin in ctx.OriginRegistry.FindIntersecting(ctx.ChunkStartX, w, SearchRadiusChunks))
		{
			if (origin.Type != StructureType.JungleTemple)
				continue;
			if (!handled.Add((origin.OriginX, origin.OriginY)))
				continue;
			PlaceFromOrigin(ctx, origin, BuildTemple);
		}

		// 邻居还没生成时注册表是空的，就在这里用同样的锚点规则重新推导：结果逐位相同，
		// 因此生成顺序不影响拼缝。重放只走 PlaceFromOrigin（内部按 X 裁剪），不新建起源。
		for (int d = -1; d <= 1; d++)
		{
			long slot = baseSlot + d * spacing;
			if (slot == ctx.Coord.X)
				continue;
			if (!TryResolveAnchor(ctx, slot, out long anchorX, out int anchorY, out int layoutSeed))
				continue;
			if (handled.Contains((anchorX, anchorY)))
				continue;
			// 结构 X 区间完全不碰本 chunk 时省掉整块遍历：宽度 112 远小于 8400，最多只有一个邻锚点命中。
			if (anchorX - HalfWidth >= ctx.ChunkStartX + w || anchorX + HalfWidth <= ctx.ChunkStartX)
				continue;
			var replay = new StructureOrigin(StructureType.JungleTemple, anchorX, anchorY,
				TempleWidth, TempleHeight, layoutSeed);
			PlaceFromOrigin(ctx, replay, BuildTemple);
		}
	}

	/// <summary>
	/// 由锚点 chunk 索引推导这座神庙的起源。只读世界级服务（群系带 / 列剖面 / 哈希），
	/// 不读当前 chunk 的图格，因此在任何 chunk 里调用都得到同一组数值。
	/// </summary>
	private static bool TryResolveAnchor(ChunkGenContext ctx, long anchorChunkIndex,
		out long originX, out int originY, out int layoutSeed)
	{
		originX = 0;
		originY = 0;
		layoutSeed = 0;

		int w = ctx.Geometry.Width;
		int margin = HalfWidth + 8;
		if (w <= margin * 2)
			return false;

		long anchorChunkStartX = anchorChunkIndex * w;

		// 锚点列在锚点 chunk 内随机，但留半边宽度的边距，让"归属 chunk"和"结构主体所在 chunk"
		// 尽量重合；这样登记起源的 chunk 必然是真正承载结构的那个。
		originX = anchorChunkStartX + ctx.HashRange(anchorChunkStartX, SaltAnchorX, margin, w - margin);

		// 原版要求候选列是丛林草（L11991）。无限世界没有已生成的图格可比，改用群系带判断：
		// 只有丛林锚点才长神庙，其余锚点作废——这就是"候选锚点，不保证有神庙"。
		if (ctx.BiomeStream.GetBiome(originX) != BiomeType.Jungle)
			return false;

		// 沿用原版埋深层次（岩层 → maxTilesY 上方，L11941-L11947），但用列剖面服务取岩层高度，
		// 这样脱离当前 chunk 也能算出同一个 Y。
		int minY = ctx.TerrainProfile.GetRockLayerYInt(originX) + 40;
		int maxY = ctx.MaxTilesY - 260;
		if (maxY - minY <= TempleHeight)
			return false;

		originY = ctx.HashRange(anchorChunkStartX, SaltAnchorY, minY, maxY - TempleHeight);
		layoutSeed = ctx.Hash(originX, SaltLayout);
		return true;
	}

	/// <summary>
	/// 结构本体：纯方块放置，只依赖 origin（起源坐标 + layoutSeed），
	/// 因此锚点 chunk 与邻 chunk 重放会得到逐格一致的神庙。
	/// </summary>
	private static void BuildTemple(ChunkGenContext ctx, StructureOrigin origin, long chunkMinX, long chunkMaxX)
	{
		long cx = origin.OriginX;
		int top = origin.OriginY;
		int seed = origin.SeedHash;

		long innerMinX = cx - HalfWidth + ShellThickness;
		long innerMaxX = cx + HalfWidth - ShellThickness - 1;
		int innerMinY = top + ShellThickness + 1;
		int innerMaxY = top + TempleHeight - ShellThickness - 2;

		int floor1 = innerMinY + 22 + ctx.HashRange(seed, SaltFloor1, 0, 6);
		int floor2 = floor1 + FloorThickness + 2 + 22 + ctx.HashRange(seed, SaltFloor2, 0, 6);
		long corridorCenter = innerMinX + 6 + ctx.HashRange(seed, SaltCorridor, 0, 12);

		// 外壳：先把整块打满砖再统一掏空。这样神庙不依赖周围地块是否实心，
		// 锚点正好落在洞穴、水袋或空腔里也还是一座完整的建筑。
		for (int dy = 0; dy < TempleHeight; dy++)
		{
			int gy = top + dy;
			for (long gx = cx - HalfWidth; gx <= cx + HalfWidth; gx++)
				PutBrick(ctx, gx, gy, chunkMinX, chunkMaxX);
		}

		// 内部：房间掏空并铺神庙背景墙。楼板行除走廊口外全部封死，形成天然的上下分层，
		// 也避免玩家一步穿层；走廊故意偏一侧，保留原版房间错位的走法。
		for (int gy = innerMinY; gy <= innerMaxY; gy++)
		{
			bool floorRow = gy >= floor1 && gy < floor1 + FloorThickness
				|| gy >= floor2 && gy < floor2 + FloorThickness;
			for (long gx = innerMinX; gx <= innerMaxX; gx++)
			{
				bool inCorridor = Math.Abs(gx - corridorCenter) <= CorridorHalfWidth;
				if (floorRow && !inCorridor)
					PutBrick(ctx, gx, gy, chunkMinX, chunkMaxX);
				else
					CarveRoomCell(ctx, gx, gy, chunkMinX, chunkMaxX);
			}
		}

		// 祭坛摆在最底层房间正中：原版也是最后才生成祭坛房，位置语义保持一致。
		PutAltar(ctx, cx, innerMaxY, chunkMinX, chunkMaxX);

		// legacy 路径未建地表竖井：门洞只凿穿顶层房间侧壁厚度，留 2 宽 4 高入口，不向外延伸通道。
		// 区域版本（RegionalTerrain.JungleTemple.cs:700-813）已实现完整入口通道，不经此段。
		int doorSide = ctx.HashRange(seed, SaltDoor, 0, 2) == 0 ? -1 : 1;
		long doorEdge = doorSide < 0 ? cx - HalfWidth : cx + HalfWidth;
		for (int dy = 10; dy < 14; dy++)
		{
			for (int depth = 0; depth < ShellThickness; depth++)
				CarveRoomCell(ctx, doorEdge - doorSide * depth, top + dy, chunkMinX, chunkMaxX);
		}
	}

	/// <summary>
	/// 全局坐标 → 目标 chunk 局部坐标。越界即丢弃：越界那一格属于别的 chunk，
	/// 由那个 chunk 自己的重放写，这里只负责本 chunk 的切片。
	/// </summary>
	private static bool TryLocal(ChunkGenContext ctx, long globalX, int globalY,
		long chunkMinX, long chunkMaxX, out int localX, out int localY)
	{
		localX = 0;
		localY = 0;
		if (globalX < chunkMinX || globalX >= chunkMaxX)
			return false;
		int ly = ctx.LocalY(globalY);
		if (ly < 0 || ly >= ctx.Geometry.Height)
			return false;
		localX = ctx.LocalX(globalX);
		localY = ly;
		return true;
	}

	private static void PutBrick(ChunkGenContext ctx, long globalX, int globalY, long chunkMinX, long chunkMaxX)
	{
		if (!TryLocal(ctx, globalX, globalY, chunkMinX, chunkMaxX, out int lx, out int ly))
			return;
		var tile = ctx.Chunk[lx, ly];
		tile.HasTile = true;
		tile.TileType = LihzahrdBrickTile;
		tile.WallType = LihzahrdBrickWall;
		// 砖块自带墙：神庙嵌在地下时内侧不会露出泥土墙，省掉后面的补墙 Pass。
		tile.FrameX = 0;
		tile.FrameY = 0;
		tile.LiquidAmount = 0;
		tile.LiquidType = (ushort)LiquidID.Water;
		ctx.Chunk.SetTileWithoutDirty(lx, ly, tile);
	}

	private static void CarveRoomCell(ChunkGenContext ctx, long globalX, int globalY, long chunkMinX, long chunkMaxX)
	{
		if (!TryLocal(ctx, globalX, globalY, chunkMinX, chunkMaxX, out int lx, out int ly))
			return;
		var tile = ctx.Chunk[lx, ly];
		tile.HasTile = false;
		tile.TileType = 0;
		tile.WallType = LihzahrdBrickWall;
		tile.FrameX = 0;
		tile.FrameY = 0;
		// 清空液体：不排掉的话挖到水袋会把整座神庙灌满，房间就失去可读的层次。
		tile.LiquidAmount = 0;
		tile.LiquidType = (ushort)LiquidID.Water;
		ctx.Chunk.SetTileWithoutDirty(lx, ly, tile);
	}

	private static void PutAltar(ChunkGenContext ctx, long globalX, int globalY, long chunkMinX, long chunkMaxX)
	{
		if (!TryLocal(ctx, globalX, globalY, chunkMinX, chunkMaxX, out int lx, out int ly))
			return;
		var tile = ctx.Chunk[lx, ly];
		tile.HasTile = true;
		tile.TileType = LihzahrdAltarTile;
		tile.WallType = LihzahrdBrickWall;
		tile.FrameX = 0;
		tile.FrameY = 0;
		tile.LiquidAmount = 0;
		tile.LiquidType = (ushort)LiquidID.Water;
		ctx.Chunk.SetTileWithoutDirty(lx, ly, tile);
	}

	/// <summary>
	/// 锚点间距换算成 chunk 数。用整数除法而不是常量 42，是为了 geometry 宽度被改过之后
	/// 间距仍然是"约 8400 格"而不是跟着缩水成 42 个 chunk。
	/// </summary>
	private static long SpacingChunks(int chunkWidth)
	{
		long spacing = AnchorSpacingTiles / Math.Max(1, chunkWidth);
		return spacing < 1 ? 1 : spacing;
	}

	/// <summary
	/// 向下取整除法。世界坐标 X 可为负，C# 的 / 向零截断，不修正会把 -1 号 chunk 归到 0 号锚点上。
	/// </summary>
	private static long FloorDiv(long value, long divisor)
	{
		long quotient = value / divisor;
		if (value % divisor != 0 && (value < 0) != (divisor < 0))
			quotient--;
		return quotient;
	}
}
