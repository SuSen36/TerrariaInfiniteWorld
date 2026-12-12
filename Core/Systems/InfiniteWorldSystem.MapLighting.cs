using System;
using System.Collections.Generic;
using System.Threading;
using Microsoft.Xna.Framework;
using MonoMod.Cil;
using Terraria;
using Terraria.Graphics.Light;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Systems;

public sealed partial class InfiniteWorldSystem
{
	private const int MapLightRecoveryPasses = 4;
	private const int MapLightJumpTiles = 16;
	private const int LegacyMapLightJumpTiles = 5;
	private const int MapLightSectionPadding = 40;
	private readonly object _mapLightingLock = new();
	private readonly List<Point> _mapLightMissingSections = new();
	private Rectangle _mapLightCurrentArea;
	private Vector2? _mapLightLastPlayer;
	private LightMode? _mapLightMode;
	private int _mapLightPassesRemaining;
	private bool _mapLightNeedsClear;
	private bool _mapLightWaitForPlayer;
	private bool _mapLightClipsExport;
	private int _mapLightTransitionDepth;

	private readonly struct MapLightTransition : IDisposable
	{
		private readonly InfiniteWorldSystem? _system;

		public MapLightTransition(InfiniteWorldSystem system, bool waitForLocalPlayer)
		{
			_system = system;
			Interlocked.Increment(ref system._mapLightTransitionDepth);
			Monitor.Enter(system._mapLightingLock);
			system._mapLightNeedsClear = true;
			system._mapLightWaitForPlayer = waitForLocalPlayer;
			system._mapLightMissingSections.Clear();
		}

		public void Dispose()
		{
			if (_system != null)
			{
				Monitor.Exit(_system._mapLightingLock);
				Interlocked.Decrement(ref _system._mapLightTransitionDepth);
			}
		}
	}

	private void LoadMapLighting()
	{
		if (!Main.dedServ)
		{
			On_Lighting.LightTiles += LightTilesForWindow;
			IL_LightingEngine.ExportToMiniMap += ClipModernMapLighting;
			IL_LegacyLighting.TryUpdatingMapWithLight += ClipLegacyMapLighting;
		}
	}

	public override void Unload()
	{
		if (!Main.dedServ)
		{
			On_Lighting.LightTiles -= LightTilesForWindow;
			IL_LightingEngine.ExportToMiniMap -= ClipModernMapLighting;
			IL_LegacyLighting.TryUpdatingMapWithLight -= ClipLegacyMapLighting;
		}
	}

	private void LightTilesForWindow(On_Lighting.orig_LightTiles orig, int left, int right, int top, int bottom)
	{
		if (!IsInfiniteWorld || Main.gameMenu)
		{
			orig(left, right, top, bottom);
		}
		else if (!Main.mapEnabled)
		{
			_mapLightNeedsClear = true;
			orig(left, right, top, bottom);
		}
		// 网络线程可能正在重投影。跳过这一次光照，绘制线程不等窗口切换。
		else if (Volatile.Read(ref _mapLightTransitionDepth) == 0 && Monitor.TryEnter(_mapLightingLock))
		{
			bool insertedDelay = false;
			bool completed = false;
			try
			{
				if (Volatile.Read(ref _mapLightTransitionDepth) == 0)
				{
					Rectangle requested = new(left, top, right - left, bottom - top);
					Rectangle area = PrepareMapLighting(requested);
					bool delayExport = !_initialized || _mapLightWaitForPlayer || _mapLightPassesRemaining > 0;
					insertedDelay = delayExport && Main.mapDelay == 0;
					if (insertedDelay)
						Main.mapDelay = 1;
					_mapLightClipsExport = _initialized && !delayExport;
					int previousPhase = Main.renderCount;
					orig(area.Left, area.Right, area.Top, area.Bottom);
					if (_mapLightPassesRemaining > 0 && _initialized && !_mapLightWaitForPlayer && Main.renderCount != previousPhase)
						_mapLightPassesRemaining--;
				}
				completed = true;
			}
			finally
			{
				_mapLightClipsExport = false;
				if (insertedDelay && Main.mapDelay == 1)
					Main.mapDelay = 0;
				_mapLightNeedsClear |= !completed;
				Monitor.Exit(_mapLightingLock);
			}
		}
	}

	private Rectangle PrepareMapLighting(Rectangle requested)
	{
		Main.GetAreaToLight(out int left, out int right, out int top, out int bottom);
		Rectangle current = new(left, top, right - left, bottom - top);
		Rectangle previous = _mapLightCurrentArea;
		_mapLightCurrentArea = current;
		Player player = Main.LocalPlayer;
		const int PlayerJumpPixels = MapLightJumpTiles * 16;
		bool playerJumped = _mapLightLastPlayer is Vector2 previousPlayer &&
			Vector2.DistanceSquared(player.Center, previousPlayer) > PlayerJumpPixels * PlayerJumpPixels;
		int cameraStep = Lighting.UsingNewLighting ? MapLightJumpTiles : LegacyMapLightJumpTiles;
		bool cameraJumped = !previous.IsEmpty &&
			(Math.Abs(current.Left - previous.Left) > cameraStep || Math.Abs(current.Top - previous.Top) > cameraStep ||
			Math.Abs(current.Width - previous.Width) > 2 || Math.Abs(current.Height - previous.Height) > 2);
		_mapLightWaitForPlayer |= playerJumped;
		_mapLightLastPlayer = player.Center;
		if (_mapLightWaitForPlayer && player.active && !player.dead && current.Contains((player.Center / 16f).ToPoint()))
			_mapLightWaitForPlayer = false;

		bool sectionsArrived = TrackMapLightSections(current);
		if (_mapLightNeedsClear || playerJumped || cameraJumped || sectionsArrived || _mapLightMode != Lighting.Mode)
		{
			Lighting.Clear();
			if (!Lighting.UsingNewLighting)
				Main.renderCount = LegacyLighting.RenderPhases;
			_mapLightMode = Lighting.Mode;
			_mapLightNeedsClear = false;
			_mapLightPassesRemaining = MapLightRecoveryPasses;
		}

		// 现代引擎的 Clear 保留处理矩形和阶段。经过一轮才允许用新矩形导出。
		// renderNow 和闪电的预跑可能还持有上一帧的 firstTile/lastTile。
		return _mapLightPassesRemaining > 0 ? current : requested;
	}

	private bool TrackMapLightSections(Rectangle area)
	{
		bool arrived = false;
		if (UsesRemoteWindowState && _window is ActiveWindow window && Main.sectionManager is WorldSections sections)
		{
			foreach (Point missing in _mapLightMissingSections)
				arrived |= sections.SectionLoaded(missing.X, missing.Y);
			_mapLightMissingSections.Clear();

			area.Inflate(MapLightSectionPadding, MapLightSectionPadding);
			area = Rectangle.Intersect(area, new Rectangle(0, 0, window.Width, window.Height));
			if (area.Width > 0 && area.Height > 0)
			{
				for (int x = area.Left / _geometry.Width; x <= (area.Right - 1) / _geometry.Width; x++)
				for (int y = area.Top / _geometry.Height; y <= (area.Bottom - 1) / _geometry.Height; y++)
				{
					if (window.ContainsLocal(x * _geometry.Width, y * _geometry.Height) && !sections.SectionLoaded(x, y))
						_mapLightMissingSections.Add(new Point(x, y));
				}
			}
		}
		return arrived;
	}

	private void ClipModernMapLighting(ILContext il)
	{
		ILCursor cursor = new(il);
		if (cursor.TryGotoNext(MoveType.After, instruction => instruction.MatchCall(typeof(Rectangle), nameof(Rectangle.Intersect))))
			cursor.EmitDelegate<Func<Rectangle, Rectangle>>(ClipMapLightArea);
		else
			Mod.Logger.Warn("Could not clip the modern lighting export at unloaded sections. Lighting recovery remains active.");
	}

	private void ClipLegacyMapLighting(ILContext il)
	{
		ILCursor cursor = new(il);
		if (cursor.TryGotoNext(MoveType.After, instruction => instruction.MatchStsfld<Main>(nameof(Main.mapMaxY))) &&
			cursor.TryGotoNext(MoveType.After, instruction => instruction.MatchStsfld<Main>(nameof(Main.mapMaxY))))
		{
			cursor.EmitDelegate<Action>(() =>
			{
				Rectangle area = ClipMapLightArea(new Rectangle(Main.mapMinX, Main.mapMinY,
					Main.mapMaxX - Main.mapMinX, Main.mapMaxY - Main.mapMinY));
				Main.mapMinX = area.Left;
				Main.mapMaxX = area.Right;
				Main.mapMinY = area.Top;
				Main.mapMaxY = area.Bottom;
			});
		}
		else
		{
			Mod.Logger.Warn("Could not clip the legacy lighting export at unloaded sections. Lighting recovery remains active.");
		}
	}

	private Rectangle ClipMapLightArea(Rectangle area)
	{
		Rectangle clipped = area;
		if (_mapLightClipsExport && area.Width > 0 && area.Height > 0 && !area.Intersects(_mapLightCurrentArea))
		{
			clipped = Rectangle.Empty;
		}
		else if (_mapLightClipsExport && area.Width > 0 && area.Height > 0 && _window is ActiveWindow window &&
			(!window.IsContiguous || UsesRemoteWindowState))
		{
			int width = _geometry.Width;
			int height = _geometry.Height;
			int left = area.Left / width;
			int right = (area.Right - 1) / width;
			int top = area.Top / height;
			int bottom = (area.Bottom - 1) / height;
			WorldSections? sections = Main.sectionManager;
			bool Ready(int x, int y) => window.ContainsLocal(x * width, y * height) &&
				(!UsesRemoteWindowState || (sections?.SectionLoaded(x, y) == true && !_mapLightMissingSections.Contains(new Point(x, y))));

			// 原版只接收一个矩形。边界未就绪时，从离导出中心最近的可用 section 向外扩张。
			Point center = new(area.Center.X / width, area.Center.Y / height);
			Point nearest = default;
			int nearestDistance = int.MaxValue;
			bool allReady = true;
			for (int x = left; x <= right; x++)
			for (int y = top; y <= bottom; y++)
			{
				bool ready = Ready(x, y);
				allReady &= ready;
				int distance = (x - center.X) * (x - center.X) + (y - center.Y) * (y - center.Y);
				if (ready && distance < nearestDistance)
				{
					nearest = new Point(x, y);
					nearestDistance = distance;
				}
			}
			if (!allReady && nearestDistance == int.MaxValue)
			{
				clipped = Rectangle.Empty;
			}
			else if (!allReady)
			{
				int x0 = nearest.X;
				int y0 = nearest.Y;
				int x1 = x0;
				int y1 = y0;
				bool RowReady(int y)
				{
					int x = x0;
					while (x <= x1 && Ready(x, y))
						x++;
					return x > x1;
				}
				while (x0 > left && Ready(x0 - 1, y0))
					x0--;
				while (x1 < right && Ready(x1 + 1, y0))
					x1++;
				while (y0 > top && RowReady(y0 - 1))
					y0--;
				while (y1 < bottom && RowReady(y1 + 1))
					y1++;
				clipped = Rectangle.Intersect(area, new Rectangle(x0 * width, y0 * height, (x1 - x0 + 1) * width, (y1 - y0 + 1) * height));
			}
		}
		return clipped;
	}
}
