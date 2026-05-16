using System;
using System.Collections.Generic;
using Terraria;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;
using TerrariaInfiniteWorld.Core.WorldFeatures;

namespace TerrariaInfiniteWorld.Systems;

internal static class GlobalWorldFeatureScanner
{
	public static GlobalWorldFeatureSet CreateInitial(int worldSeed)
	{
		int worldWidth = Math.Max(1, Main.maxTilesX);
		int worldHeight = Math.Max(1, Main.maxTilesY);
		List<GlobalWorldFeature> features = new()
		{
			CreateOcean("terraria:ocean:left", GlobalWorldFeatureSide.Left, worldWidth, worldHeight),
			CreateOcean("terraria:ocean:right", GlobalWorldFeatureSide.Right, worldWidth, worldHeight),
			CreateDungeon(worldSeed, worldWidth, worldHeight),
			CreateUnderworld(worldWidth, worldHeight),
			CreateHardmodeV(worldWidth, worldHeight)
		};

		features.Add(CreateScannedOrReserved(
			"terraria:jungle-temple:first",
			GlobalWorldFeatureKind.JungleTemple,
			"jungle-temple",
			worldWidth,
			worldHeight,
			Math.Max(0, (int)Main.rockLayer),
			worldHeight - 1,
			20,
			8,
			IsTempleTile,
			GetOppositeSide(features[2].Side),
			isSourceIsolated: true));

		features.Add(CreateScannedOrReserved(
			"terraria:shimmer:first",
			GlobalWorldFeatureKind.Shimmer,
			"shimmer",
			worldWidth,
			worldHeight,
			0,
			worldHeight - 1,
			6,
			4,
			IsShimmerTile,
			features[2].Side,
			isSourceIsolated: true));

		features.Add(CreateEvilBiome(worldWidth, worldHeight));

		features.Add(CreateScannedOrReserved(
			"terraria:meteor:first",
			GlobalWorldFeatureKind.Meteor,
			"meteor",
			worldWidth,
			worldHeight,
			0,
			worldHeight - 1,
			4,
			3,
			IsMeteorTile,
			GlobalWorldFeatureSide.Center,
			isSourceIsolated: true));

		GlobalWorldFeatureSet set = new();
		set.ReplaceAll(features);
		return set;
	}

	private static GlobalWorldFeature CreateOcean(string id, GlobalWorldFeatureSide side, int worldWidth, int worldHeight)
	{
		int width = Math.Clamp(worldWidth / 8, Math.Min(250, worldWidth), Math.Min(1200, worldWidth));
		GlobalRange sourceRange = BuildSideRange(side, width, worldWidth);
		GlobalRange globalRange = BuildSymmetricOceanRange(side, sourceRange);
		GlobalWorldFeature feature = CreateFeature(id, GlobalWorldFeatureKind.Ocean, side == GlobalWorldFeatureSide.Left ? "left-ocean" : "right-ocean", globalRange, sourceRange, 0, worldHeight - 1, side, GlobalWorldFeatureStatus.Generated, isSourceIsolated: true, requiresFirstView: false);
		feature.AnchorX = side == GlobalWorldFeatureSide.Left ? sourceRange.LeftInclusive : sourceRange.RightInclusive;
		feature.Data = "source=vanilla-edge;mirror=symmetric";
		return feature;
	}

	private static GlobalWorldFeature CreateDungeon(int worldSeed, int worldWidth, int worldHeight)
	{
		bool hasDungeon = Main.dungeonX > 0 && Main.dungeonX < worldWidth && Main.dungeonY > 0 && Main.dungeonY < worldHeight;
		GlobalWorldFeatureSide side = hasDungeon
			? (Main.dungeonX < worldWidth / 2 ? GlobalWorldFeatureSide.Left : GlobalWorldFeatureSide.Right)
			: ((worldSeed & 1) == 0 ? GlobalWorldFeatureSide.Left : GlobalWorldFeatureSide.Right);
		int width = Math.Clamp(worldWidth / 5, Math.Min(500, worldWidth), Math.Min(1600, worldWidth));
		long sourceAnchorX = hasDungeon ? Main.dungeonX : GetSideAnchor(side, worldWidth);
		GlobalRange sourceRange = BuildAnchoredRange(sourceAnchorX, width, worldWidth);
		GlobalRange globalRange = BuildSideRange(side, width, worldWidth);
		int anchorY = hasDungeon ? Main.dungeonY : Math.Clamp((int)Main.worldSurface, 0, worldHeight - 1);
		GlobalWorldFeature feature = CreateFeature("terraria:dungeon:first-view", GlobalWorldFeatureKind.Dungeon, "dungeon", globalRange, sourceRange, 0, worldHeight - 1, side, hasDungeon ? GlobalWorldFeatureStatus.Generated : GlobalWorldFeatureStatus.Reserved, isSourceIsolated: true, requiresFirstView: true);
		feature.AnchorX = Clamp(sourceAnchorX, globalRange.LeftInclusive, globalRange.RightInclusive);
		feature.AnchorY = anchorY;
		feature.Data = hasDungeon ? "source=Main.dungeonX" : "source=reserved-fallback";
		return feature;
	}

	private static GlobalWorldFeature CreateUnderworld(int worldWidth, int worldHeight)
	{
		int minY = Math.Clamp(Main.UnderworldLayer, 0, worldHeight - 1);
		GlobalRange range = new(0, worldWidth - 1L);
		return CreateFeature("terraria:underworld:structures", GlobalWorldFeatureKind.Underworld, "underworld", range, range, minY, worldHeight - 1, GlobalWorldFeatureSide.Both, GlobalWorldFeatureStatus.Generated, isSourceIsolated: false, requiresFirstView: false);
	}

	private static GlobalWorldFeature CreateEvilBiome(int worldWidth, int worldHeight)
	{
		string variant = WorldGen.crimson ? "crimson" : "corruption";
		Func<Tile, bool> predicate = WorldGen.crimson ? new Func<Tile, bool>(IsCrimsonTile) : new Func<Tile, bool>(IsCorruptionTile);
		if (TryScanFootprint(0, worldHeight - 1, 12, 8, predicate, out FeatureFootprint footprint) ||
			TryScanFootprint(0, worldHeight - 1, 1, 1, predicate, out footprint))
		{
			GlobalRange range = new(footprint.Left, footprint.Right);
			GlobalWorldFeature feature = CreateFeature("terraria:evil:primary", GlobalWorldFeatureKind.EvilBiome, variant, range, range, 0, worldHeight - 1, GetSide(footprint.AnchorX, worldWidth), GlobalWorldFeatureStatus.Generated, isSourceIsolated: false, requiresFirstView: false);
			feature.AnchorX = footprint.AnchorX;
			feature.AnchorY = footprint.AnchorY;
			feature.Data = "source=vanilla-scan;firstViewRequired=true";
			return feature;
		}

		GlobalWorldFeature reserved = CreateScannedOrReserved("terraria:evil:primary", GlobalWorldFeatureKind.EvilBiome, variant, worldWidth, worldHeight, 0, worldHeight - 1, 1, 1, predicate, GlobalWorldFeatureSide.Center, isSourceIsolated: false);
		reserved.Data = "source=reserved-fallback;firstViewRequired=true";
		return reserved;
	}

	private static GlobalWorldFeature CreateHardmodeV(int worldWidth, int worldHeight)
	{
		GlobalRange range = new(0, worldWidth - 1L);
		return CreateFeature("terraria:hardmode-v:conversion", GlobalWorldFeatureKind.HardmodeVConversion, "hardmode-v", range, range, 0, worldHeight - 1, GlobalWorldFeatureSide.Both, Main.hardMode ? GlobalWorldFeatureStatus.Applied : GlobalWorldFeatureStatus.Reserved, isSourceIsolated: false, requiresFirstView: false);
	}

	private static GlobalWorldFeature CreateScannedOrReserved(string id, GlobalWorldFeatureKind kind, string key, int worldWidth, int worldHeight, int minY, int maxY, int minTilesPerColumn, int minWidth, Func<Tile, bool> predicate, GlobalWorldFeatureSide fallbackSide, bool isSourceIsolated)
	{
		if (TryScanFootprint(minY, maxY, minTilesPerColumn, minWidth, predicate, out FeatureFootprint footprint))
		{
			GlobalRange range = new(footprint.Left, footprint.Right);
			GlobalWorldFeature feature = CreateFeature(id, kind, key, range, range, minY, maxY, GetSide(footprint.AnchorX, worldWidth), GlobalWorldFeatureStatus.Generated, isSourceIsolated, requiresFirstView: false);
			feature.AnchorX = footprint.AnchorX;
			feature.AnchorY = footprint.AnchorY;
			feature.Data = "source=vanilla-scan";
			return feature;
		}

		int width = Math.Clamp(worldWidth / 7, Math.Min(400, worldWidth), Math.Min(1200, worldWidth));
		GlobalRange fallbackRange = fallbackSide is GlobalWorldFeatureSide.Left or GlobalWorldFeatureSide.Right
			? BuildSideRange(fallbackSide, width, worldWidth)
			: BuildAnchoredRange(worldWidth / 2L, width, worldWidth);
		GlobalWorldFeature reserved = CreateFeature(id, kind, key, fallbackRange, fallbackRange, minY, maxY, fallbackSide, GlobalWorldFeatureStatus.Reserved, isSourceIsolated, requiresFirstView: false);
		reserved.AnchorX = (fallbackRange.LeftInclusive + fallbackRange.RightInclusive) / 2L;
		reserved.AnchorY = Math.Clamp((minY + maxY) / 2, 0, worldHeight - 1);
		reserved.Data = "source=reserved-fallback";
		return reserved;
	}

	private static GlobalWorldFeature CreateFeature(string id, GlobalWorldFeatureKind kind, string key, GlobalRange globalRange, GlobalRange sourceRange, int minY, int maxY, GlobalWorldFeatureSide side, GlobalWorldFeatureStatus status, bool isSourceIsolated, bool requiresFirstView)
	{
		return new GlobalWorldFeature
		{
			Id = id,
			SourceMod = "Terraria",
			FeatureKey = key,
			Kind = kind,
			GlobalRange = globalRange,
			SourceRange = sourceRange,
			MinY = minY,
			MaxY = maxY,
			AnchorX = (globalRange.LeftInclusive + globalRange.RightInclusive) / 2L,
			AnchorY = Math.Max(0, minY),
			Side = side,
			Status = status,
			Variant = key,
			IsSourceIsolated = isSourceIsolated,
			RequiresFirstView = requiresFirstView
		};
	}

	private static bool TryScanFootprint(int minY, int maxY, int minTilesPerColumn, int minWidth, Func<Tile, bool> predicate, out FeatureFootprint footprint)
	{
		minY = Math.Clamp(minY, 0, Main.maxTilesY - 1);
		maxY = Math.Clamp(maxY, minY, Main.maxTilesY - 1);
		int currentLeft = -1;
		int currentRight = -1;
		int currentTileCount = 0;
		long currentYTotal = 0L;
		FeatureFootprint best = default;
		int bestScore = 0;
		for (int x = 0; x < Main.maxTilesX; x++)
		{
			int columnCount = 0;
			int columnYTotal = 0;
			for (int y = minY; y <= maxY; y++)
			{
				Tile tile = Main.tile[x, y];
				if (!predicate(tile))
				{
					continue;
				}

				columnCount++;
				columnYTotal += y;
			}

			if (columnCount >= minTilesPerColumn)
			{
				if (currentLeft < 0)
				{
					currentLeft = x;
				}

				currentRight = x;
				currentTileCount += columnCount;
				currentYTotal += columnYTotal;
				continue;
			}

			UpdateBest(currentLeft, currentRight, currentTileCount, currentYTotal, minWidth, ref best, ref bestScore);
			currentLeft = -1;
			currentRight = -1;
			currentTileCount = 0;
			currentYTotal = 0L;
		}

		UpdateBest(currentLeft, currentRight, currentTileCount, currentYTotal, minWidth, ref best, ref bestScore);
		footprint = best;
		return bestScore > 0;
	}

	private static void UpdateBest(int left, int right, int tileCount, long yTotal, int minWidth, ref FeatureFootprint best, ref int bestScore)
	{
		if (left < 0 || right < left || right - left + 1 < minWidth || tileCount <= bestScore)
		{
			return;
		}

		best = new FeatureFootprint(left, right, (left + right) / 2L, tileCount == 0 ? 0 : (int)(yTotal / tileCount));
		bestScore = tileCount;
	}

	private static GlobalRange BuildAnchoredRange(long anchorX, int width, int worldWidth)
	{
		width = Math.Max(1, Math.Min(width, worldWidth));
		long left = Clamp(anchorX - width / 2L, 0, worldWidth - width);
		return new GlobalRange(left, left + width - 1L);
	}

	private static GlobalRange BuildSideRange(GlobalWorldFeatureSide side, int width, int worldWidth)
	{
		width = Math.Max(1, Math.Min(width, worldWidth));
		if (side == GlobalWorldFeatureSide.Left)
		{
			return new GlobalRange(0, width - 1L);
		}

		return new GlobalRange(worldWidth - width, worldWidth - 1L);
	}

	private static GlobalRange BuildSymmetricOceanRange(GlobalWorldFeatureSide side, GlobalRange sourceRange)
	{
		long mirroredWidth = sourceRange.Width - 1L;
		if (side == GlobalWorldFeatureSide.Left)
		{
			return new GlobalRange(sourceRange.LeftInclusive - mirroredWidth, sourceRange.RightInclusive);
		}

		return new GlobalRange(sourceRange.LeftInclusive, sourceRange.RightInclusive + mirroredWidth);
	}

	private static long GetSideAnchor(GlobalWorldFeatureSide side, int worldWidth)
	{
		return side == GlobalWorldFeatureSide.Left ? Math.Min(250, worldWidth - 1) : Math.Max(0, worldWidth - 250);
	}

	private static GlobalWorldFeatureSide GetSide(long anchorX, int worldWidth)
	{
		if (anchorX < worldWidth / 3L)
		{
			return GlobalWorldFeatureSide.Left;
		}

		return anchorX > worldWidth * 2L / 3L ? GlobalWorldFeatureSide.Right : GlobalWorldFeatureSide.Center;
	}

	private static GlobalWorldFeatureSide GetOppositeSide(GlobalWorldFeatureSide side)
	{
		return side == GlobalWorldFeatureSide.Left ? GlobalWorldFeatureSide.Right : GlobalWorldFeatureSide.Left;
	}

	private static long Clamp(long value, long min, long max)
	{
		return Math.Min(Math.Max(value, min), max);
	}

	private static bool IsDungeonTile(Tile tile)
	{
		return tile.HasTile && tile.TileType is TileID.BlueDungeonBrick or TileID.GreenDungeonBrick or TileID.PinkDungeonBrick or TileID.CrackedBlueDungeonBrick or TileID.CrackedGreenDungeonBrick or TileID.CrackedPinkDungeonBrick;
	}

	private static bool IsTempleTile(Tile tile)
	{
		return tile.HasTile && tile.TileType is TileID.LihzahrdBrick or TileID.LihzahrdAltar;
	}

	private static bool IsShimmerTile(Tile tile)
	{
		return tile.LiquidAmount > 0 && tile.LiquidType == LiquidID.Shimmer;
	}

	private static bool IsMeteorTile(Tile tile)
	{
		return tile.HasTile && tile.TileType == TileID.Meteorite;
	}

	private static bool IsCorruptionTile(Tile tile)
	{
		if (!tile.HasTile)
		{
			return false;
		}

		return tile.TileType is TileID.Ebonstone or TileID.CorruptGrass or TileID.CorruptPlants or TileID.CorruptThorns or TileID.Ebonsand or TileID.EbonstoneBrick or TileID.Ebonwood or TileID.CorruptIce or TileID.CorruptHardenedSand or TileID.CorruptSandstone or TileID.LesionBlock or TileID.CorruptVines or TileID.CorruptJungleGrass;
	}

	private static bool IsCrimsonTile(Tile tile)
	{
		if (!tile.HasTile)
		{
			return false;
		}

		return tile.TileType is TileID.Crimstone or TileID.CrimsonGrass or TileID.CrimsonPlants or TileID.CrimsonThorns or TileID.Crimsand or TileID.CrimstoneBrick or TileID.Shadewood or TileID.FleshIce or TileID.CrimsonHardenedSand or TileID.CrimsonSandstone or TileID.FleshBlock or TileID.CrimsonVines or TileID.CrimsonJungleGrass;
	}

	private readonly record struct FeatureFootprint(int Left, int Right, long AnchorX, int AnchorY);
}
