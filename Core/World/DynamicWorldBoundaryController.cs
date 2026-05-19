using System;
using Terraria;
using TerrariaInfiniteWorld.Core.Config;

namespace TerrariaInfiniteWorld.Core.World;

/// <summary>
/// 动态世界边界控制器。根据当前窗口位置和边缘生成状态，
/// 调整原版 Main.leftWorld / Main.rightWorld 使玩家可以移动到新生成的区域。
/// </summary>
public sealed class DynamicWorldBoundaryController
{
	private const float TileSizeInPixels = 16f;
	/// <summary>边界预留像素余量，避免玩家精确到达边缘时触发重新居中。</summary>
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
