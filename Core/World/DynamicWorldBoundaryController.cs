using System;
using Terraria;
using TerrariaInfiniteWorld.Core.Config;

namespace TerrariaInfiniteWorld.Core.World;

/// <summary>
/// Opens or locks Terraria's world borders depending on whether adjacent windows are ready.
/// </summary>
public sealed class DynamicWorldBoundaryController
{
	private const float TileSizeInPixels = 16f;
	private const float PlayerBoundarySlackPixels = 96f;
	private readonly InfiniteWorldConfig _config;

	public DynamicWorldBoundaryController(InfiniteWorldConfig config)
	{
		_config = config;
	}

	public void Apply(ActiveWindow? window, bool generated, bool leftEdgeGenerated, bool rightEdgeGenerated)
	{
		if (!generated || window == null || Main.gameMenu)
		{
			RestoreFinite();
			return;
		}

		int paddingTiles = GetPaddingTiles();
		float vanillaBoundaryPaddingPixels = Lighting.OffScreenTiles * TileSizeInPixels;
		float lockedLeftWorld = Math.Max(0f, _config.RecenterThresholdTiles * TileSizeInPixels - vanillaBoundaryPaddingPixels - PlayerBoundarySlackPixels);
		float lockedRightWorld = Math.Min(window.Width * TileSizeInPixels, (window.Width - _config.RecenterThresholdTiles) * TileSizeInPixels + vanillaBoundaryPaddingPixels + PlayerBoundarySlackPixels);
		Main.leftWorld = leftEdgeGenerated ? -paddingTiles * TileSizeInPixels : lockedLeftWorld;
		Main.rightWorld = rightEdgeGenerated ? (window.Width + paddingTiles) * TileSizeInPixels : lockedRightWorld;
	}

	public void RestoreFinite()
	{
		Main.leftWorld = 0f;
		Main.rightWorld = Main.maxTilesX * TileSizeInPixels;
	}

	private int GetPaddingTiles()
	{
		int maxSafePadding = Math.Max(0, _config.RecenterThresholdTiles - 32);
		return Math.Clamp(_config.DynamicBoundaryPaddingTiles, 0, maxSafePadding);
	}
}
