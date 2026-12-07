using System;
using System.Collections.Generic;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;

/// <summary>
/// 空岛房屋的「跨 Chunk 邻居回放」Pass。
/// 【一体化说明】房屋构建逻辑已并入 FloatingIslandStructure.BuildHouse(...)，
/// 本类不再引用独立的 FloatingIslandHouseStructure。
///
/// 职责划分：
///   - FloatingIslandsPass：origin Chunk 内「云体 + 房屋」一并在 PlaceLocalOrigin 里建造，
///      同时对 2D (dx,dy) 未生成邻居 Chunk 做确定性回推，在邻居 Chunk 内直接写入
///      空岛云体 + 房屋，解决生成顺序依赖。
///   - 本 Pass：三个来源并集，把缺失的房屋补上：
///       ① 当前 Chunk 自 Chunk 缓存的 origins
///       ② 全局 OriginRegistry 中已注册的邻居 origins（InjectCrossChunkStructures
///          只回放 IStructure.Build=云体，不回放房屋，所以这里补房屋）
///       ③ 对 2D (dx,dy) ±SearchRadius 内的源 Chunk 做与 FloatingIslandsPass 同公式的确定性回推，
///          把「源 Chunk 尚未生成、导致 ①② 找不到 origin」场景的房屋补上
/// 语义对齐原版 WorldGen 的 "Floating Island Houses" Pass (Line 13277-13287)：
///   非 IsSkyLake 的空岛 origin → 100% 生成对应房屋。
/// </summary>
public sealed class FloatingIslandHousesPass : ChunkGenPass
{
	private static readonly FloatingIslandStructure _structure = new();
	private const int SearchRadius = 3;

	public FloatingIslandHousesPass() : base("Floating Island Houses", 1.0f,
		PassCategory.SurfaceDecoration, PassReadScope.GlobalLogicalWorld,
		PassWriteScope.CrossChunkDirectWrite, PassRandomMode.CoordinateSeeded)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		int w = ctx.Geometry.Width;
		int h = ctx.Geometry.Height;
		long chunkMinX = ctx.ChunkStartX;
		long chunkMaxX = chunkMinX + w;
		int chunkY = ctx.ChunkStartY;
		double worldSurface = ctx.WorldSurfaceBase;

		var handled = new HashSet<(long, int)>();

		// ---------------- Channel ①/②: 自 Chunk + OriginRegistry 已有 origin ----------------
		List<StructureOrigin>? origins = null;

		foreach (var origin in ctx.Chunk.StructureOrigins)
		{
			if (origin.Type != StructureType.FloatingIsland || origin.IsSkyLake)
				continue;
			if (!origin.IntersectsX(chunkMinX, w))
				continue;
			(origins ??= new List<StructureOrigin>()).Add(origin);
		}

		foreach (var origin in ctx.OriginRegistry.FindIntersecting(chunkMinX, w, SearchRadius))
		{
			if (origin.Type != StructureType.FloatingIsland || origin.IsSkyLake)
				continue;
			bool already = false;
			if (origins != null)
			{
				foreach (var existing in origins)
				{
					if (existing.OriginX == origin.OriginX && existing.OriginY == origin.OriginY)
					{
						already = true;
						break;
					}
				}
			}
			if (already)
				continue;
			(origins ??= new List<StructureOrigin>()).Add(origin);
		}

		if (origins != null)
		{
			foreach (var origin in origins)
			{
				long minX = origin.GlobalXStart;
				long maxX = origin.GlobalXEnd;
				long placeMin = minX < chunkMinX ? chunkMinX : minX;
				long placeMax = maxX > chunkMaxX ? chunkMaxX : maxX;
				if (placeMin >= placeMax)
					continue;
				_structure.BuildHouse(ctx, origin.OriginX, origin.OriginY, origin.SeedHash, placeMin, placeMax, origin.IslandStyle);
				handled.Add((origin.OriginX, origin.OriginY));
			}
		}

		// ---------------- Channel ③: 2D (dx,dy) 确定性源 Chunk 回推（未生成邻居，不依赖 OriginRegistry） ----------------
		for (int dx = -SearchRadius; dx <= SearchRadius; dx++)
		{
			for (int dy = -SearchRadius; dy <= SearchRadius; dy++)
			{
				if (dx == 0 && dy == 0)
					continue;

				long sourceChunkX = chunkMinX + dx * w;
				int  sourceChunkY = chunkY    + dy * h;
				int salt = 2101;

				if (ctx.Hash(sourceChunkX, 2100) % 5 != 0)
					continue;

				if ((double)(sourceChunkY + h) > worldSurface + 50.0)
					continue;

				int centerX = ctx.HashRange(sourceChunkX, salt++, 50, w - 50);
				long globalCenterX = sourceChunkX + centerX;

				int surfaceTileY = ctx.TerrainProfile.GetSurfaceYInt(globalCenterX);
				if (surfaceTileY < 0)
					surfaceTileY = (int)worldSurface;

				int minY = 90;
				int maxY = Math.Max(minY + 1, surfaceTileY - 100);
				int capY = (int)worldSurface - 50;
				if (maxY > capY)
					maxY = capY;
				if (minY >= maxY)
					continue;

				int islandY = ctx.HashRange(sourceChunkX, salt++, minY, maxY);

				bool isSkyLake = ctx.Hash(sourceChunkX, salt++) % 6 == 0;
				if (isSkyLake)
					continue;
				int islandStyle = (int)(ctx.Hash(sourceChunkX, salt++) % 4);

				long bboxMinX = globalCenterX - 150;
				long bboxMaxX = globalCenterX + 150;
				int  bboxMinY = islandY    - 150;
				int  bboxMaxY = islandY    + 150;
				if (bboxMaxX <= chunkMinX || bboxMinX >= chunkMaxX)
					continue;
				if (bboxMaxY <= chunkY    || bboxMinY >= chunkY + h)
					continue;

				if (handled.Contains((globalCenterX, islandY)))
					continue;

				long placeMin = bboxMinX < chunkMinX ? chunkMinX : bboxMinX;
				long placeMax = bboxMaxX > chunkMaxX ? chunkMaxX : bboxMaxX;
				if (placeMin >= placeMax)
					continue;
				_structure.BuildHouse(ctx, globalCenterX, islandY, 2100, placeMin, placeMax, islandStyle);
			}
		}
	}
}
