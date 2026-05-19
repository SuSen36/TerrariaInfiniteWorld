using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.Segments;

/// <summary>
/// 邪恶生物群系互转器。在腐化（Corruption）和猩红（Crimson）之间做
/// 图格类型、墙壁类型和帧数据的双向转换。
/// </summary>
// TODO: 大量 switch/case 硬编码，后续可改为查找表（Dictionary）提升可维护性
public static class VanillaSegmentEvilConverter
{
	public static TileSnapshot Convert(TileSnapshot tile, VanillaSegmentEvil sourceEvil, VanillaSegmentEvil targetEvil)
	{
		if (sourceEvil == targetEvil)
		{
			return tile;
		}

		if (sourceEvil == VanillaSegmentEvil.Corruption)
		{
			ConvertTileFramesToCrimson(ref tile);
			ConvertTile(ref tile, CorruptionToCrimsonTile);
			ConvertWall(ref tile, CorruptionToCrimsonWall);
			return tile;
		}

		ConvertTileFramesToCorruption(ref tile);
		ConvertTile(ref tile, CrimsonToCorruptionTile);
		ConvertWall(ref tile, CrimsonToCorruptionWall);
		return tile;
	}

	private static void ConvertTileFramesToCrimson(ref TileSnapshot tile)
	{
		if (!tile.HasTile)
		{
			return;
		}

		if (tile.TileType == TileID.DemonAltar && tile.FrameX < 54)
		{
			tile.FrameX += 54;
		}
		else if (tile.TileType == TileID.ShadowOrbs && tile.FrameX < 36)
		{
			tile.FrameX += 36;
		}
	}

	private static void ConvertTileFramesToCorruption(ref TileSnapshot tile)
	{
		if (!tile.HasTile)
		{
			return;
		}

		if (tile.TileType == TileID.DemonAltar && tile.FrameX >= 54)
		{
			tile.FrameX -= 54;
		}
		else if (tile.TileType == TileID.ShadowOrbs && tile.FrameX >= 36)
		{
			tile.FrameX -= 36;
		}
	}

	private static void ConvertTile(ref TileSnapshot tile, System.Func<ushort, ushort> convert)
	{
		if (tile.HasTile)
		{
			tile.TileType = convert(tile.TileType);
		}
	}

	private static void ConvertWall(ref TileSnapshot tile, System.Func<ushort, ushort> convert)
	{
		if (tile.WallType != 0)
		{
			tile.WallType = convert(tile.WallType);
		}
	}

	private static ushort CorruptionToCrimsonTile(ushort type)
	{
		return type switch
		{
			TileID.Demonite => TileID.Crimtane,
			TileID.CorruptGrass => TileID.CrimsonGrass,
			TileID.CorruptPlants => TileID.CrimsonPlants,
			TileID.Ebonstone => TileID.Crimstone,
			TileID.CorruptThorns => TileID.CrimsonThorns,
			TileID.Ebonsand => TileID.Crimsand,
			TileID.DemoniteBrick => TileID.CrimtaneBrick,
			TileID.EbonstoneBrick => TileID.CrimstoneBrick,
			TileID.Ebonwood => TileID.Shadewood,
			TileID.CorruptIce => TileID.FleshIce,
			TileID.CorruptHardenedSand => TileID.CrimsonHardenedSand,
			TileID.CorruptSandstone => TileID.CrimsonSandstone,
			TileID.LesionBlock => TileID.FleshBlock,
			TileID.CorruptVines => TileID.CrimsonVines,
			TileID.CorruptJungleGrass => TileID.CrimsonJungleGrass,
			_ => type
		};
	}

	private static ushort CrimsonToCorruptionTile(ushort type)
	{
		return type switch
		{
			TileID.Crimtane => TileID.Demonite,
			TileID.CrimsonGrass => TileID.CorruptGrass,
			TileID.CrimsonPlants => TileID.CorruptPlants,
			TileID.Crimstone => TileID.Ebonstone,
			TileID.CrimsonThorns => TileID.CorruptThorns,
			TileID.Crimsand => TileID.Ebonsand,
			TileID.CrimtaneBrick => TileID.DemoniteBrick,
			TileID.CrimstoneBrick => TileID.EbonstoneBrick,
			TileID.Shadewood => TileID.Ebonwood,
			TileID.FleshIce => TileID.CorruptIce,
			TileID.CrimsonHardenedSand => TileID.CorruptHardenedSand,
			TileID.CrimsonSandstone => TileID.CorruptSandstone,
			TileID.FleshBlock => TileID.LesionBlock,
			TileID.CrimsonVines => TileID.CorruptVines,
			TileID.CrimsonJungleGrass => TileID.CorruptJungleGrass,
			_ => type
		};
	}

	private static ushort CorruptionToCrimsonWall(ushort type)
	{
		return type switch
		{
			WallID.EbonstoneUnsafe => WallID.CrimstoneUnsafe,
			WallID.DemoniteBrick => WallID.CrimtaneBrick,
			WallID.EbonstoneBrick => WallID.CrimstoneBrick,
			WallID.Ebonwood => WallID.Shadewood,
			WallID.CorruptGrassUnsafe => WallID.CrimsonGrassUnsafe,
			WallID.LesionBlock => WallID.Flesh,
			WallID.EbonwoodFence => WallID.ShadewoodFence,
			WallID.CorruptionUnsafe1 => WallID.CrimsonUnsafe1,
			WallID.CorruptionUnsafe2 => WallID.CrimsonUnsafe2,
			WallID.CorruptionUnsafe3 => WallID.CrimsonUnsafe3,
			WallID.CorruptionUnsafe4 => WallID.CrimsonUnsafe4,
			WallID.CorruptHardenedSand => WallID.CrimsonHardenedSand,
			WallID.CorruptSandstone => WallID.CrimsonSandstone,
			WallID.EbonstoneEcho => WallID.CrimstoneEcho,
			WallID.CorruptGrassEcho => WallID.CrimsonGrassEcho,
			WallID.Corruption1Echo => WallID.Crimson1Echo,
			WallID.Corruption2Echo => WallID.Crimson2Echo,
			WallID.Corruption3Echo => WallID.Crimson3Echo,
			WallID.Corruption4Echo => WallID.Crimson4Echo,
			WallID.CorruptHardenedSandEcho => WallID.CrimsonHardenedSandEcho,
			WallID.CorruptSandstoneEcho => WallID.CrimsonSandstoneEcho,
			_ => type
		};
	}

	private static ushort CrimsonToCorruptionWall(ushort type)
	{
		return type switch
		{
			WallID.CrimstoneUnsafe => WallID.EbonstoneUnsafe,
			WallID.CrimtaneBrick => WallID.DemoniteBrick,
			WallID.CrimstoneBrick => WallID.EbonstoneBrick,
			WallID.Shadewood => WallID.Ebonwood,
			WallID.CrimsonGrassUnsafe => WallID.CorruptGrassUnsafe,
			WallID.Flesh => WallID.LesionBlock,
			WallID.ShadewoodFence => WallID.EbonwoodFence,
			WallID.CrimsonUnsafe1 => WallID.CorruptionUnsafe1,
			WallID.CrimsonUnsafe2 => WallID.CorruptionUnsafe2,
			WallID.CrimsonUnsafe3 => WallID.CorruptionUnsafe3,
			WallID.CrimsonUnsafe4 => WallID.CorruptionUnsafe4,
			WallID.CrimsonHardenedSand => WallID.CorruptHardenedSand,
			WallID.CrimsonSandstone => WallID.CorruptSandstone,
			WallID.CrimstoneEcho => WallID.EbonstoneEcho,
			WallID.CrimsonGrassEcho => WallID.CorruptGrassEcho,
			WallID.Crimson1Echo => WallID.Corruption1Echo,
			WallID.Crimson2Echo => WallID.Corruption2Echo,
			WallID.Crimson3Echo => WallID.Corruption3Echo,
			WallID.Crimson4Echo => WallID.Corruption4Echo,
			WallID.CrimsonHardenedSandEcho => WallID.CorruptHardenedSandEcho,
			WallID.CrimsonSandstoneEcho => WallID.CorruptSandstoneEcho,
			_ => type
		};
	}
}
