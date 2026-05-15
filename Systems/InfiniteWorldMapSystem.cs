using System.Collections.Generic;
using Terraria;
using Terraria.ModLoader;
using Terraria.UI;

namespace TerrariaInfiniteWorld.Systems;

public sealed class InfiniteWorldMapSystem : ModSystem
{
	private const string VanillaMapLayerName = "Vanilla: Map / Minimap";
	private bool _wasFullscreen;
	private bool _hasGlobalCenter;
	private double _globalCenterTileX;
	private float _centerTileY;

	public override void ClearWorld()
	{
		_wasFullscreen = false;
		_hasGlobalCenter = false;
		_globalCenterTileX = 0d;
		_centerTileY = 0f;
	}

	public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
	{
		int mapLayerIndex = layers.FindIndex(layer => layer.Name == VanillaMapLayerName);
		if (mapLayerIndex < 0)
		{
			return;
		}

		layers.Insert(mapLayerIndex, new LegacyGameInterfaceLayer("TerrariaInfiniteWorld: Map Global Center Begin", PrepareFullscreenMapCenter, InterfaceScaleType.UI));
		layers.Insert(mapLayerIndex + 2, new LegacyGameInterfaceLayer("TerrariaInfiniteWorld: Map Global Center End", CaptureFullscreenMapCenter, InterfaceScaleType.UI));
	}

	private bool PrepareFullscreenMapCenter()
	{
		if (!Main.mapFullscreen)
		{
			_wasFullscreen = false;
			_hasGlobalCenter = false;
			return true;
		}

		InfiniteWorldSystem system = ModContent.GetInstance<InfiniteWorldSystem>();
		if (!system.TryGetWindowState(out InfiniteWorldWindowSyncState windowState) || !windowState.Initialized)
		{
			return true;
		}

		if (!_wasFullscreen || Main.resetMapFull || !_hasGlobalCenter)
		{
			if (!TryCapturePlayerMapCenter(system, out _globalCenterTileX, out _centerTileY))
			{
				return true;
			}

			_hasGlobalCenter = true;
		}

		Main.mapFullscreenPos.X = (float)(_globalCenterTileX - windowState.OriginX);
		Main.mapFullscreenPos.Y = _centerTileY;
		Main.resetMapFull = false;
		_wasFullscreen = true;
		return true;
	}

	private bool CaptureFullscreenMapCenter()
	{
		if (!Main.mapFullscreen)
		{
			_wasFullscreen = false;
			_hasGlobalCenter = false;
			return true;
		}

		InfiniteWorldSystem system = ModContent.GetInstance<InfiniteWorldSystem>();
		if (system.TryGetWindowState(out InfiniteWorldWindowSyncState windowState) && windowState.Initialized)
		{
			_globalCenterTileX = windowState.OriginX + Main.mapFullscreenPos.X;
			_centerTileY = Main.mapFullscreenPos.Y;
			_hasGlobalCenter = true;
		}

		_wasFullscreen = true;
		return true;
	}

	private static bool TryCapturePlayerMapCenter(InfiniteWorldSystem system, out double globalCenterTileX, out float centerTileY)
	{
		Player player = Main.LocalPlayer;
		if (!system.TryCapturePlayerPosition(player, out double globalPixelX, out float pixelY))
		{
			globalCenterTileX = 0d;
			centerTileY = 0f;
			return false;
		}

		globalCenterTileX = (globalPixelX + player.width / 2d) / 16d;
		centerTileY = (pixelY + player.height / 2f) / 16f;
		return true;
	}
}
