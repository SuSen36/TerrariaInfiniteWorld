using System;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Systems;

/// <summary>
/// 重写原版地图系统，支持小地图、覆盖层、全屏三种视图，并正确处理无限世界的全局坐标。
/// 通过对另一视图额外执行一次 DrawMap，允许小地图与覆盖层同时显示。
/// </summary>
public sealed class InfiniteWorldMapSystem : ModSystem
{
	private bool _wasFullscreen;
	private bool _hasFullscreenGlobalCenter;
	private double _fullscreenGlobalCenterTileX;
	private float _fullscreenCenterTileY;

	private bool _minimapEnabled = true;
	private bool _overlayEnabled;

	private bool _insideDetour;
	private int _savedMapStyle;

	private ActiveWindow? _cachedWindow;
	private bool _cachedWindowValid;
	private bool _cachedWindowInitialized;

	private delegate void DrawMapOrig(Main self, GameTime gameTime);
	private delegate void DrawMapHook(DrawMapOrig orig, Main self, GameTime gameTime);

	public override void Load()
	{
		MethodInfo drawMap = typeof(Main).GetMethod("DrawMap", BindingFlags.Instance | BindingFlags.NonPublic);
		if (drawMap == null)
		{
			Mod.Logger.Warn("Could not hook Main.DrawMap; multi-view map global centering is disabled.");
			return;
		}

		MonoModHooks.Add(drawMap, new DrawMapHook(DrawMapDetour));
	}

	public override void ClearWorld()
	{
		_wasFullscreen = false;
		_hasFullscreenGlobalCenter = false;
		_fullscreenGlobalCenterTileX = 0d;
		_fullscreenCenterTileY = 0f;
		_minimapEnabled = true;
		_overlayEnabled = false;
		_insideDetour = false;
		_savedMapStyle = 0;
		_cachedWindow = null;
		_cachedWindowValid = false;
		_cachedWindowInitialized = false;
	}

	public override void PreUpdatePlayers()
	{
		CacheWindowState();
		HandleMultiViewInput();
	}

	private void CacheWindowState()
	{
		InfiniteWorldSystem system = ModContent.GetInstance<InfiniteWorldSystem>();
		if (!system.IsInfiniteWorld)
		{
			_cachedWindowValid = false;
			_cachedWindowInitialized = false;
			return;
		}

		if (system.TryGetWindowState(out InfiniteWorldWindowSyncState windowState, refreshBoundaryCoverage: false) && windowState.Initialized)
		{
			_cachedWindow = windowState.Layout;
			_cachedWindowValid = true;
			_cachedWindowInitialized = true;
		}
		else
		{
			_cachedWindowValid = false;
			_cachedWindowInitialized = false;
		}
	}

	/// <summary>
	/// 拦截原版 Tab 键的地图样式切换，改为独立控制小地图与覆盖层。
	/// 原版循环：0（隐藏）→ 1（小地图）→ 2（覆盖层）→ 0。
	/// 新行为：Tab 依次切换为 仅小地图 → 小地图+覆盖层 → 仅覆盖层 → 隐藏 → 仅小地图。
	/// </summary>
	private void HandleMultiViewInput()
	{
		if (!ModContent.GetInstance<InfiniteWorldSystem>().IsInfiniteWorld)
		{
			return;
		}

		if (!_cachedWindowValid || !_cachedWindowInitialized)
		{
			return;
		}

		if (Main.gameMenu || Main.dedServ)
		{
			return;
		}

		Player player = Main.LocalPlayer;
		if (player == null || !player.active || player.dead)
		{
			return;
		}

		if (!player.mapStyle)
		{
			return;
		}

		if (!player.releaseMapStyle)
		{
			return;
		}

		player.releaseMapStyle = false;
		SoundEngine.PlaySound(SoundID.MenuTick);

		if (_minimapEnabled && !_overlayEnabled)
		{
			_overlayEnabled = true;
		}
		else if (_minimapEnabled && _overlayEnabled)
		{
			_minimapEnabled = false;
		}
		else if (!_minimapEnabled && _overlayEnabled)
		{
			_overlayEnabled = false;
			_minimapEnabled = false;
			Main.mapStyle = 0;
		}
		else
		{
			_minimapEnabled = true;
		}

		if (_minimapEnabled)
		{
			Main.mapStyle = 1;
		}
		else if (_overlayEnabled)
		{
			Main.mapStyle = 2;
		}
		else
		{
			Main.mapStyle = 0;
		}
	}

	private void DrawMapDetour(DrawMapOrig orig, Main self, GameTime gameTime)
	{
		if (!ModContent.GetInstance<InfiniteWorldSystem>().IsInfiniteWorld || !_cachedWindowValid || !_cachedWindowInitialized)
		{
			orig(self, gameTime);
			return;
		}

		if (Main.mapFullscreen)
		{
			ResetFullscreenMapCenterIfNeeded();
			PrepareFullscreenMapCenter();
		}

		_insideDetour = true;

		if (Main.mapFullscreen)
		{
			orig(self, gameTime);
			_insideDetour = false;
			CaptureFullscreenMapCenter();
			return;
		}

		bool needSecondPass = _minimapEnabled && _overlayEnabled && !Main.mapFullscreen;

		if (needSecondPass)
		{
			_savedMapStyle = Main.mapStyle;

			Main.mapStyle = 2;
			orig(self, gameTime);

			Main.mapStyle = 1;
			orig(self, gameTime);

			Main.mapStyle = _savedMapStyle;
		}
		else
		{
			if (_minimapEnabled && Main.mapStyle != 1)
			{
				Main.mapStyle = 1;
			}
			else if (_overlayEnabled && Main.mapStyle != 2)
			{
				Main.mapStyle = 2;
			}

			orig(self, gameTime);
		}

		_insideDetour = false;
	}

	public override void PostDrawFullscreenMap(ref string mouseText)
	{
		if (!ModContent.GetInstance<InfiniteWorldSystem>().IsInfiniteWorld)
		{
			return;
		}

		if (_insideDetour)
		{
			return;
		}

		CaptureFullscreenMapCenter();
	}

	private void PrepareFullscreenMapCenter()
	{
		if (!Main.mapFullscreen)
		{
			_wasFullscreen = false;
			_hasFullscreenGlobalCenter = false;
			return;
		}

		if (!_cachedWindowValid || !_cachedWindowInitialized)
		{
			return;
		}

		if (!_wasFullscreen || Main.resetMapFull || !_hasFullscreenGlobalCenter)
		{
			return;
		}

		ProjectFullscreenCenter();
		_wasFullscreen = true;
	}

	private void ProjectFullscreenCenter()
	{
		long tileX = (long)Math.Floor(_fullscreenGlobalCenterTileX);
		if (!_cachedWindow!.ContainsGlobal(tileX, 0))
		{
			if (!TryCapturePlayerMapCenter(out _fullscreenGlobalCenterTileX, out _fullscreenCenterTileY))
				return;
			tileX = (long)Math.Floor(_fullscreenGlobalCenterTileX);
		}
		if (_cachedWindow.ContainsGlobal(tileX, 0))
		{
			Main.mapFullscreenPos.X = (float)(_cachedWindow.ToLocalX(tileX) + (_fullscreenGlobalCenterTileX - tileX));
			Main.mapFullscreenPos.Y = _fullscreenCenterTileY;
		}
	}

	private void ResetFullscreenMapCenterIfNeeded()
	{
		if (!Main.mapFullscreen || (!_wasFullscreen && !Main.resetMapFull && _hasFullscreenGlobalCenter))
		{
			return;
		}

		if (!_wasFullscreen || Main.resetMapFull || !_hasFullscreenGlobalCenter)
		{
			if (!TryCapturePlayerMapCenter(out _fullscreenGlobalCenterTileX, out _fullscreenCenterTileY))
			{
				return;
			}

			ProjectFullscreenCenter();
			Main.resetMapFull = false;
			_hasFullscreenGlobalCenter = true;
		}
	}

	private void CaptureFullscreenMapCenter()
	{
		if (!Main.mapFullscreen)
		{
			_wasFullscreen = false;
			_hasFullscreenGlobalCenter = false;
			return;
		}

		if (_cachedWindowValid && _cachedWindowInitialized)
		{
			if (!_wasFullscreen || !_hasFullscreenGlobalCenter)
			{
				if (!TryCapturePlayerMapCenter(out _fullscreenGlobalCenterTileX, out _fullscreenCenterTileY))
				{
					return;
				}

				ProjectFullscreenCenter();
			}
			else
			{
				int localX = (int)Math.Floor(Main.mapFullscreenPos.X);
				if (!_cachedWindow!.ContainsLocal(localX, 0))
					return;
				_fullscreenGlobalCenterTileX = _cachedWindow.ToGlobalX(localX) + (double)(Main.mapFullscreenPos.X - localX);
				_fullscreenCenterTileY = Main.mapFullscreenPos.Y;
			}

			_hasFullscreenGlobalCenter = true;
		}

		_wasFullscreen = true;
	}

	private bool TryCapturePlayerMapCenter(out double globalCenterTileX, out float centerTileY)
	{
		InfiniteWorldSystem system = ModContent.GetInstance<InfiniteWorldSystem>();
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
