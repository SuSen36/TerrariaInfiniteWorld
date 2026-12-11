using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Terraria;
using Terraria.ID;
using Terraria.Map;
using Terraria.ModLoader;
using Terraria.Utilities;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Systems;

/// <summary>
/// 为无限世界维护玩家私有的地图存档。Main.Map 仅作为当前活动窗口的有限投影。
/// </summary>
public sealed partial class InfiniteWorldPlayerMapSystem : ModSystem
{
	private const int FileMagic = 1414086477;
	private const string FileMarker = "TerrariaInfiniteWorld.PlayerMap";
	private const int FileFormatVersion = 2;
	private const string MapPayloadKind = "map";
	private const string TMapPayloadKind = "tmap";
	private const string TMapExtension = ".tmap";
	private const int MaxPayloadBytes = 128 * 1024 * 1024;
	private readonly ChunkGeometry _geometry = new();
	private readonly object _projectionLock = new();
	private bool _movingProjection;
	private string? _deferredMapReadPath;
	private bool _mapReadRetryQueued;
	private readonly Dictionary<ChunkCoord, MapChunk> _tiles = new();
	private readonly Dictionary<ushort, MapTypeMapping> _typeMappings = new();

	private delegate void WorldMapLoadOrig(WorldMap self);
	private delegate void WorldMapLoadHook(WorldMapLoadOrig orig, WorldMap self);
	private delegate void WorldMapSaveOrig(WorldMap self);
	private delegate void WorldMapSaveHook(WorldMapSaveOrig orig, WorldMap self);

	private readonly record struct MapTypeMapping(bool IsTile, string ModName, string Name, ushort Option);

	public override void Load()
	{
		MonoModHooks.Add(typeof(WorldMap).GetMethod(nameof(WorldMap.Load))!, new WorldMapLoadHook(WorldMapLoadDetour));
		MonoModHooks.Add(typeof(WorldMap).GetMethod(nameof(WorldMap.Save))!, new WorldMapSaveHook(WorldMapSaveDetour));
	}

	public override void ClearWorld()
	{
		lock (_projectionLock)
		{
			_movingProjection = false;
			_tiles.Clear();
			_typeMappings.Clear();
		}
	}

	/// <summary>
	/// 把 <see cref="Main.Map"/> 上的当前窗口投影写回玩家地图存档。
	///
	/// 调用契约：只在窗口即将平移、以及 WorldMap.Save 钩子里调用。
	/// 世界保存路径不调用——那时 Main.Map 可能已被卸载，读它会抛 NRE。
	/// </summary>
	internal void CaptureCurrentWindow(ActiveWindow window, bool beforeMove = true)
	{
		lock (_projectionLock)
		{
			if (TryGetMapProjection(window, out int width, out int height))
			{
				WorldMap map = Main.Map!;
				int lastTop = (height - 1) / ChunkHeight * ChunkHeight;
				int tileCount = (lastTop + ChunkHeight) * ChunkWidth;
				MapTileData[] tileBuffer = ArrayPool<MapTileData>.Shared.Rent(tileCount);
				byte[] runBuffer = ArrayPool<byte>.Shared.Rent(DenseChunkBytes);
				try
				{
					Span<MapTileData> tiles = tileBuffer.AsSpan(0, tileCount);
					Span<byte> runs = runBuffer.AsSpan(0, DenseChunkBytes);
					for (int left = 0; left < width; left += ChunkWidth)
					{
						if (!window.ContainsLocal(left, 0))
							continue;
						long globalX = window.ToGlobalX(left);
						if (height - lastTop < ChunkHeight)
						{
							MapChunk last = _tiles.GetValueOrDefault(_geometry.GetChunkCoord(globalX, lastTop), MapChunk.Empty);
							last.CopyTiles(tiles[(lastTop * ChunkWidth)..]);
						}

						// 保持原投影按 X、再按 Y 的类型映射记录顺序。
						for (int x = left, right = left + ChunkWidth; x < right; x++)
						{
							for (int y = 0, key = x - left; y < height; y++, key += ChunkWidth)
							{
								MapTile tile = map[x, y];
								tiles[key] = tile.Light == 0 ? default : new MapTileData(tile.Type, tile.Light, tile.Color);
								if (tile.Light != 0 && !_typeMappings.ContainsKey(tile.Type))
									CaptureTypeMapping(Main.tile[x, y], tile.Type);
							}
						}

						for (int top = 0; top < height; top += ChunkHeight)
						{
							ChunkCoord coord = _geometry.GetChunkCoord(globalX, top);
							MapChunk previous = _tiles.GetValueOrDefault(coord, MapChunk.Empty);
							MapChunk chunk = previous.Update(tiles.Slice(top * ChunkWidth, ChunkArea), runs);
							if (chunk == previous)
								continue;
							if (chunk == MapChunk.Empty)
								_tiles.Remove(coord);
							else
								_tiles[coord] = chunk;
						}
					}
				}
				finally
				{
					ArrayPool<byte>.Shared.Return(runBuffer);
					ArrayPool<MapTileData>.Shared.Return(tileBuffer);
				}
			}
			// 后台人物保存可能落在切换布局与恢复 Main.Map 之间。
			_movingProjection = beforeMove;
		}
	}

	/// <summary>
	/// 投影可用性判定：地图未启用、未初始化、或窗口比地图大时都不能读写。
	/// 所有对 Main.Map 的索引访问必须先过这一关。
	/// </summary>
	private bool TryGetMapProjection(ActiveWindow window, out int width, out int height)
	{
		width = 0;
		height = 0;
		if (!CanUseInfiniteMap() || Main.Map == null)
		{
			return false;
		}

		if (window.Width <= 0 || window.Height <= 0 || window.Width > Main.Map.MaxWidth || window.Height > Main.Map.MaxHeight || window.Width > Main.maxTilesX || window.Height > Main.maxTilesY)
		{
			return false;
		}

		width = window.Width;
		height = window.Height;
		return true;
	}

	internal void RestoreCurrentWindow(ActiveWindow window, bool alreadyCleared = false)
	{
		lock (_projectionLock)
		{
			if (TryGetMapProjection(window, out int width, out int height))
			{
				WorldMap map = Main.Map!;
				if (!alreadyCleared)
					ClearWindowMap(width, height);
				for (int left = 0; left < width; left += ChunkWidth)
				{
					if (!window.ContainsLocal(left, 0))
						continue;
					long globalX = window.ToGlobalX(left);
					for (int top = 0; top < height; top += ChunkHeight)
					{
						ChunkCoord coord = _geometry.GetChunkCoord(globalX, top);
						if (_tiles.TryGetValue(coord, out MapChunk? chunk))
							chunk.Restore(map, (left, top, Math.Min(height - top, ChunkHeight)));
					}
				}
			}
			_movingProjection = false;
		}
	}

	private void WorldMapLoadDetour(WorldMapLoadOrig orig, WorldMap self)
	{
		lock (_projectionLock)
		{
			bool infiniteMap = CanUseInfiniteMap();
			bool probeBeforeLayout = !infiniteMap && Main.netMode == NetmodeID.MultiplayerClient && Main.mapEnabled && !string.IsNullOrEmpty(Main.playerPathName);
			string? mapPath = infiniteMap || probeBeforeLayout ? GetMapPath() : null;
			bool infiniteSignature = false;
			// 首次进服时 WorldMap.Load 早于服务端布局。先识别文件，布局到达后再投影。
			if (mapPath != null && (probeBeforeLayout || _deferredMapReadPath == mapPath))
			{
				try
				{
					bool cloud = Main.ActivePlayerFileData.IsCloudSave;
					if (FileUtilities.Exists(mapPath, cloud))
					{
						byte[] signature = new byte[sizeof(int)];
						FileUtilities.Read(mapPath, signature, signature.Length, cloud);
						infiniteSignature = BitConverter.ToInt32(signature) == FileMagic;
					}
				}
				catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
				{
					_deferredMapReadPath = mapPath;
					Mod.Logger.Warn($"Deferring player map load '{mapPath}': {exception.Message}");
					return;
				}
				infiniteMap |= infiniteSignature;
			}
			if (!infiniteMap)
			{
				orig(self);
				if (mapPath != null)
					_deferredMapReadPath = null;
				return;
			}

			_movingProjection = false;
			Lighting.Clear();
			_tiles.Clear();
			_typeMappings.Clear();
			self.Clear();
			if (TryLoadMapFile(mapPath!, MapPayloadKind, out Dictionary<ChunkCoord, MapChunk> loadedTiles))
			{
				if (TryLoadTypeMappings(Path.ChangeExtension(mapPath, TMapExtension), out Dictionary<ushort, MapTypeMapping> mappings))
				{
					foreach ((ushort entry, MapTypeMapping mapping) in mappings)
					{
						_typeMappings[entry] = mapping;
					}

					ApplyTypeMappings(loadedTiles, mappings);
				}

				foreach ((ChunkCoord coord, MapChunk chunk) in loadedTiles)
				{
					if (chunk != null)
					{
						_tiles[coord] = chunk;
					}
				}
			}
			else if (infiniteSignature)
			{
				_deferredMapReadPath = mapPath;
				return;
			}
			_deferredMapReadPath = null;

			InfiniteWorldSystem world = ModContent.GetInstance<InfiniteWorldSystem>();
			if (world.TryGetWindowState(out InfiniteWorldWindowSyncState state, refreshBoundaryCoverage: false) && state.Initialized)
				RestoreCurrentWindow(state.Layout!, alreadyCleared: true);
		}
		Main.clearMap = true;
		Main.loadMap = true;
		Main.loadMapLock = true;
		Main.refreshMap = false;
	}

	private void WorldMapSaveDetour(WorldMapSaveOrig orig, WorldMap self)
	{
		KeyValuePair<ChunkCoord, MapChunk>[]? mapChunks = null;
		byte[]? typePayload = null;
		string? mapPath = null;
		bool forwardToVanilla = false;
		lock (_projectionLock)
		{
			if (_deferredMapReadPath is string deferredPath && !string.IsNullOrEmpty(Main.playerPathName) && GetMapPath() == deferredPath)
			{
				// Save 可从后台调用，重试加载需要在主线程恢复地图投影。
				if (Main.mapEnabled && !_mapReadRetryQueued)
				{
					_mapReadRetryQueued = true;
					Main.QueueMainThreadAction(() =>
					{
						lock (_projectionLock)
						{
							_mapReadRetryQueued = false;
							if (Main.mapEnabled && _deferredMapReadPath == deferredPath && Main.Map == self && !string.IsNullOrEmpty(Main.playerPathName) && GetMapPath() == deferredPath)
								self.Load();
						}
					});
				}
			}
			else if (CanUseInfiniteMap())
			{
				mapPath = GetMapPath();
				InfiniteWorldSystem world = ModContent.GetInstance<InfiniteWorldSystem>();
				if (!_movingProjection && world.TryGetWindowState(out InfiniteWorldWindowSyncState state, refreshBoundaryCoverage: false) && state.Initialized)
					CaptureCurrentWindow(state.Layout!, beforeMove: false);
				mapChunks = _tiles.ToArray();
				typePayload = CreateTypeMappingPayload();
			}
			else
			{
				forwardToVanilla = true;
			}
		}
		if (forwardToVanilla)
			orig(self);
		else if (mapPath != null)
		{
			try
			{
				(byte[] Payload, int UncompressedLength) mapPayload = CreateMapPayload(mapChunks!);
				int typeLength = typePayload!.Length;
				if (typeLength > MaxPayloadBytes)
					throw new InvalidDataException($"Infinite map type data exceeds the v2 uncompressed limit of {MaxPayloadBytes} bytes.");
				byte[] compressedTypes = Compress(typePayload);
				if (compressedTypes.Length > MaxPayloadBytes)
					throw new InvalidDataException($"Infinite map type data exceeds the v2 compressed limit of {MaxPayloadBytes} bytes.");

				WriteFile(mapPath, MapPayloadKind, mapPayload);
				WriteFile(Path.ChangeExtension(mapPath, TMapExtension), TMapPayloadKind, (compressedTypes, typeLength));
			}
			catch (InvalidDataException exception)
			{
				Mod.Logger.Error($"Could not save infinite player map '{mapPath}': {exception.Message}");
			}
		}
	}

	private bool CanUseInfiniteMap()
	{
		return !Main.dedServ && Main.mapEnabled && ModContent.GetInstance<InfiniteWorldSystem>().IsInfiniteWorld && !string.IsNullOrEmpty(Main.playerPathName);
	}

	private static string GetMapPath()
	{
		string directory = Main.playerPathName.Substring(0, Main.playerPathName.Length - 4) + Path.DirectorySeparatorChar;
		return Main.ActiveWorldFileData.UseGuidAsMapName
			? directory + Main.ActiveWorldFileData.UniqueId + ".map"
			: directory + Main.worldID + ".map";
	}

	private static void ClearWindowMap(int width, int height)
	{
		WorldMap map = Main.Map!;
		if (map.MaxWidth == width && map.MaxHeight == height)
		{
			map.Clear();
		}
		else
		{
			MapTile empty = default;
			for (int x = 0; x < width; x++)
			{
				for (int y = 0; y < height; y++)
					map.SetTile(x, y, ref empty);
			}
		}
	}

	private void WriteFile(string path, string payloadKind, (byte[] Data, int UncompressedLength) payload)
	{
		if (payload.UncompressedLength < 0 || payload.UncompressedLength > MaxPayloadBytes || payload.Data.Length > MaxPayloadBytes)
			throw new InvalidDataException($"Infinite player map payload exceeds the v2 size limit of {MaxPayloadBytes} bytes.");

		bool isCloudSave = Main.ActivePlayerFileData.IsCloudSave;
		if (!isCloudSave)
		{
			Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		}

		using MemoryStream stream = new();
		using BinaryWriter writer = new(stream);
		writer.Write(FileMagic);
		writer.Write(FileMarker);
		writer.Write(FileFormatVersion);
		writer.Write(payloadKind);
		writer.Write(Main.worldID);
		writer.Write(Main.ActiveWorldFileData.UniqueId.ToByteArray());
		writer.Write(_geometry.Width);
		writer.Write(_geometry.Height);
		writer.Write((long)payload.UncompressedLength);
		writer.Write((long)payload.Data.Length);
		writer.Write(payload.Data);
		writer.Flush();
		FileUtilities.WriteAllBytes(path, stream.ToArray(), isCloudSave);
	}

	private bool TryLoadMapFile(string path, string expectedPayloadKind, out Dictionary<ChunkCoord, MapChunk> tiles)
	{
		Dictionary<ChunkCoord, MapChunk> loaded = new();
		bool success = TryReadPayload(path, expectedPayloadKind, out _, (reader, length) =>
		{
			int chunkCount = reader.ReadInt32();
			int remaining = length - sizeof(int);
			if (remaining < 0 || chunkCount < 0 || chunkCount > remaining / ChunkHeaderBytes)
				throw new InvalidDataException("Invalid infinite map chunk count.");

			byte[] buffer = ArrayPool<byte>.Shared.Rent(MaxRunBytes);
			try
			{
				for (int i = 0; i < chunkCount; i++)
				{
					if (remaining < ChunkHeaderBytes)
						throw new InvalidDataException("Incomplete infinite map chunk header.");
					ChunkCoord coord = new(reader.ReadInt64(), reader.ReadInt32());
					int runCount = reader.ReadInt32();
					remaining -= ChunkHeaderBytes;
					if (runCount < 0 || runCount > ChunkArea || runCount > remaining / RunBytes)
						throw new InvalidDataException("Invalid infinite map run count.");
					int bytes = runCount * RunBytes;
					Span<byte> runs = buffer.AsSpan(0, bytes);
					reader.BaseStream.ReadExactly(runs);
					MapChunk chunk = MapChunk.Read(runs);
					if (chunk != MapChunk.Empty)
						loaded[coord] = chunk;
					remaining -= bytes;
				}
			}
			finally
			{
				ArrayPool<byte>.Shared.Return(buffer);
			}

			if (remaining != 0 || reader.BaseStream.ReadByte() != -1)
				throw new InvalidDataException("Infinite map payload does not match its declared length.");
		});
		if (!success)
			loaded.Clear();
		tiles = loaded;
		return success;
	}

	private bool TryLoadTypeMappings(string path, out Dictionary<ushort, MapTypeMapping> mappings)
	{
		mappings = new Dictionary<ushort, MapTypeMapping>();
		if (!TryReadPayload(path, TMapPayloadKind, out byte[] payload))
		{
			return false;
		}

		try
		{
			using MemoryStream stream = new(payload, writable: false);
			using BinaryReader reader = new(stream);
			int count = reader.ReadInt32();
			if (count < 0 || count > ushort.MaxValue)
			{
				throw new InvalidDataException("Invalid infinite tmap mapping count.");
			}

			for (int i = 0; i < count; i++)
			{
				ushort entry = reader.ReadUInt16();
				bool isTile = reader.ReadBoolean();
				string modName = reader.ReadString();
				string name = reader.ReadString();
				ushort option = reader.ReadUInt16();
				mappings[entry] = new MapTypeMapping(isTile, modName, name, option);
			}

			if (stream.Position != stream.Length)
			{
				throw new InvalidDataException("Infinite tmap payload has trailing data.");
			}

			return true;
		}
		catch (Exception exception)
		{
			mappings.Clear();
			Mod.Logger.Warn($"Ignoring corrupted infinite tmap '{path}': {exception.Message}");
			return false;
		}
	}

	private bool TryReadPayload(string path, string expectedPayloadKind, out byte[] payload, Action<BinaryReader, int>? readPayload = null)
	{
		payload = Array.Empty<byte>();
		bool isCloudSave = Main.ActivePlayerFileData.IsCloudSave;
		if (!FileUtilities.Exists(path, isCloudSave))
		{
			return false;
		}

		try
		{
			using MemoryStream stream = new(FileUtilities.ReadAllBytes(path, isCloudSave), writable: false);
			using BinaryReader reader = new(stream);
			if (reader.ReadInt32() != FileMagic || reader.ReadString() != FileMarker || reader.ReadInt32() != FileFormatVersion || reader.ReadString() != expectedPayloadKind || reader.ReadInt32() != Main.worldID)
			{
				throw new InvalidDataException("File is not an infinite player map for the active world.");
			}

			if (new Guid(ReadExactly(reader, 16)) != Main.ActiveWorldFileData.UniqueId || reader.ReadInt32() != _geometry.Width || reader.ReadInt32() != _geometry.Height)
			{
				throw new InvalidDataException("Infinite player map identity or chunk geometry does not match the active world.");
			}

			long uncompressedLength = reader.ReadInt64();
			long compressedLength = reader.ReadInt64();
			if (uncompressedLength < 0 || uncompressedLength > MaxPayloadBytes || compressedLength < 0 || compressedLength > MaxPayloadBytes || compressedLength != stream.Length - stream.Position)
			{
				throw new InvalidDataException("Infinite player map payload lengths are invalid.");
			}

			if (readPayload == null)
				payload = Decompress(ReadExactly(reader, (int)compressedLength), (int)uncompressedLength);
			else
			{
				using DeflateStream deflate = new(stream, CompressionMode.Decompress);
				using BufferedStream buffered = new(deflate);
				using BinaryReader payloadReader = new(buffered);
				readPayload(payloadReader, (int)uncompressedLength);
			}
			return true;
		}
		catch (Exception exception)
		{
			Mod.Logger.Warn($"Ignoring infinite map file '{path}': {exception.Message}");
			return false;
		}
	}

	private static (byte[] Payload, int UncompressedLength) CreateMapPayload(KeyValuePair<ChunkCoord, MapChunk>[] chunks)
	{
		using MemoryStream stream = new();
		int length = sizeof(int);
		byte[] buffer = ArrayPool<byte>.Shared.Rent(MaxRunBytes);
		try
		{
			using DeflateStream deflate = new(stream, CompressionLevel.Optimal, leaveOpen: true);
			using BinaryWriter writer = new(deflate);
			writer.Write(chunks.Length);
			foreach ((ChunkCoord coord, MapChunk chunk) in chunks)
			{
				writer.Write(coord.X);
				writer.Write(coord.Y);
				length += ChunkHeaderBytes + chunk.Write(writer, buffer);
				if (length > MaxPayloadBytes)
					throw new InvalidDataException($"Infinite map tiles exceed the v2 uncompressed limit of {MaxPayloadBytes} bytes.");
			}
		}
		finally
		{
			ArrayPool<byte>.Shared.Return(buffer);
		}
		if (stream.Length > MaxPayloadBytes)
			throw new InvalidDataException($"Infinite map tiles exceed the v2 compressed limit of {MaxPayloadBytes} bytes.");
		return (stream.ToArray(), length);
	}

	private void CaptureTypeMapping(Tile tile, ushort mapType)
	{
		if (tile.HasTile && tile.TileType >= TileID.Count && tile.TileType < TileLoader.TileCount)
		{
			ModTile? modTile = TileLoader.GetTile(tile.TileType);
			ushort baseEntry = MapHelper.tileLookup[tile.TileType];
			if (modTile != null && mapType >= baseEntry)
			{
				_typeMappings[mapType] = new MapTypeMapping(true, modTile.Mod.Name, modTile.Name, (ushort)(mapType - baseEntry));
			}
		}
		else if (tile.WallType >= WallID.Count && tile.WallType < WallLoader.WallCount)
		{
			ModWall? modWall = WallLoader.GetWall(tile.WallType);
			ushort baseEntry = MapHelper.wallLookup[tile.WallType];
			if (modWall != null && mapType >= baseEntry)
			{
				_typeMappings[mapType] = new MapTypeMapping(false, modWall.Mod.Name, modWall.Name, (ushort)(mapType - baseEntry));
			}
		}
	}

	private byte[] CreateTypeMappingPayload()
	{
		using MemoryStream stream = new();
		using BinaryWriter writer = new(stream);
		writer.Write(_typeMappings.Count);
		foreach ((ushort entry, MapTypeMapping mapping) in _typeMappings)
		{
			writer.Write(entry);
			writer.Write(mapping.IsTile);
			writer.Write(mapping.ModName);
			writer.Write(mapping.Name);
			writer.Write(mapping.Option);
		}

		writer.Flush();
		return stream.ToArray();
	}

	private static void ApplyTypeMappings(Dictionary<ChunkCoord, MapChunk> tiles, Dictionary<ushort, MapTypeMapping> mappings)
	{
		if (mappings.Count != 0)
		{
			ushort[] types = new ushort[ushort.MaxValue + 1];
			for (int i = 0; i < types.Length; i++)
				types[i] = (ushort)i;

			foreach ((ushort entry, MapTypeMapping mapping) in mappings)
			{
				ushort baseEntry = 0;
				if (mapping.IsTile && ModContent.TryFind<ModTile>(mapping.ModName, mapping.Name, out ModTile modTile))
					baseEntry = MapHelper.tileLookup[modTile.Type];
				else if (!mapping.IsTile && ModContent.TryFind<ModWall>(mapping.ModName, mapping.Name, out ModWall modWall))
					baseEntry = MapHelper.wallLookup[modWall.Type];

				types[entry] = baseEntry != 0 && mapping.Option <= ushort.MaxValue - baseEntry ? (ushort)(baseEntry + mapping.Option) : (ushort)0;
			}

			foreach ((ChunkCoord coord, MapChunk chunk) in tiles)
				tiles[coord] = chunk.RemapTypes(types);
		}
	}

	private static byte[] ReadExactly(BinaryReader reader, int length)
	{
		byte[] bytes = reader.ReadBytes(length);
		if (bytes.Length != length)
		{
			throw new EndOfStreamException();
		}

		return bytes;
	}

	private static byte[] Compress(byte[] payload)
	{
		using MemoryStream stream = new();
		using (DeflateStream deflate = new(stream, CompressionLevel.Optimal, leaveOpen: true))
		{
			deflate.Write(payload, 0, payload.Length);
		}

		return stream.ToArray();
	}

	private static byte[] Decompress(byte[] compressedPayload, int expectedLength)
	{
		byte[] payload = new byte[expectedLength];
		using MemoryStream input = new(compressedPayload, writable: false);
		using DeflateStream deflate = new(input, CompressionMode.Decompress);
		int offset = 0;
		while (offset < payload.Length)
		{
			int read = deflate.Read(payload, offset, payload.Length - offset);
			if (read == 0)
			{
				throw new InvalidDataException("Infinite map payload ended before its declared length.");
			}

			offset += read;
		}

		if (deflate.ReadByte() != -1)
		{
			throw new InvalidDataException("Infinite map payload exceeds its declared length.");
		}

		return payload;
	}
}
