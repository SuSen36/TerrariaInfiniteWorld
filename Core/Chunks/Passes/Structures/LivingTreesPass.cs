using System;
using System.Collections.Generic;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;

/// <summary>
/// 生命树放置器。负责"在哪里放"（概率、群系、地表检查），
/// 结构本身由 LivingTreeStructure 构建。
/// 对应原版: WorldGen.cs Line 20435 的放置逻辑部分
/// </summary>
public sealed class LivingTreesPass : StructurePass
{
	private static readonly LivingTreeStructure _structure = new();
	private const int SearchRadius = 3;

	private readonly int _regionalVersion;
	internal bool UsesRegionalTerrain => _regionalVersion > 0;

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
		if (_regionalVersion > 0) ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyStructureBatch(ctx, _regionalVersion);
		else ApplyLegacy(ctx);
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
