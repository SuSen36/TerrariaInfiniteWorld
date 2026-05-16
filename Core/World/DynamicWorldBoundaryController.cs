using System;
using Terraria;
using TerrariaInfiniteWorld.Core.Config;

namespace TerrariaInfiniteWorld.Core.World;

public sealed class DynamicWorldBoundaryController
{
	private const float TileSizeInPixels = 16f;
	private readonly InfiniteWorldConfig _config;

	public DynamicWorldBoundaryController(InfiniteWorldConfig config)
	{
		_config = config;
	}

	public void Apply(ActiveWindow? window, bool generated, bool leftEdgeGenerated, bool rightEdgeGenerated)
	{
		if (Main.dedServ)
		{
			return;
		}

		if (!generated || window == null || Main.gameMenu)
		{
			RestoreFinite();
			return;
		}

		int paddingTiles = GetPaddingTiles();
		Main.leftWorld = leftEdgeGenerated ? -paddingTiles * TileSizeInPixels : 0f;
		Main.rightWorld = (window.Width + (rightEdgeGenerated ? paddingTiles : 0)) * TileSizeInPixels;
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
