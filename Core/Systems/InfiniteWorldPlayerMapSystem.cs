using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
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
public sealed class InfiniteWorldPlayerMapSystem : ModSystem
{
	private const int FileMagic = 1414086477;
	private const string FileMarker = "TerrariaInfiniteWorld.PlayerMap";
	private const int FileFormatVersion = 2;
	private const string MapPayloadKind = "map";
	private const string TMapPayloadKind = "tmap";
	private const string TMapExtension = ".tmap";
	private const int MaxPayloadBytes = 128 * 1024 * 1024;
	private readonly ChunkGeometry _geometry = new();
	private readonly Dictionary<ChunkCoord, Dictionary<int, MapTileData>> _tiles = new();
	private readonly Dictionary<ushort, MapTypeMapping> _typeMappings = new();

	private delegate void WorldMapLoadOrig(WorldMap self);
	private delegate void WorldMapLoadHook(WorldMapLoadOrig orig, WorldMap self);
	private delegate void WorldMapSaveOrig(WorldMap self);
	private delegate void WorldMapSaveHook(WorldMapSaveOrig orig, WorldMap self);

	private readonly record struct MapTileData(ushort Type, byte Light, byte Color);
	private readonly record struct MapTypeMapping(bool IsTile, string ModName, string Name, ushort Option);

	public override void Load()
	{
		MonoModHooks.Add(typeof(WorldMap).GetMethod(nameof(WorldMap.Load))!, new WorldMapLoadHook(WorldMapLoadDetour));
		MonoModHooks.Add(typeof(WorldMap).GetMethod(nameof(WorldMap.Save))!, new WorldMapSaveHook(WorldMapSaveDetour));
	}

	public override void ClearWorld()
	{
		_tiles.Clear();
		_typeMappings.Clear();
	}

	/// <summary>
	/// 把 <see cref="Main.Map"/> 上的当前窗口投影写回玩家地图存档。
	///
	/// 调用契约：只在窗口即将平移、以及 WorldMap.Save 钩子里调用。
	/// 世界保存路径不调用——那时 Main.Map 可能已被卸载，读它会抛 NRE。
	/// </summary>
	internal void CaptureCurrentWindow(ActiveWindow window)
	{
		if (!TryGetMapProjection(window, out int width, out int height))
		{
			return;
		}

		CaptureCurrentWindowTypeMappings();
		for (int localX = 0; localX < width; localX++)
		{
			if (!window.ContainsLocal(localX, 0))
				continue;
			long globalX = window.ToGlobalX(localX);
			int localChunkX = _geometry.GetLocalX(globalX);
			for (int y = 0; y < height; y++)
			{
				ChunkCoord coord = _geometry.GetChunkCoord(globalX, y);
				int key = localChunkX + _geometry.Width * _geometry.GetLocalY(y);
				MapTile mapTile = Main.Map![localX, y];
				if (mapTile.Light == 0)
				{
					if (_tiles.TryGetValue(coord, out Dictionary<int, MapTileData>? existing) && existing != null)
					{
						existing.Remove(key);
						if (existing.Count == 0)
						{
							_tiles.Remove(coord);
						}
					}

					continue;
				}

				GetOrCreateChunk(coord)[key] = new MapTileData(mapTile.Type, mapTile.Light, mapTile.Color);
			}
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

		if (window.Width <= 0 || window.Height <= 0 || window.Width > Main.maxTilesX || window.Height > Main.maxTilesY)
		{
			return false;
		}

		width = window.Width;
		height = window.Height;
		return true;
	}

	/// <summary>
	/// 取或建一个 chunk 的地图字典。任何路径都不把 null 写进 _tiles，
	/// 读取端因此可以假定 value 非空。
	/// </summary>
	private Dictionary<int, MapTileData> GetOrCreateChunk(ChunkCoord coord)
	{
		if (_tiles.TryGetValue(coord, out Dictionary<int, MapTileData>? chunk) && chunk != null)
		{
			return chunk;
		}

		chunk = new Dictionary<int, MapTileData>();
		_tiles[coord] = chunk;
		return chunk;
	}

	internal void RestoreCurrentWindow(ActiveWindow window)
	{
		if (!TryGetMapProjection(window, out int width, out int height))
		{
			return;
		}

		ClearWindowMap(width, height);
		for (int localX = 0; localX < width; localX++)
		{
			if (!window.ContainsLocal(localX, 0))
				continue;
			long globalX = window.ToGlobalX(localX);
			int localChunkX = _geometry.GetLocalX(globalX);
			for (int y = 0; y < height; y++)
			{
				ChunkCoord coord = _geometry.GetChunkCoord(globalX, y);
				if (!_tiles.TryGetValue(coord, out Dictionary<int, MapTileData>? chunk) || chunk == null)
				{
					continue;
				}

				int key = localChunkX + _geometry.Width * _geometry.GetLocalY(y);
				if (chunk.TryGetValue(key, out MapTileData stored))
				{
					MapTile mapTile = MapTile.Create(stored.Type, stored.Light, stored.Color);
					Main.Map!.SetTile(localX, y, ref mapTile);
				}
			}
		}
	}

	private void WorldMapLoadDetour(WorldMapLoadOrig orig, WorldMap self)
	{
		if (!CanUseInfiniteMap())
		{
			orig(self);
			return;
		}

		Lighting.Clear();
		_tiles.Clear();
		_typeMappings.Clear();
		self.Clear();
		string mapPath = GetMapPath();
		if (TryLoadMapFile(mapPath, MapPayloadKind, out Dictionary<ChunkCoord, Dictionary<int, MapTileData>> loadedTiles))
		{
			if (TryLoadTypeMappings(Path.ChangeExtension(mapPath, TMapExtension), out Dictionary<ushort, MapTypeMapping> mappings))
			{
				foreach ((ushort entry, MapTypeMapping mapping) in mappings)
				{
					_typeMappings[entry] = mapping;
				}

				ApplyTypeMappings(loadedTiles, mappings);
			}

			foreach ((ChunkCoord coord, Dictionary<int, MapTileData> chunk) in loadedTiles)
			{
				if (chunk != null)
				{
					_tiles[coord] = chunk;
				}
			}
		}

		RestoreActiveWindowProjection();
		Main.clearMap = true;
		Main.loadMap = true;
		Main.loadMapLock = true;
		Main.refreshMap = false;
	}

	private void WorldMapSaveDetour(WorldMapSaveOrig orig, WorldMap self)
	{
		if (!CanUseInfiniteMap())
		{
			orig(self);
			return;
		}

		CaptureActiveWindowProjection();
		CaptureCurrentWindowTypeMappings();
		string mapPath = GetMapPath();
		WriteFile(mapPath, MapPayloadKind, CreateMapPayload(_tiles));
		WriteFile(Path.ChangeExtension(mapPath, TMapExtension), TMapPayloadKind, CreateTypeMappingPayload());
	}

	private void CaptureActiveWindowProjection()
	{
		InfiniteWorldSystem world = ModContent.GetInstance<InfiniteWorldSystem>();
		if (world.TryGetWindowState(out InfiniteWorldWindowSyncState windowState, refreshBoundaryCoverage: false) && windowState.Initialized)
		{
			CaptureCurrentWindow(windowState.Layout!);
		}
	}

	private void RestoreActiveWindowProjection()
	{
		InfiniteWorldSystem world = ModContent.GetInstance<InfiniteWorldSystem>();
		if (world.TryGetWindowState(out InfiniteWorldWindowSyncState windowState, refreshBoundaryCoverage: false) && windowState.Initialized)
		{
			RestoreCurrentWindow(windowState.Layout!);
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
		for (int x = 0; x < width; x++)
		{
			for (int y = 0; y < height; y++)
			{
				MapTile mapTile = Main.Map![x, y];
				mapTile.Clear();
				Main.Map.SetTile(x, y, ref mapTile);
			}
		}
	}

	private void WriteFile(string path, string payloadKind, byte[] payload)
	{
		bool isCloudSave = Main.ActivePlayerFileData.IsCloudSave;
		if (!isCloudSave)
		{
			Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		}

		byte[] compressedPayload = Compress(payload);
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
		writer.Write((long)payload.Length);
		writer.Write((long)compressedPayload.Length);
		writer.Write(compressedPayload);
		writer.Flush();
		FileUtilities.WriteAllBytes(path, stream.ToArray(), isCloudSave);
	}

	private bool TryLoadMapFile(string path, string expectedPayloadKind, out Dictionary<ChunkCoord, Dictionary<int, MapTileData>> tiles)
	{
		tiles = new Dictionary<ChunkCoord, Dictionary<int, MapTileData>>();
		if (!TryReadPayload(path, expectedPayloadKind, out byte[] payload))
		{
			return false;
		}

		try
		{
			using MemoryStream stream = new(payload, writable: false);
			using BinaryReader reader = new(stream);
			int chunkCount = reader.ReadInt32();
			if (chunkCount < 0 || chunkCount > payload.Length / 16)
			{
				throw new InvalidDataException("Invalid infinite map chunk count.");
			}

			for (int i = 0; i < chunkCount; i++)
			{
				ChunkCoord coord = new(reader.ReadInt64(), reader.ReadInt32());
				int runCount = reader.ReadInt32();
				if (runCount < 0 || runCount > _geometry.Width * _geometry.Height)
				{
					throw new InvalidDataException("Invalid infinite map run count.");
				}

				Dictionary<int, MapTileData> chunk = new();
				int previousEnd = 0;
				for (int run = 0; run < runCount; run++)
				{
					int start = reader.ReadInt32();
					int length = reader.ReadUInt16();
					if (length == 0 || start < previousEnd || start < 0 || start > _geometry.Width * _geometry.Height - length)
					{
						throw new InvalidDataException("Infinite map run is outside its chunk.");
					}

					MapTileData mapTile = new(reader.ReadUInt16(), reader.ReadByte(), reader.ReadByte());
					for (int index = start; index < start + length; index++)
					{
						chunk[index] = mapTile;
					}

					previousEnd = start + length;
				}

				if (chunk.Count > 0)
				{
					tiles[coord] = chunk;
				}
			}

			if (stream.Position != stream.Length)
			{
				throw new InvalidDataException("Infinite map payload has trailing data.");
			}

			return true;
		}
		catch (Exception exception)
		{
			tiles.Clear();
			Mod.Logger.Warn($"Ignoring corrupted infinite map '{path}': {exception.Message}");
			return false;
		}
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

	private bool TryReadPayload(string path, string expectedPayloadKind, out byte[] payload)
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

			payload = Decompress(ReadExactly(reader, (int)compressedLength), (int)uncompressedLength);
			return true;
		}
		catch (Exception exception)
		{
			Mod.Logger.Warn($"Ignoring infinite map file '{path}': {exception.Message}");
			return false;
		}
	}

	private byte[] CreateMapPayload(Dictionary<ChunkCoord, Dictionary<int, MapTileData>> tiles)
	{
		using MemoryStream stream = new();
		using BinaryWriter writer = new(stream);
		writer.Write(tiles.Count);
		foreach ((ChunkCoord coord, Dictionary<int, MapTileData> chunk) in tiles)
		{
			List<(int Start, int Length, MapTileData Tile)> runs = new();
			int index = 0;
			while (index < _geometry.Width * _geometry.Height)
			{
				if (!chunk.TryGetValue(index, out MapTileData tile))
				{
					index++;
					continue;
				}

				int start = index;
				int length = 1;
				while (length < ushort.MaxValue && start + length < _geometry.Width * _geometry.Height && chunk.TryGetValue(start + length, out MapTileData next) && next == tile)
				{
					length++;
				}

				runs.Add((start, length, tile));
				index = start + length;
			}

			writer.Write(coord.X);
			writer.Write(coord.Y);
			writer.Write(runs.Count);
			foreach ((int start, int length, MapTileData tile) in runs)
			{
				writer.Write(start);
				writer.Write((ushort)length);
				writer.Write(tile.Type);
				writer.Write(tile.Light);
				writer.Write(tile.Color);
			}
		}

		writer.Flush();
		return stream.ToArray();
	}

	private void CaptureCurrentWindowTypeMappings()
	{
		if (!CanUseInfiniteMap() || Main.Map == null)
		{
			return;
		}

		for (int x = 0; x < Main.maxTilesX; x++)
		{
			for (int y = 0; y < Main.maxTilesY; y++)
			{
				MapTile mapTile = Main.Map[x, y];
				if (mapTile.Light == 0 || _typeMappings.ContainsKey(mapTile.Type))
				{
					continue;
				}

				Tile tile = Main.tile[x, y];
				if (tile.HasTile && tile.TileType >= TileID.Count && tile.TileType < TileLoader.TileCount)
				{
					ModTile? modTile = TileLoader.GetTile(tile.TileType);
					ushort baseEntry = MapHelper.tileLookup[tile.TileType];
					if (modTile != null && mapTile.Type >= baseEntry)
					{
						_typeMappings[mapTile.Type] = new MapTypeMapping(true, modTile.Mod.Name, modTile.Name, (ushort)(mapTile.Type - baseEntry));
					}
				}
				else if (tile.WallType >= WallID.Count && tile.WallType < WallLoader.WallCount)
				{
					ModWall? modWall = WallLoader.GetWall(tile.WallType);
					ushort baseEntry = MapHelper.wallLookup[tile.WallType];
					if (modWall != null && mapTile.Type >= baseEntry)
					{
						_typeMappings[mapTile.Type] = new MapTypeMapping(false, modWall.Mod.Name, modWall.Name, (ushort)(mapTile.Type - baseEntry));
					}
				}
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

	private static void ApplyTypeMappings(Dictionary<ChunkCoord, Dictionary<int, MapTileData>> tiles, Dictionary<ushort, MapTypeMapping> mappings)
	{
		foreach (Dictionary<int, MapTileData> chunk in tiles.Values)
		{
			foreach ((int key, MapTileData stored) in chunk)
			{
				if (!mappings.TryGetValue(stored.Type, out MapTypeMapping mapping))
				{
					continue;
				}

				ushort type = 0;
				if (mapping.IsTile && ModContent.TryFind<ModTile>(mapping.ModName, mapping.Name, out ModTile modTile))
				{
					ushort baseEntry = MapHelper.tileLookup[modTile.Type];
					if (baseEntry != 0 && mapping.Option <= ushort.MaxValue - baseEntry)
					{
						type = (ushort)(baseEntry + mapping.Option);
					}
				}
				else if (!mapping.IsTile && ModContent.TryFind<ModWall>(mapping.ModName, mapping.Name, out ModWall modWall))
				{
					ushort baseEntry = MapHelper.wallLookup[modWall.Type];
					if (baseEntry != 0 && mapping.Option <= ushort.MaxValue - baseEntry)
					{
						type = (ushort)(baseEntry + mapping.Option);
					}
				}

				chunk[key] = new MapTileData(type, stored.Light, stored.Color);
			}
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
