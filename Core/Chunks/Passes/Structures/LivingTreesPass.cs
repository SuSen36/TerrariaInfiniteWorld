using System;
using System.Collections.Generic;
using System.Numerics;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;

/// <summary>
/// 生命树放置器。负责"在哪里放"（概率、群系、地表检查），
/// 结构本身由 LivingTreeStructure 构建。
/// 对应原版: WorldGen.cs Line 20435 的放置逻辑部分
/// </summary>
public sealed partial class LivingTreesPass : StructurePass
{
	private static readonly LivingTreeStructure _structure = new();
	private const int SearchRadius = 3;

	private readonly int _regionalVersion;
	internal bool UsesRegionalTerrain => true;

	public LivingTreesPass() : this(0)
	{
	}

	public LivingTreesPass(int regionalVersion) : this(regionalVersion, woodTreeWalls: false)
	{
	}

	public LivingTreesPass(int regionalVersion, bool woodTreeWalls) : base(woodTreeWalls ? "Wood Tree Walls" : "LivingTrees", StructureType.LivingTree, 80, 1.0,
		regionalVersion > 0 ? PassCategory.TerrainShape : PassCategory.StructureAndMacro,
		writeScope: regionalVersion > 0 ? PassWriteScope.TargetChunkOnly : PassWriteScope.CrossChunkDirectWrite)
	{
		_regionalVersion = regionalVersion;
		if (regionalVersion == 0) StructureUtils.RegisterBuilder(StructureType.LivingTree, _structure);
	}

	public override void Apply(ChunkGenContext ctx)
	{
		RegionalTerrain region = ctx.Region;
		PassLayer layer;
		bool walls = _regionalVersion == ChunkGenerator.RegionalWoodTreeWallsVersion;
		lock (region.GenerationLock)
		{
			layer = walls ? (PassLayer)region.FeatureInput(ctx, _regionalVersion) : region.GenerationInput(ctx, _regionalVersion);
			if (!layer.Published)
			{
				if (walls) GenerateWalls(layer);
				else GenerateLivingTrees((BatchField)layer);
				layer.Publish();
			}
		}
		layer.Project(ctx);
		if (!walls) region.ProjectStructures(ctx, _regionalVersion);
	}

	// 母本按类型判断，挖空后保留生命木类型的格子也能支撑树墙。
	internal sealed class WallCandidates(int width, int surface)
	{
		private const int Margin = 25;
		internal readonly SortedDictionary<int, ulong[]> Columns = new();

		internal void Observe(int x, int y)
		{
			for (int col = x - 1; col <= x + 1; col++)
			{
				if (col < Margin || col >= width - Margin || y < Margin - 1 || y > surface) continue;
				if (!Columns.TryGetValue(col, out ulong[]? words))
				{
					words = new ulong[(surface + 63) / 64];
					Columns.Add(col, words);
				}
				int radius = col == x ? 1 : 0;
				int end = Math.Min(surface - 1, y + radius);
				for (int row = Math.Max(Margin, y - radius); row <= end; row++)
					words[row / 64] |= 1UL << (row & 63);
			}
		}
	}

	internal static void GenerateWalls(IRegionalPassContext input)
	{
		// 对角支撑依赖先前写入的墙，列和行都必须保持升序。
		foreach ((int x, ulong[] rows) in input.Region.TreeWalls.Columns)
		for (int word = 0; word < rows.Length; word++)
		for (ulong bits = rows[word]; bits != 0; bits &= bits - 1)
		{
			int y = word * 64 + BitOperations.TrailingZeroCount(bits);
			ref readonly TileSnapshot center = ref input.Cell(x, y);
			if (center.WallType == WallID.LivingWoodUnsafe) continue;
			if (center.TileType != TileID.LivingWood && input.Cell(x - 1, y).TileType != TileID.LivingWood &&
				input.Cell(x + 1, y).TileType != TileID.LivingWood && input.Cell(x, y - 1).TileType != TileID.LivingWood &&
				input.Cell(x, y + 1).TileType != TileID.LivingWood) continue;
			bool enclosed = true;
			for (int col = x - 1; col <= x + 1 && enclosed; col += 2)
			for (int row = y - 1; row <= y + 1 && enclosed; row += 2)
			{
				ref readonly TileSnapshot tile = ref input.Cell(col, row);
				enclosed = tile.TileType == TileID.LivingWood || tile.WallType == WallID.LivingWoodUnsafe;
			}
			if (enclosed) input.Cell(x, y, true).WallType = WallID.LivingWoodUnsafe;
		}
	}

	private void ApplyLegacy(ChunkGenContext ctx)
	{
		int w = ctx.Geometry.Width;
		int h = ctx.Geometry.Height;
		long chunkMinX = ctx.ChunkStartX;
		long chunkMaxX = chunkMinX + w;
		int chunkY = ctx.ChunkStartY;

		var handled = new HashSet<(long, int)>();
		foreach (var existing in ctx.OriginRegistry.FindIntersecting(chunkMinX, w, SearchRadius))
		{
			if (existing.Type != StructureType.LivingTree)
				continue;
			handled.Add((existing.OriginX, existing.OriginY));
		}

		for (int dx = -SearchRadius; dx <= SearchRadius; dx++)
		{
			for (int dy = -SearchRadius; dy <= SearchRadius; dy++)
			{
				long sourceChunkX = chunkMinX + dx * w;
				int  sourceChunkY = chunkY    + dy * h;
				if (dx == 0 && dy == 0)
					PlaceLocalOrigin(ctx, sourceChunkX, sourceChunkY, w, h, chunkMinX, chunkMaxX, chunkY, handled);
				else
					PlaceReplayedNeighborOrigin(ctx, sourceChunkX, sourceChunkY, w, h, chunkMinX, chunkMaxX, chunkY, h, handled);
			}
		}
	}

	private static void PlaceLocalOrigin(ChunkGenContext ctx, long sourceChunkX, int sourceChunkY, int w, int h,
		long chunkMinX, long chunkMaxX, int chunkY, HashSet<(long, int)> handled)
	{
		int salt = 2001;
		long centerOfChunk = sourceChunkX + w / 2;
		if (ctx.BiomeStream.GetBiome(centerOfChunk) != BiomeType.Forest)
			return;

		if (ctx.Hash(sourceChunkX, 2000) % 6 != 0)
			return;

		int centerX = ctx.HashRange(sourceChunkX, salt++, 20, w - 20);
		int surfaceY = ctx.SurfaceYInt[centerX];
		int maxGlobalY = sourceChunkY + h;
		int groundY = surfaceY;
		while (groundY < maxGlobalY - 2)
		{
			int ly = groundY - chunkY;
			if (ly >= 0 && ly < h && ctx.Chunk[centerX, ly].HasTile)
				break;
			groundY++;
		}
		if (groundY > ctx.WorldSurfaceBase || groundY < 50)
			return;
		// Local origin 只在「groundY 真正落在本地 Chunk Y 范围」内才注册（与原 PlaceAsOrigin 语义一致）
		if (groundY < sourceChunkY || groundY >= sourceChunkY + h)
			return;

		for (int ddx = -3; ddx <= 3; ddx++)
		{
			int cx = centerX + ddx;
			int ly = groundY - chunkY;
			if (cx < 0 || cx >= w || ly < 0 || ly >= h || !ctx.Chunk[cx, ly].HasTile)
				return;
		}

		for (int ddx = -20; ddx <= 20; ddx++)
		{
			for (int ddy = -50; ddy <= 20; ddy++)
			{
				int cx = centerX + ddx;
				int cy = groundY + ddy;
				int ly = cy - chunkY;
				if (cx < 0 || cx >= w || ly < 0 || ly >= h)
					continue;
				if (!ctx.Chunk[cx, ly].HasTile)
					continue;
				ushort t = ctx.Chunk[cx, ly].TileType;
				if (t == TileID.Containers || t == TileID.Containers2
					|| t == TileID.Heart
					|| t == TileID.Cloud || t == TileID.RainCloud
					|| t == TileID.Sunplate)
					return;
			}
		}

		long globalCenterX = sourceChunkX + centerX;
		var origin = new StructureOrigin(StructureType.LivingTree, globalCenterX, groundY, 400, 1400, 2000);
		ctx.Chunk.StructureOrigins.Add(origin);
		ctx.OriginRegistry.Register(origin);
		handled.Add((origin.OriginX, origin.OriginY));

		_structure.Build(ctx, origin.OriginX, origin.OriginY, 2000, chunkMinX, chunkMaxX);
	}

	private static void PlaceReplayedNeighborOrigin(ChunkGenContext ctx, long sourceChunkX, int sourceChunkY, int w, int h,
		long chunkMinX, long chunkMaxX, int chunkY, int chunkH, HashSet<(long, int)> handled)
	{
		int salt = 2001;
		long centerOfChunk = sourceChunkX + w / 2;
		if (ctx.BiomeStream.GetBiome(centerOfChunk) != BiomeType.Forest)
			return;

		if (ctx.Hash(sourceChunkX, 2000) % 6 != 0)
			return;

		int localCenterX = ctx.HashRange(sourceChunkX, salt++, 20, w - 20);
		long globalCenterX = sourceChunkX + localCenterX;
		int groundY = ctx.TerrainProfile.GetSurfaceYInt(globalCenterX);
		// 回推不做 tile 冲突检查、不做 tile 实体（宝箱/云/心形灯）冲突检查；只依赖地表高度近似值，
		// 让源 Chunk 真正生成时再由 PlaceLocalOrigin 判定冲突并在必要时不注册 origin（不会删已写入的树残片，
		// 但比整棵树被截成半棵视觉影响小）。

		if (groundY > ctx.WorldSurfaceBase || groundY < 50)
			return;
		// 回推路径：不要求 groundY 落在 sourceChunkY..sourceChunkY+h 范围内（因为 sourceChunkY 只是我们 2D 扫描
		// 的中心 Chunk，真正 origin 应该注册在 groundY 所在的那个 Chunk，由该 Chunk 生成时 PlaceLocalOrigin 去注册）。
		// 本函数只管：若 (globalCenterX, groundY) 生成的树包围盒与当前目标 Chunk 相交，就把相交部分画出来。

		long bboxMinX = globalCenterX - 200;
		long bboxMaxX = globalCenterX + 200;
		int  bboxMinY = groundY       - 400;  // 树冠 + 大量叶团：地表上方 120 行 + 叶团散布
		int  bboxMaxY = groundY       + 1000; // 地下走廊 400-700 行 + 根须下扎 + 侧厅深探
		if (bboxMaxX <= chunkMinX || bboxMinX >= chunkMaxX)
			return;
		if (bboxMaxY <= chunkY    || bboxMinY >= chunkY + chunkH)
			return;

		if (handled.Contains((globalCenterX, groundY)))
			return;

		_structure.Build(ctx, globalCenterX, groundY, 2000, chunkMinX, chunkMaxX);
	}
}
