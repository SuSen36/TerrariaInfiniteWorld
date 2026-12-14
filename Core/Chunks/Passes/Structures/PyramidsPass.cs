using System.Collections.Generic;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;

/// <summary>
/// 金字塔放置器。负责"在哪里放"（概率、群系、地表检查），
/// 结构本身由 PyramidStructure 构建。
/// </summary>
public sealed partial class PyramidsPass : StructurePass
{
	private const int PyramidWidth = 26;
	private const int SearchRadius = 3;
	private static readonly PyramidStructure _structure = new();

	private readonly int _regionalVersion;
	internal bool UsesRegionalTerrain => true;

	public PyramidsPass() : this(0)
	{
	}

	public PyramidsPass(int regionalVersion) : base("Pyramids", StructureType.Pyramid, 80, 1.0,
		regionalVersion > 0 ? PassCategory.TerrainShape : PassCategory.StructureAndMacro,
		writeScope: regionalVersion > 0 ? PassWriteScope.TargetChunkOnly : PassWriteScope.CrossChunkDirectWrite)
	{
		_regionalVersion = regionalVersion;
		if (regionalVersion == 0) StructureUtils.RegisterBuilder(StructureType.Pyramid, _structure);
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
				GeneratePyramids(layer);
				layer.Publish();
			}
		}
		layer.Project(ctx);
		region.ProjectStructures(ctx, version);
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
			if (existing.Type != StructureType.Pyramid)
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
		long chunkCenterX = sourceChunkX + w / 2;
		if (ctx.BiomeStream.GetBiome(chunkCenterX) != BiomeType.Desert)
			return;

		if (ctx.Hash(sourceChunkX, 3300) % 12 != 0)
			return;

		int centerX = ctx.HashRange(sourceChunkX, 3301, PyramidWidth + 2, w - PyramidWidth - 2);
		long globalCenterX = sourceChunkX + centerX;

		int surfaceY = ctx.SurfaceYInt[centerX];
		int maxGlobalY = sourceChunkY + h;
		int j = surfaceY;
		for (; j < maxGlobalY; j++)
		{
			int localY = j - chunkY;
			if (localY >= 0 && localY < h && ctx.Chunk[centerX, localY].HasTile)
				break;
		}

		// 扫描可能停在 maxGlobalY（本地范围内整列都没有实心块），也可能从 chunk 顶上方起算
		// 而从未进入本地范围；两种情形都没有可用地基，必须先按边界放弃再索引。
		int groundLocalY = j - chunkY;
		if (groundLocalY < 0 || groundLocalY >= h)
			return;

		if (j >= ctx.WorldSurfaceBase || ctx.Chunk[centerX, groundLocalY].TileType != TileID.Sand)
			return;

		if (ctx.Chunk[centerX, groundLocalY].TileType == 151)
			return;

		j -= ctx.HashRange(sourceChunkX, 3302, 0, 7);

		if (j < sourceChunkY || j >= sourceChunkY + h)
			return;

		var origin = new StructureOrigin(StructureType.Pyramid, globalCenterX, j, PyramidWidth * 2, 150, 3303);
		ctx.Chunk.StructureOrigins.Add(origin);
		ctx.OriginRegistry.Register(origin);
		handled.Add((origin.OriginX, origin.OriginY));

		_structure.Build(ctx, origin.OriginX, origin.OriginY, 3303, chunkMinX, chunkMaxX);
	}

	private static void PlaceReplayedNeighborOrigin(ChunkGenContext ctx, long sourceChunkX, int sourceChunkY, int w, int h,
		long chunkMinX, long chunkMaxX, int chunkY, int chunkH, HashSet<(long, int)> handled)
	{
		long chunkCenterX = sourceChunkX + w / 2;
		if (ctx.BiomeStream.GetBiome(chunkCenterX) != BiomeType.Desert)
			return;

		if (ctx.Hash(sourceChunkX, 3300) % 12 != 0)
			return;

		int centerX = ctx.HashRange(sourceChunkX, 3301, PyramidWidth + 2, w - PyramidWidth - 2);
		long globalCenterX = sourceChunkX + centerX;

		int j = ctx.TerrainProfile.GetSurfaceYInt(globalCenterX);
		j -= ctx.HashRange(sourceChunkX, 3302, 0, 7);

		long bboxMinX = globalCenterX - PyramidWidth;
		long bboxMaxX = globalCenterX + PyramidWidth;
		int  bboxMinY = j - 75;
		int  bboxMaxY = j + 75;
		if (bboxMaxX <= chunkMinX || bboxMinX >= chunkMaxX)
			return;
		if (bboxMaxY <= chunkY    || bboxMinY >= chunkY + chunkH)
			return;

		if (handled.Contains((globalCenterX, j)))
			return;

		_structure.Build(ctx, globalCenterX, j, 3303, chunkMinX, chunkMaxX);
	}
}
