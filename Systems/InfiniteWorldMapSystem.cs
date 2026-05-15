using Terraria;
using Terraria.ModLoader;
using XnaGameTime = Microsoft.Xna.Framework.GameTime;

namespace TerrariaInfiniteWorld.Systems;

public sealed class InfiniteWorldMapSystem : ModSystem
{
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

	public override void UpdateUI(XnaGameTime gameTime)
	{
		PrepareFullscreenMapCenter();
	}

	public override void PostDrawFullscreenMap(ref string mouseText)
	{
		CaptureFullscreenMapCenter();
	}

	private void PrepareFullscreenMapCenter()
	{
		if (!Main.mapFullscreen)
		{
			_wasFullscreen = false;
			_hasGlobalCenter = false;
			return;
		}

		InfiniteWorldSystem system = ModContent.GetInstance<InfiniteWorldSystem>();
		if (!system.TryGetWindowState(out InfiniteWorldWindowSyncState windowState) || !windowState.Initialized)
		{
			return;
		}

		if (!_wasFullscreen || Main.resetMapFull || !_hasGlobalCenter)
		{
			if (!TryCapturePlayerMapCenter(system, out _globalCenterTileX, out _centerTileY))
			{
				return;
			}

			_hasGlobalCenter = true;
		}

		Main.mapFullscreenPos.X = (float)(_globalCenterTileX - windowState.OriginX);
		Main.mapFullscreenPos.Y = _centerTileY;
		Main.resetMapFull = false;
		_wasFullscreen = true;
	}

	private void CaptureFullscreenMapCenter()
	{
		if (!Main.mapFullscreen)
		{
			_wasFullscreen = false;
			_hasGlobalCenter = false;
			return;
		}

		InfiniteWorldSystem system = ModContent.GetInstance<InfiniteWorldSystem>();
		if (system.TryGetWindowState(out InfiniteWorldWindowSyncState windowState) && windowState.Initialized)
		{
			if (!_wasFullscreen || !_hasGlobalCenter)
			{
				if (!TryCapturePlayerMapCenter(system, out _globalCenterTileX, out _centerTileY))
				{
					return;
				}

				Main.mapFullscreenPos.X = (float)(_globalCenterTileX - windowState.OriginX);
				Main.mapFullscreenPos.Y = _centerTileY;
			}
			else
			{
				_globalCenterTileX = windowState.OriginX + Main.mapFullscreenPos.X;
				_centerTileY = Main.mapFullscreenPos.Y;
			}

			_hasGlobalCenter = true;
		}

		_wasFullscreen = true;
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
