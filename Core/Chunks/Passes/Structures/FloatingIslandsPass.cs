using System;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;

/// <summary>起源区块登记空岛，相交区块按同一候选放置自己范围内的云体和房屋。</summary>
public sealed partial class FloatingIslandsPass : StructurePass
{
	private static readonly FloatingIslandStructure Island = new();
	private const int Extent = 150;
	private const int LayoutSeed = 2100;

	private readonly bool _regional;
	private readonly bool _houseBoundary;

	public FloatingIslandsPass(bool regional = false) : this(regional, false)
	{
	}

	internal FloatingIslandsPass(bool regional, bool houseBoundary) : base(houseBoundary ? "Floating Island Houses" : "Floating Islands", StructureType.FloatingIsland, 80, 1.0,
		regional ? PassCategory.TerrainShape : PassCategory.StructureAndMacro, PassReadScope.GlobalLogicalWorld,
		regional ? PassWriteScope.TargetChunkOnly : PassWriteScope.CrossChunkDirectWrite)
	{
		_regional = regional;
		_houseBoundary = houseBoundary;
	}

	internal void CompleteHouses(ChunkGenContext ctx)
	{
		if (_regional && ctx.Chunk.GeneratorVersion < ChunkGenerator.RegionalFloatingIslandHousesVersion) ctx.Region.ApplyFloatingIslands(ctx, true, (origin, floor) =>
			Island.BuildHouse(ctx, origin.OriginX, origin.OriginY, origin.SeedHash, ctx.ChunkStartX, ctx.ChunkStartX + ctx.Geometry.Width, origin.IslandStyle, floor));
	}

	public override void Apply(ChunkGenContext ctx)
	{
		if (_houseBoundary)
		{
			RegionalTerrain region = ctx.Region;
			const int version = ChunkGenerator.RegionalFloatingIslandHousesVersion;
			BatchField layer;
			lock (region.GenerationLock)
			{
				layer = region.GenerationInput(ctx, version);
				if (!layer.Published)
				{
					GenerateFloatingIslandHouses(layer);
					layer.Publish();
				}
			}
			layer.Project(ctx);
			region.ProjectStructures(ctx, version);
		}
		else ctx.Region.ApplyFloatingIslands(ctx, false);
	}

	private static void ApplyLegacy(ChunkGenContext ctx)
	{
		int width = ctx.Geometry.Width;
		int height = ctx.Geometry.Height;
		long startX = ctx.ChunkStartX;
		long endX = startX + width;
		int startY = ctx.ChunkStartY;
		int radius = (Extent + width - 1) / width;
		for (int dx = -radius; dx <= radius; dx++)
		{
			long sourceColumn = ctx.Coord.X + dx;
			if (sourceColumn < long.MinValue / width || sourceColumn > (long.MaxValue - width + 1) / width)
				continue;
			long sourceX = ctx.Geometry.GetChunkStartX(new ChunkCoord(sourceColumn, 0));
			if (ctx.Hash(sourceX, LayoutSeed) % 5 != 0)
				continue;

			long centerX = sourceX + ctx.HashRange(sourceX, 2101, 50, width - 50);
			if (centerX <= startX - (decimal)Extent || centerX >= (decimal)endX + Extent)
				continue;
			int surfaceY = ctx.TerrainProfile.GetSurfaceYInt(centerX);
			const int minY = 90;
			int maxY = Math.Min((int)ctx.WorldSurfaceBase - 50, Math.Max(minY + 1, surfaceY - 100));
			if (minY >= maxY)
				continue;

			int centerY = ctx.HashRange(sourceX, 2102, minY, maxY);
			int ownerRow = ChunkGeometry.FloorDiv(centerY, height);
			if ((ownerRow + 1) * height > ctx.WorldSurfaceBase + 50 || centerY + Extent <= startY || centerY - Extent >= startY + height)
				continue;

			bool isSkyLake = ctx.Hash(sourceX, 2103) % 6 == 0;
			int style = ctx.Hash(sourceX, 2104) % 4;
			if (dx == 0 && ownerRow == ctx.Coord.Y)
			{
				StructureOrigin origin = new(StructureType.FloatingIsland, centerX, centerY, Extent * 2, Extent * 2, LayoutSeed, isSkyLake, style);
				ctx.Chunk.StructureOrigins.Add(origin);
				ctx.OriginRegistry.Register(origin);
			}
			else
			{
				ctx.Chunk.StructureReferences.Add(new StructureReference(StructureType.FloatingIsland, sourceColumn, centerX));
			}

			Island.Build(ctx, centerX, centerY, LayoutSeed, startX, endX);
			if (!isSkyLake)
				Island.BuildHouse(ctx, centerX, centerY, LayoutSeed, startX, endX, style);
		}
	}
}
