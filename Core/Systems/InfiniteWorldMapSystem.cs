using System;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Systems;

/// <summary>复用原版地图绘制，全屏地图在可绘世界范围内跟随本机玩家。</summary>
public sealed partial class InfiniteWorldMapSystem : ModSystem
{
	private const int MinimapStyle = 1;
	private const int OverlayStyle = 2;
	private const float TileSize = 16f;

	private int _mapStyleBeforePlayers;
	private bool _overlayWithMinimap;
	private bool _followFullscreenPlayer;

	private delegate void DrawMapOrig(Main self, GameTime gameTime);
	private delegate void DrawMapHook(DrawMapOrig orig, Main self, GameTime gameTime);

	public override void Load()
	{
		if (!Main.dedServ)
		{
			MethodInfo? drawMap = typeof(Main).GetMethod("DrawMap", BindingFlags.Instance | BindingFlags.NonPublic);
			if (drawMap != null)
			{
				MonoModHooks.Add(drawMap, new DrawMapHook(DrawMapDetour));
				MonoModHooks.Modify(drawMap, PatchFullscreenViewport);
			}
			else
				Mod.Logger.Warn("Could not hook Main.DrawMap; additional minimap view and fullscreen tracking are disabled.");
		}
	}

	public override void Unload()
	{
		_fullscreenRasterizer?.Dispose();
		_fullscreenRasterizer = null;
	}

	public override void ClearWorld()
	{
		_overlayWithMinimap = false;
		_followFullscreenPlayer = false;
		_fullscreenWindow = null;
		_fullscreenPanned = false;
	}

	public override void PreUpdatePlayers()
	{
		if (!Main.mapFullscreen)
			_fullscreenWindow = null;
		_mapStyleBeforePlayers = Main.mapStyle;
		if (_mapStyleBeforePlayers != MinimapStyle)
			_overlayWithMinimap = false;
	}

	public override void PostUpdatePlayers()
	{
		// Player.Update 读取本帧输入并切换样式。只扩展小地图到覆盖层这一步。
		if (!Main.dedServ && Main.mapEnabled && _mapStyleBeforePlayers == MinimapStyle && Main.mapStyle == OverlayStyle &&
			Main.LocalPlayer is { active: true, dead: false, mapStyle: true, releaseMapStyle: false } &&
			ModContent.GetInstance<InfiniteWorldSystem>().TryGetCurrentLayout(out _))
		{
			_overlayWithMinimap = !_overlayWithMinimap;
			if (_overlayWithMinimap)
				Main.mapStyle = MinimapStyle;
		}
	}

	private void DrawMapDetour(DrawMapOrig orig, Main self, GameTime gameTime)
	{
		_followFullscreenPlayer = false;
		if (!Main.mapFullscreen && _overlayWithMinimap && Main.mapStyle == MinimapStyle && Main.mapEnabled && Main.mapReady &&
			ModContent.GetInstance<InfiniteWorldSystem>().TryGetCurrentLayout(out _))
		{
			Main.mapStyle = OverlayStyle;
			try
			{
				orig(self, gameTime);
			}
			finally
			{
				Main.mapStyle = MinimapStyle;
			}
		}

		Player player = Main.LocalPlayer;
		Vector2 playerTile = player.Center / TileSize;
		ActiveWindow? currentWindow = null;
		if (_fullscreenPatchReady && Main.mapFullscreen && Main.mapEnabled && Main.mapReady && player.active &&
			ModContent.GetInstance<InfiniteWorldSystem>().TryGetCurrentLayout(out ActiveWindow window) &&
			window.ContainsLocal((int)MathF.Floor(playerTile.X), (int)MathF.Floor(playerTile.Y)))
			currentWindow = window;
		_followFullscreenPlayer = currentWindow != null;
		if (_fullscreenWindow != currentWindow)
		{
			_fullscreenWindow = currentWindow;
			_fullscreenPanned = false;
		}
		_fullscreenXBeforeInput = Main.mapFullscreenPos.X;
		try
		{
			orig(self, gameTime);
		}
		finally
		{
			RestoreFullscreenContent();
			_followFullscreenPlayer = false;
		}
	}
}
