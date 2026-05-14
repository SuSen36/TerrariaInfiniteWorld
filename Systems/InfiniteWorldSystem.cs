using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using Terraria;
using Terraria.ID;
using Terraria.WorldBuilding;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.Config;
using TerrariaInfiniteWorld.Core.Segments;
using TerrariaInfiniteWorld.Core.World;
using TerrariaInfiniteWorld.Core.Worldgen;

namespace TerrariaInfiniteWorld.Systems;

public sealed class InfiniteWorldSystem : ModSystem
{
	private const int DataVersion = 1;
	private readonly ChunkGeometry _geometry = new();
	private readonly InfiniteWorldConfig _config = new();
	private readonly DirtyChunkTracker _dirtyChunks = new();
	private VanillaSegmentSettings? _segmentSettings;
	private ActiveWindow? _window;
	private FileChunkStore? _store;
	private IChunkGenerator? _generator;
	private IRedirectedWorldgenProvider? _redirectedWorldgen;
	private bool _initialized;
	private int _autosaveTimer;

	public override void ClearWorld()
	{
		_window = null;
		_store = null;
		_generator = null;
		_redirectedWorldgen = null;
		_segmentSettings = null;
		_dirtyChunks.Clear();
		_initialized = false;
		_autosaveTimer = 0;
	}

	public override void OnWorldLoad()
	{
		EnsureRuntime();
		if (_initialized)
		{
			RestoreActiveWindow();
		}
	}

	public override void PostWorldGen()
	{
		EnsureRuntime();
		if (_initialized)
		{
			return;
		}

		_initialized = true;
		FlushActiveWindow();
	}

	public override void LoadWorldData(TagCompound tag)
	{
		_initialized = tag.GetBool("initialized");
		long originX = tag.ContainsKey("originX") ? tag.GetLong("originX") : 0L;
		_window = new ActiveWindow(originX, Main.maxTilesX, Main.maxTilesY);
		EnsureRuntime();
		if (_initialized)
		{
			RestoreActiveWindow();
		}
	}

	public override void SaveWorldData(TagCompound tag)
	{
		EnsureRuntime();
		FlushActiveWindow();
		tag["version"] = DataVersion;
		tag["initialized"] = _initialized;
		tag["originX"] = _window?.OriginX ?? 0L;
	}

	public override void PreSaveAndQuit()
	{
		EnsureRuntime();
		MarkActivePlayerAreaDirty();
		FlushActiveWindow();
	}

	public override void OnWorldUnload()
	{
		if (_store != null)
		{
			FlushActiveWindow();
		}
	}

	public override void PostUpdateWorld()
	{
		if (Main.netMode == NetmodeID.MultiplayerClient || Main.dedServ)
		{
			return;
		}

		EnsureRuntime();
		TryRecenterAroundPlayer();
		MarkActivePlayerAreaDirty();

		_autosaveTimer++;
		if (_autosaveTimer >= _config.AutosaveIntervalTicks)
		{
			_autosaveTimer = 0;
			FlushActiveWindow();
		}
	}

	private void MarkActivePlayerAreaDirty()
	{
		Player player = Main.LocalPlayer;
		if (!player.active || player.dead)
		{
			return;
		}

		int left = (int)(player.position.X / 16f) - 2;
		int right = (int)((player.position.X + player.width) / 16f) + 2;
		int top = (int)(player.position.Y / 16f) - 2;
		int bottom = (int)((player.position.Y + player.height) / 16f) + 2;
		MarkLocalAreaDirty(left, top, right, bottom);
	}

	public bool TryCapturePlayerPosition(Player player, out double globalPixelX, out float pixelY)
	{
		globalPixelX = 0d;
		pixelY = 0f;
		if (!_initialized || _window == null || Main.netMode != NetmodeID.SinglePlayer || Main.dedServ || player.whoAmI != Main.myPlayer || !player.active || player.dead)
		{
			return false;
		}

		globalPixelX = (double)_window.OriginX * 16d + player.position.X;
		pixelY = player.position.Y;
		return true;
	}

	public bool TryRestorePlayerPosition(Player player, double globalPixelX, float pixelY)
	{
		if (!_initialized || Main.netMode != NetmodeID.SinglePlayer || Main.dedServ || player.whoAmI != Main.myPlayer || player.dead)
		{
			return false;
		}

		EnsureRuntime();
		if (_window == null)
		{
			return false;
		}

		long globalTileX = (long)Math.Floor(globalPixelX / 16d);
		if (!MoveWindowToContain(globalTileX))
		{
			return false;
		}

		float localPixelX = (float)(globalPixelX - (double)_window.OriginX * 16d);
		if (localPixelX < 0f || localPixelX > _window.Width * 16f - player.width)
		{
			return false;
		}

		float maxPixelY = Math.Max(0f, _window.Height * 16f - player.height);
		player.position = new Vector2(localPixelX, Math.Clamp(pixelY, 0f, maxPixelY));
		player.oldPosition = player.position + player.BlehOldPositionFixer;
		player.velocity = Vector2.Zero;
		player.fallStart = (int)(player.position.Y / 16f);
		player.fallStart2 = player.fallStart;
		Main.screenPosition = player.Center - new Vector2(Main.screenWidth / 2f, Main.screenHeight / 2f);
		return true;
	}

	private void EnsureRuntime()
	{
		_window ??= new ActiveWindow(0, Main.maxTilesX, Main.maxTilesY);
		_store ??= new FileChunkStore(GetChunkStorePath());
		_segmentSettings ??= new VanillaSegmentSettings(Main.maxTilesX, Math.Min(400, Main.maxTilesX / 8));
		_redirectedWorldgen ??= new RedirectedWorldgenProvider();
		_generator ??= new VanillaSegmentChunkGenerator(new OriginalWorldSegmentProvider(_store, _geometry, Main.maxTilesX, Main.ActiveWorldFileData?.Seed ?? Main.worldID), _geometry, _segmentSettings);
	}

	private void TryRecenterAroundPlayer()
	{
		if (_window == null || Main.gameMenu)
		{
			return;
		}

		Player player = Main.LocalPlayer;
		if (!player.active || player.dead)
		{
			return;
		}

		int playerTileX = (int)(player.Center.X / 16f);
		int direction = 0;
		if (playerTileX < _config.RecenterThresholdTiles)
		{
			direction = -1;
		}
		else if (playerTileX > _window.Width - _config.RecenterThresholdTiles)
		{
			direction = 1;
		}

		if (direction != 0)
		{
			Recenter(direction);
		}
	}

	private void Recenter(int direction)
	{
		if (_window == null)
		{
			return;
		}

		FlushActiveWindow();
		int shiftTiles = Math.Min(_config.RecenterShiftTiles, _window.Width / 3);
		long newOriginX = _window.OriginX + direction * (long)shiftTiles;
		TryGenerateExposedRange(_window.OriginX, newOriginX);
		_window.MoveOrigin(newOriginX);
		RestoreActiveWindow();
		ShiftEntities(-direction * shiftTiles * 16f);
	}

	private bool MoveWindowToContain(long globalTileX)
	{
		if (_window == null)
		{
			return false;
		}

		if (_window.ContainsGlobal(globalTileX, 0))
		{
			return true;
		}

		long oldOriginX = _window.OriginX;
		long newOriginX = globalTileX - _window.Width / 2L;
		FlushActiveWindow();
		TryGenerateExposedRange(oldOriginX, newOriginX);
		_window.MoveOrigin(newOriginX);
		RestoreActiveWindow();
		return _window.ContainsGlobal(globalTileX, 0);
	}

	private void TryGenerateExposedRange(long oldOriginX, long newOriginX)
	{
		if (_window == null || _redirectedWorldgen == null || oldOriginX == newOriginX)
		{
			return;
		}

		long left;
		long right;
		if (newOriginX > oldOriginX)
		{
			left = oldOriginX + _window.Width;
			right = newOriginX + _window.Width - 1;
		}
		else
		{
			left = newOriginX;
			right = oldOriginX - 1;
		}

		long contextOriginX = Math.Min(oldOriginX, newOriginX);
		RedirectedWorldgenContext context = new(contextOriginX, _window.Width, _window.Height, new GlobalRange(left, right), _segmentSettings?.OverlapWidth ?? 0, Main.ActiveWorldFileData?.Seed ?? Main.worldID);
		_ = _redirectedWorldgen.TryGenerate(context);
	}

	private void FlushActiveWindow()
	{
		if (_window == null || _store == null)
		{
			return;
		}

		List<ChunkCoord> activeChunks = new(EnumerateActiveChunks());
		if (_generator is IChunkGeneratorPreloader preloader)
		{
			preloader.Prepare(activeChunks, _geometry);
		}

		foreach (ChunkCoord coord in activeChunks)
		{
			if (!_dirtyChunks.IsDirty(coord) && _store.Exists(coord))
			{
				continue;
			}

			SaveChunk(CaptureChunk(coord));
		}
	}

	private void RestoreActiveWindow()
	{
		if (_window == null || _store == null || _generator == null)
		{
			return;
		}

		List<ChunkCoord> activeChunks = new(EnumerateActiveChunks());
		foreach (ChunkCoord coord in activeChunks)
		{
			bool loadedFromStore = _store.Exists(coord);
			ChunkData chunk = _store.Load(coord) ?? _generator.Generate(coord, _geometry);
			ApplyChunk(chunk);
			if (!loadedFromStore && chunk.Dirty)
			{
				SaveChunk(chunk);
			}
			else
			{
				_dirtyChunks.MarkClean(chunk.Coord);
			}
		}

		foreach (ChunkCoord coord in activeChunks)
		{
			FrameChunk(coord);
		}
	}

	private IEnumerable<ChunkCoord> EnumerateActiveChunks()
	{
		if (_window == null)
		{
			yield break;
		}

		ChunkCoord topLeft = _geometry.GetChunkCoord(_window.OriginX, 0);
		ChunkCoord bottomRight = _geometry.GetChunkCoord(_window.RightExclusive - 1, _window.Height - 1);
		for (long x = topLeft.X; x <= bottomRight.X; x++)
		{
			for (int y = topLeft.Y; y <= bottomRight.Y; y++)
			{
				yield return new ChunkCoord(x, y);
			}
		}
	}

	private ChunkData CaptureChunk(ChunkCoord coord)
	{
		ChunkData chunk = new(coord, _geometry.Width, _geometry.Height)
		{
			Generated = true
		};

		for (int x = 0; x < _geometry.Width; x++)
		{
			long globalX = _geometry.GetChunkStartX(coord) + x;
			int localX = _window!.ToLocalX(globalX);
			for (int y = 0; y < _geometry.Height; y++)
			{
				int localY = _geometry.GetChunkStartY(coord) + y;
				if (!_window.ContainsLocal(localX, localY))
				{
					continue;
				}

				chunk.SetTileWithoutDirty(x, y, TileSnapshotAdapter.Capture(Main.tile[localX, localY]));
			}
		}

		chunk.Dirty = true;
		VanillaPersistenceAdapter.Capture(chunk, _geometry, _window!);
		return chunk;
	}

	public void MarkLocalAreaDirty(int leftTile, int topTile, int rightTile, int bottomTile)
	{
		if (_window == null)
		{
			return;
		}

		leftTile = Math.Clamp(leftTile, 0, _window.Width - 1);
		rightTile = Math.Clamp(rightTile, 0, _window.Width - 1);
		topTile = Math.Clamp(topTile, 0, _window.Height - 1);
		bottomTile = Math.Clamp(bottomTile, 0, _window.Height - 1);
		if (leftTile > rightTile)
		{
			(leftTile, rightTile) = (rightTile, leftTile);
		}

		if (topTile > bottomTile)
		{
			(topTile, bottomTile) = (bottomTile, topTile);
		}

		ChunkCoord topLeft = _geometry.GetChunkCoord(_window.ToGlobalX(leftTile), topTile);
		ChunkCoord bottomRight = _geometry.GetChunkCoord(_window.ToGlobalX(rightTile), bottomTile);
		for (long x = topLeft.X; x <= bottomRight.X; x++)
		{
			for (int y = topLeft.Y; y <= bottomRight.Y; y++)
			{
				_dirtyChunks.MarkDirty(new ChunkCoord(x, y));
			}
		}
	}

	private void SaveChunk(ChunkData chunk)
	{
		_store!.Save(chunk);
		_dirtyChunks.MarkClean(chunk.Coord);
	}

	private void ApplyChunk(ChunkData chunk)
	{
		VanillaPersistenceAdapter.ClearLocalRange(chunk, _geometry, _window!);
		for (int x = 0; x < chunk.Width; x++)
		{
			long globalX = _geometry.GetChunkStartX(chunk.Coord) + x;
			int localX = _window!.ToLocalX(globalX);
			for (int y = 0; y < chunk.Height; y++)
			{
				int localY = _geometry.GetChunkStartY(chunk.Coord) + y;
				if (!_window.ContainsLocal(localX, localY))
				{
					continue;
				}

				TileSnapshotAdapter.Apply(Main.tile[localX, localY], chunk[x, y]);
			}
		}

		VanillaPersistenceAdapter.Restore(chunk, _window!);
	}

	private void FrameChunk(ChunkCoord coord)
	{
		int chunkStartY = _geometry.GetChunkStartY(coord);
		for (int x = 0; x < _geometry.Width; x++)
		{
			long globalX = _geometry.GetChunkStartX(coord) + x;
			int localX = _window!.ToLocalX(globalX);
			if (localX < 1 || localX >= Main.maxTilesX - 1)
			{
				continue;
			}

			for (int y = 0; y < _geometry.Height; y++)
			{
				int localY = chunkStartY + y;
				if (localY < 1 || localY >= Main.maxTilesY - 1 || !_window.ContainsLocal(localX, localY))
				{
					continue;
				}

				Tile tile = Main.tile[localX, localY];
				if (tile.WallType != 0)
				{
					Framing.WallFrame(localX, localY);
				}

				if (tile.HasTile && !Main.tileFrameImportant[tile.TileType])
				{
					WorldUtils.TileFrame(localX, localY);
				}
			}
		}
	}

	private static void ShiftEntities(float shiftPixels)
	{
		Vector2 offset = new(shiftPixels, 0f);
		for (int i = 0; i < Main.maxPlayers; i++)
		{
			if (Main.player[i].active)
			{
				Main.player[i].position += offset;
			}
		}

		foreach (NPC npc in Main.npc)
		{
			if (npc.active)
			{
				npc.position += offset;
			}
		}

		foreach (Item item in Main.item)
		{
			if (item.active)
			{
				item.position += offset;
			}
		}

		foreach (Projectile projectile in Main.projectile)
		{
			if (projectile.active)
			{
				projectile.position += offset;
			}
		}

		Main.screenPosition += offset;
	}

	private static string GetChunkStorePath()
	{
		string worldPath = Main.worldPathName;
		string root = string.IsNullOrEmpty(worldPath)
			? Main.SavePath
			: Path.GetDirectoryName(worldPath) ?? Main.SavePath;
		string worldName = string.IsNullOrEmpty(worldPath)
			? $"world-{Main.worldID}"
			: Path.GetFileNameWithoutExtension(worldPath);
		return Path.Combine(root, "InfiniteWorld", worldName);
	}
}
