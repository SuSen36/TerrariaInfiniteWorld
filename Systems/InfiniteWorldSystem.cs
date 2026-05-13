using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.Config;
using TerrariaInfiniteWorld.Core.Segments;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Systems;

public sealed class InfiniteWorldSystem : ModSystem
{
	private const int DataVersion = 1;
	private readonly ChunkGeometry _geometry = new();
	private readonly InfiniteWorldConfig _config = new();
	private VanillaSegmentSettings? _segmentSettings;
	private ActiveWindow? _window;
	private FileChunkStore? _store;
	private FileChunkStore? _segmentStore;
	private IChunkGenerator? _generator;
	private bool _initialized;
	private int _autosaveTimer;
	private int _terrainWaitMessageCooldown;

	public override void ClearWorld()
	{
		if (SandboxWorldGeneration.IsRunning)
		{
			return;
		}

		_window = null;
		_store = null;
		_segmentStore = null;
		_generator = null;
		_segmentSettings = null;
		_initialized = false;
		_autosaveTimer = 0;
		_terrainWaitMessageCooldown = 0;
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
		if (_terrainWaitMessageCooldown > 0)
		{
			_terrainWaitMessageCooldown--;
		}

		_autosaveTimer++;
		if (_autosaveTimer >= _config.AutosaveIntervalTicks)
		{
			_autosaveTimer = 0;
			FlushActiveWindow();
		}
	}

	private void EnsureRuntime()
	{
		_window ??= new ActiveWindow(0, Main.maxTilesX, Main.maxTilesY);
		_store ??= new FileChunkStore(GetChunkStorePath());
		_segmentStore ??= new FileChunkStore(GetSegmentStorePath());
		_segmentSettings ??= new VanillaSegmentSettings(Main.maxTilesX, Math.Min(400, Main.maxTilesX / 8));
		_generator ??= new VanillaSegmentChunkGenerator(new VanillaSandboxSegmentProvider(_store, _segmentStore, _geometry, _segmentSettings, Main.ActiveWorldFileData?.Seed ?? Main.worldID, Main.maxTilesX), _geometry, _segmentSettings);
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
		else
		{
			TryWarmupNextWindow(playerTileX);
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

		int shiftTiles = Math.Min(_config.RecenterShiftTiles, _window.Width / 3);
		long newOriginX = _window.OriginX + direction * (long)shiftTiles;
		List<ChunkCoord> exposedChunks = new(EnumerateExposedChunks(_window.OriginX, newOriginX));
		if (!EnsureChunksReady(exposedChunks))
		{
			HoldPlayerInsideWindow(direction);
			NotifyTerrainWait();
			return;
		}

		FlushActiveWindow();
		_window.MoveOrigin(newOriginX);
		RestoreActiveWindow();
		ShiftEntities(-direction * shiftTiles * 16f);
	}

	private void TryWarmupNextWindow(int playerTileX)
	{
		if (_window == null)
		{
			return;
		}

		int warmupThreshold = Math.Min(_window.Width / 2, _config.RecenterThresholdTiles + _config.RecenterShiftTiles);
		int direction = 0;
		if (playerTileX < warmupThreshold)
		{
			direction = -1;
		}
		else if (playerTileX > _window.Width - warmupThreshold)
		{
			direction = 1;
		}

		if (direction == 0)
		{
			return;
		}

		int shiftTiles = Math.Min(_config.RecenterShiftTiles, _window.Width / 3);
		long newOriginX = _window.OriginX + direction * (long)shiftTiles;
		PrepareChunks(new List<ChunkCoord>(EnumerateExposedChunks(_window.OriginX, newOriginX)));
	}

	private void PrepareChunks(IReadOnlyCollection<ChunkCoord> coords)
	{
		if (_generator is IChunkGeneratorPreloader preloader)
		{
			preloader.Prepare(coords, _geometry);
		}
	}

	private bool EnsureChunksReady(IReadOnlyCollection<ChunkCoord> coords)
	{
		if (_generator is not IChunkGenerationReadiness readiness)
		{
			return true;
		}

		return readiness.EnsureReady(coords, _geometry);
	}

	private void HoldPlayerInsideWindow(int direction)
	{
		if (_window == null)
		{
			return;
		}

		Player player = Main.LocalPlayer;
		float marginPixels = (_config.RecenterThresholdTiles + 4) * 16f;
		if (direction < 0)
		{
			player.velocity.X = Math.Max(0f, player.velocity.X);
			if (player.position.X < marginPixels)
			{
				player.position.X = marginPixels;
			}
		}
		else
		{
			player.velocity.X = Math.Min(0f, player.velocity.X);
			float rightLimit = (_window.Width * 16f) - marginPixels - player.width;
			if (player.position.X > rightLimit)
			{
				player.position.X = rightLimit;
			}
		}
	}

	private void NotifyTerrainWait()
	{
		if (_terrainWaitMessageCooldown > 0)
		{
			return;
		}

		Main.NewText("Infinite world terrain is still preparing. Please wait.", 255, 240, 20);
		_terrainWaitMessageCooldown = 180;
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
			_store.Save(CaptureChunk(coord));
		}
	}

	private void RestoreActiveWindow()
	{
		if (_window == null || _store == null || _generator == null)
		{
			return;
		}

		foreach (ChunkCoord coord in EnumerateActiveChunks())
		{
			ChunkData chunk = _store.Load(coord) ?? _generator.Generate(coord, _geometry);
			ApplyChunk(chunk);
			if (chunk.Dirty)
			{
				_store.Save(chunk);
			}
		}
	}

	private IEnumerable<ChunkCoord> EnumerateActiveChunks()
	{
		if (_window == null)
		{
			yield break;
		}

		foreach (ChunkCoord coord in EnumerateChunksInRange(_window.OriginX, _window.RightExclusive - 1, 0, _window.Height - 1))
		{
			yield return coord;
		}
	}

	private IEnumerable<ChunkCoord> EnumerateExposedChunks(long oldOriginX, long newOriginX)
	{
		if (_window == null || oldOriginX == newOriginX)
		{
			yield break;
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

		foreach (ChunkCoord coord in EnumerateChunksInRange(left, right, 0, _window.Height - 1))
		{
			yield return coord;
		}
	}

	private IEnumerable<ChunkCoord> EnumerateChunksInRange(long left, long right, int top, int bottom)
	{
		if (right < left || bottom < top)
		{
			yield break;
		}

		ChunkCoord topLeft = _geometry.GetChunkCoord(left, top);
		ChunkCoord bottomRight = _geometry.GetChunkCoord(right, bottom);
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
		return chunk;
	}

	private void ApplyChunk(ChunkData chunk)
	{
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

	private static string GetSegmentStorePath()
	{
		return Path.Combine(GetChunkStorePath(), "segments");
	}
}
