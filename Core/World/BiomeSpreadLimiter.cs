using System.Collections.Generic;
using Terraria;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.WorldFeatures;

namespace TerrariaInfiniteWorld.Core.World;

/// <summary>
/// Keeps hardmode biome spread near known global feature ranges instead of filling repeated segments forever.
/// </summary>
public sealed class BiomeSpreadLimiter
{
	public const int DefaultMaxSpreadMultiplier = 3;

	private readonly ActiveWindow _window;
	private readonly GlobalWorldFeatureSet _features;
	private readonly int _maxSpreadMultiplier;

	public BiomeSpreadLimiter(ActiveWindow window, GlobalWorldFeatureSet features, int maxSpreadMultiplier = DefaultMaxSpreadMultiplier)
	{
		_window = window;
		_features = features;
		_maxSpreadMultiplier = maxSpreadMultiplier;
	}

	public bool IsSpreadAllowed(int localX)
	{
		if (_window == null || _features == null || !_features.HasFeatures)
		{
			return true;
		}

		long globalX = _window.OriginX + localX;
		foreach (GlobalWorldFeature feature in _features.Features)
		{
			if (!IsSpreadableFeature(feature))
			{
				continue;
			}

			long originalWidth = feature.SourceRange.Width;
			if (originalWidth <= 0)
			{
				continue;
			}

			long maxHalfWidth = originalWidth * _maxSpreadMultiplier / 2;
			long center = (feature.GlobalRange.LeftInclusive + feature.GlobalRange.RightInclusive) / 2;
			if (globalX >= center - maxHalfWidth && globalX <= center + maxHalfWidth)
			{
				return true;
			}
		}

		return !HasAnySpreadableFeature();
	}

	private bool HasAnySpreadableFeature()
	{
		foreach (GlobalWorldFeature feature in _features.Features)
		{
			if (IsSpreadableFeature(feature))
			{
				return true;
			}
		}

		return false;
	}

	private static bool IsSpreadableFeature(GlobalWorldFeature feature)
	{
		return feature.Kind is GlobalWorldFeatureKind.EvilBiome or GlobalWorldFeatureKind.HardmodeVConversion;
	}

	public static bool IsSpreadingSourceTile(int tileType)
	{
		return tileType is
			TileID.CorruptGrass or TileID.Ebonstone or TileID.CorruptThorns or TileID.Ebonsand or
			TileID.CorruptIce or TileID.CorruptHardenedSand or TileID.CorruptSandstone or
			TileID.CorruptJungleGrass or
			TileID.CrimsonGrass or TileID.FleshIce or TileID.CrimsonPlants or TileID.Crimstone or
			TileID.CrimsonVines or TileID.Crimsand or TileID.CrimsonThorns or
			TileID.CrimsonHardenedSand or TileID.CrimsonSandstone or TileID.CrimsonJungleGrass or
			TileID.HallowedGrass or TileID.HallowedPlants or TileID.HallowedPlants2 or
			TileID.HallowedVines or TileID.Pearlsand or TileID.Pearlstone or
			TileID.HallowedIce or TileID.HallowSandstone or TileID.HallowHardenedSand or
			TileID.GolfGrassHallowed;
	}
}
