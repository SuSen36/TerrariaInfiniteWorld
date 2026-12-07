using Terraria.ID;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 杂草。对应原版 "Weeds"（AddGenPasses 第 79 项，WorldGen.cs:15522）。
///
/// 原版逐列扫整列高度，对每块草在其正上方空气处种一株对应的草：
///   Grass(2)          → Plants(3)
///   CorruptGrass(23)  → CorruptPlants(24)
///   CrimsonGrass(199) → CrimsonPlants(201)
///   AshGrass(633)     → AshPlants(637)
/// 原版没有随机数（万圣节南瓜分支除外），所以这是纯局部规则，chunk 版与原版逐格等价。
/// </summary>
public sealed class WeedsPass : ChunkGenPass
{
	private const ushort AshGrass = 633;
	private const ushort AshPlants = 637;

	private readonly int _regionalVersion;

	public WeedsPass() : this(0)
	{
	}

	internal WeedsPass(int regionalVersion)
		: base("Weeds", 0.5f,
			category: PassCategory.SurfaceDecoration,
			readScope: regionalVersion > 0 ? PassReadScope.GlobalLogicalWorld : PassReadScope.TargetChunkOnly,
			writeScope: PassWriteScope.TargetChunkOnly,
			randomMode: regionalVersion > 0 ? PassRandomMode.CoordinateSeeded : PassRandomMode.CoordinateSeeded)
	{
	    _regionalVersion = regionalVersion;
	}

	public override void Apply(ChunkGenContext ctx)
	{
	    if (_regionalVersion > 0) ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyBatch(ctx, _regionalVersion);
	    else ApplyLegacy(ctx);
	}

	private void ApplyLegacy(ChunkGenContext ctx)
	{
		int width = ctx.Geometry.Width;
		int height = ctx.Geometry.Height;

		for (int localX = 0; localX < width; localX++)
		{
			// 从 y=1 起扫：本地第 0 行上方不在本 chunk 内，无法判断是否为空。
			for (int localY = 1; localY < height; localY++)
			{
				TileSnapshot tile = ctx.Chunk[localX, localY];
				if (tile.HasTile)
				{
					ushort plantType = PlantForGrass(tile.TileType);
					if (plantType != 0 && !ctx.Chunk[localX, localY - 1].HasTile)
					{
						PlacePlant(ctx, localX, localY - 1, plantType);
					}
				}
			}
		}
	}

	private static ushort PlantForGrass(ushort grassType)
	{
		ushort plantType = 0;
		if (grassType == TileID.Grass)
		{
			plantType = TileID.Plants;
		}
		else if (grassType == TileID.CorruptGrass)
		{
			plantType = TileID.CorruptPlants;
		}
		else if (grassType == TileID.CrimsonGrass)
		{
			plantType = TileID.CrimsonPlants;
		}
		else if (grassType == AshGrass)
		{
			plantType = AshPlants;
		}

		return plantType;
	}

	private static void PlacePlant(ChunkGenContext ctx, int localX, int localY, ushort plantType)
	{
		TileSnapshot tile = ctx.Chunk[localX, localY];
		tile.HasTile = true;
		tile.TileType = plantType;
		tile.FrameX = 0;
		tile.FrameY = 0;
		ctx.Chunk[localX, localY] = tile;
	}
}
