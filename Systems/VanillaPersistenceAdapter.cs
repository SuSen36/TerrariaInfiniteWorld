using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.GameContent.Tile_Entities;
using Terraria.ID;
using Terraria.Map;
using Terraria.ModLoader;
using Terraria.ModLoader.Default;
using Terraria.ModLoader.IO;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.Persistence;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Systems;

/// <summary>NPC 持久化唯一键，用于识别跨 chunk 移动的城镇 NPC。</summary>
internal readonly record struct NpcPersistenceKey(string Mod, string Name, int NetId, long GlobalTileX, int TileY);

/// <summary>
/// 原版持久化适配器。在 chunk 加载/卸载时，在原版数据结构（Main.chest、
/// Main.sign、TileEntity 等）和 chunk 持久化列表之间进行双向同步。
/// </summary>
// TODO: Capture/Restore 方法众多，可通过泛型或委托模式减少重复代码
internal static class VanillaPersistenceAdapter
{
	private const int LiquidUpdatePadding = 5;
	private static readonly Dictionary<GlobalTilePosition, StoredUnloadedBlockData> UnloadedModBlockData = new();
	private static readonly Dictionary<ushort, string> UnloadedTilePlaceholderFullNames = new();
	private static HashSet<int>? RoomNeedTileIds;
	private static string? UnloadedWallFullName;

	public static void Capture(ChunkData chunk, ChunkGeometry geometry, ActiveWindow window)
	{
		List<StoredLiquid> deferredLiquids = GetDeferredLiquidUpdates(chunk.Liquids);
		chunk.Chests.Clear();
		chunk.Signs.Clear();
		chunk.TileEntities.Clear();
		chunk.PressurePlates.Clear();
		chunk.Npcs.Clear();
		chunk.MapTiles.Clear();
		chunk.ModTiles.Clear();
		chunk.ModContainers.Clear();
		chunk.Liquids.Clear();
		chunk.LiquidBuffers.Clear();

		long chunkLeft = geometry.GetChunkStartX(chunk.Coord);
		long chunkRight = chunkLeft + geometry.Width - 1L;
		int chunkTop = geometry.GetChunkStartY(chunk.Coord);
		int chunkBottom = chunkTop + geometry.Height - 1;
		CaptureChests(chunk, window, chunkLeft, chunkRight, chunkTop, chunkBottom);
		CaptureSigns(chunk, window, chunkLeft, chunkRight, chunkTop, chunkBottom);
		CaptureTileEntities(chunk, window, chunkLeft, chunkRight, chunkTop, chunkBottom);
		CapturePressurePlates(chunk, window, chunkLeft, chunkRight, chunkTop, chunkBottom);
		CaptureNpcs(chunk, window, chunkLeft, chunkRight, chunkTop, chunkBottom);
		CaptureMapTiles(chunk, geometry, window, chunkLeft, chunkRight);
		CaptureModTiles(chunk, geometry, window, chunkLeft, chunkRight);
		CaptureModContainers(chunk, geometry, window, chunkLeft, chunkRight, chunkTop, chunkBottom);
		CaptureLiquids(chunk, window, chunkLeft, chunkRight, chunkTop, chunkBottom);
		foreach (StoredLiquid deferredLiquid in deferredLiquids)
		{
			if (!ContainsLiquidUpdate(chunk.Liquids, deferredLiquid.GlobalX, deferredLiquid.Y))
			{
				chunk.Liquids.Add(deferredLiquid);
			}
		}
		CaptureLiquidBuffers(chunk, window, chunkLeft, chunkRight, chunkTop, chunkBottom);
	}

	public static void ClearLocalRange(ChunkData chunk, ChunkGeometry geometry, ActiveWindow window, IReadOnlySet<NpcPersistenceKey>? carriedNpcs = null)
	{
		long chunkLeft = geometry.GetChunkStartX(chunk.Coord);
		long chunkRight = chunkLeft + geometry.Width - 1L;
		int chunkTop = geometry.GetChunkStartY(chunk.Coord);
		int chunkBottom = chunkTop + geometry.Height - 1;
		ClearChests(window, chunkLeft, chunkRight, chunkTop, chunkBottom);
		ClearSigns(window, chunkLeft, chunkRight, chunkTop, chunkBottom);
		ClearTileEntities(window, chunkLeft, chunkRight, chunkTop, chunkBottom);
		ClearPressurePlates(window, chunkLeft, chunkRight, chunkTop, chunkBottom);
		ClearNpcs(window, chunkLeft, chunkRight, chunkTop, chunkBottom, carriedNpcs);
		ClearMapTiles(chunk, geometry, window, chunkLeft, chunkRight);
		ClearModTiles(chunk, geometry, window, chunkLeft, chunkRight);
		ClearLiquids(window, chunkLeft, chunkRight, chunkTop, chunkBottom);
		ClearLiquidBuffers(window, chunkLeft, chunkRight, chunkTop, chunkBottom);
	}

	public static void Restore(ChunkData chunk, ActiveWindow window, IReadOnlySet<NpcPersistenceKey>? carriedNpcs = null)
	{
		RestoreChests(chunk, window);
		RestoreSigns(chunk, window);
		RestoreTileEntities(chunk, window);
		RestorePressurePlates(chunk, window);
		RestoreNpcs(chunk, window, carriedNpcs);
		RestoreMapTiles(chunk, window);
		RestoreModTiles(chunk, window);
		RestoreModContainers(chunk, window);
		RestoreLiquids(chunk, window);
		RestoreLiquidBuffers(chunk, window);
	}

	public static void RemoveUnsafeLiquidUpdates()
	{
		for (int i = Liquid.numLiquid - 1; i >= 0; i--)
		{
			Liquid liquid = Main.liquid[i];
			if (liquid == null || !IsSafeLiquidUpdateLocation(liquid.x, liquid.y))
			{
				RemoveLiquidAt(i);
			}
		}

		for (int i = LiquidBuffer.numLiquidBuffer - 1; i >= 0; i--)
		{
			LiquidBuffer liquidBuffer = Main.liquidBuffer[i];
			if (liquidBuffer == null || !IsSafeLiquidUpdateLocation(liquidBuffer.x, liquidBuffer.y))
			{
				RemoveLiquidBufferAt(i);
			}
		}
	}

	public static HashSet<NpcPersistenceKey> CaptureActiveNpcKeys(ActiveWindow window)
	{
		HashSet<NpcPersistenceKey> keys = new();
		for (int i = 0; i < Main.npc.Length; i++)
		{
			NPC npc = Main.npc[i];
			if (!npc.active || !NPCLoader.SavesAndLoads(npc))
			{
				continue;
			}

			int tileX = (int)(npc.position.X / 16f);
			int tileY = (int)(npc.position.Y / 16f);
			if (!window.ContainsLocal(tileX, tileY))
			{
				continue;
			}

			keys.Add(CreateNpcKey(npc, window.ToGlobalX(tileX), tileY));
		}

		return keys;
	}

	private static void CaptureChests(ChunkData chunk, ActiveWindow window, long chunkLeft, long chunkRight, int chunkTop, int chunkBottom)
	{
		for (int i = 0; i < Main.chest.Length; i++)
		{
			Chest chest = Main.chest[i];
			if (chest == null || !window.ContainsLocal(chest.x, chest.y))
			{
				continue;
			}

			long globalX = window.ToGlobalX(chest.x);
			if (!IsWithinChunkBounds(globalX, chest.y, chunkLeft, chunkRight, chunkTop, chunkBottom))
			{
				continue;
			}

			chunk.Chests.Add(new StoredChest
			{
				GlobalX = globalX,
				Y = chest.y,
				Name = chest.name ?? string.Empty,
				Items = CaptureItems(chest.item)
			});
		}
	}

	private static void CaptureSigns(ChunkData chunk, ActiveWindow window, long chunkLeft, long chunkRight, int chunkTop, int chunkBottom)
	{
		for (int i = 0; i < Main.sign.Length; i++)
		{
			Sign sign = Main.sign[i];
			if (sign == null || sign.text == null || !window.ContainsLocal(sign.x, sign.y))
			{
				continue;
			}

			long globalX = window.ToGlobalX(sign.x);
			if (!IsWithinChunkBounds(globalX, sign.y, chunkLeft, chunkRight, chunkTop, chunkBottom))
			{
				continue;
			}

			chunk.Signs.Add(new StoredSign
			{
				GlobalX = globalX,
				Y = sign.y,
				Text = sign.text
			});
		}
	}

	private static void CaptureTileEntities(ChunkData chunk, ActiveWindow window, long chunkLeft, long chunkRight, int chunkTop, int chunkBottom)
	{
		lock (TileEntity.EntityCreationLock)
		{
			foreach (TileEntity tileEntity in TileEntity.ByID.Values)
			{
				if (!window.ContainsLocal(tileEntity.Position.X, tileEntity.Position.Y))
				{
					continue;
				}

				long globalX = window.ToGlobalX(tileEntity.Position.X);
				if (!IsWithinChunkBounds(globalX, tileEntity.Position.Y, chunkLeft, chunkRight, chunkTop, chunkBottom))
				{
					continue;
				}

				TagCompound tag = SaveTileEntity(tileEntity);
				chunk.TileEntities.Add(new StoredTileEntity
				{
					HasPosition = true,
					GlobalX = globalX,
					Y = tileEntity.Position.Y,
					Tag = tag
				});
			}
		}
	}

	private static void CapturePressurePlates(ChunkData chunk, ActiveWindow window, long chunkLeft, long chunkRight, int chunkTop, int chunkBottom)
	{
		lock (PressurePlateHelper.EntityCreationLock)
		{
			foreach (Point point in PressurePlateHelper.PressurePlatesPressed.Keys)
			{
				if (!window.ContainsLocal(point.X, point.Y))
				{
					continue;
				}

				long globalX = window.ToGlobalX(point.X);
				if (!IsWithinChunkBounds(globalX, point.Y, chunkLeft, chunkRight, chunkTop, chunkBottom))
				{
					continue;
				}

				chunk.PressurePlates.Add(new StoredPressurePlate
				{
					GlobalX = globalX,
					Y = point.Y
				});
			}
		}
	}

	private static void CaptureNpcs(ChunkData chunk, ActiveWindow window, long chunkLeft, long chunkRight, int chunkTop, int chunkBottom)
	{
		for (int i = 0; i < Main.npc.Length; i++)
		{
			NPC npc = Main.npc[i];
			if (!npc.active || !NPCLoader.SavesAndLoads(npc))
			{
				continue;
			}

			int tileX = (int)(npc.position.X / 16f);
			int tileY = (int)(npc.position.Y / 16f);
			if (!window.ContainsLocal(tileX, tileY))
			{
				continue;
			}

			long globalX = window.ToGlobalX(tileX);
			if (!IsWithinChunkBounds(globalX, tileY, chunkLeft, chunkRight, chunkTop, chunkBottom))
			{
				continue;
			}

			chunk.Npcs.Add(new StoredNpc
			{
				Tag = SaveNpc(npc, globalX)
			});
		}
	}

	private static void CaptureMapTiles(ChunkData chunk, ChunkGeometry geometry, ActiveWindow window, long chunkLeft, long chunkRight)
	{
		if (Main.Map == null ||
			!TryGetChunkLocalMapBounds(chunk, geometry, window, chunkLeft, chunkRight, out int left, out int right, out int top, out int bottom))
		{
			return;
		}

		for (int x = left; x <= right; x++)
		{
			long globalX = window.ToGlobalX(x);
			for (int localY = top; localY <= bottom; localY++)
			{
				MapTile mapTile = Main.Map[x, localY];
				if (mapTile.Light == 0)
				{
					continue;
				}

				chunk.MapTiles.Add(new StoredMapTile
				{
					GlobalX = globalX,
					Y = localY,
					Type = mapTile.Type,
					Light = mapTile.Light,
					Color = mapTile.Color,
					Tag = SaveMapTile(mapTile)
				});
			}
		}
	}

	private static bool TryGetChunkLocalMapBounds(ChunkData chunk, ChunkGeometry geometry, ActiveWindow window, long chunkLeft, long chunkRight, out int left, out int right, out int top, out int bottom)
	{
		long clippedLeft = Math.Max(chunkLeft, window.OriginX);
		long clippedRight = Math.Min(chunkRight, window.RightExclusive - 1L);
		int chunkTop = geometry.GetChunkStartY(chunk.Coord);
		int chunkBottom = chunkTop + geometry.Height - 1;

		left = right = top = bottom = 0;
		if (clippedLeft > clippedRight || chunkTop >= window.Height || chunkBottom < 0)
		{
			return false;
		}

		left = window.ToLocalX(clippedLeft);
		right = window.ToLocalX(clippedRight);
		top = Math.Max(chunkTop, 0);
		bottom = Math.Min(chunkBottom, window.Height - 1);
		return true;
	}

	private static void CaptureModTiles(ChunkData chunk, ChunkGeometry geometry, ActiveWindow window, long chunkLeft, long chunkRight)
	{
		int left = window.ToLocalX(chunkLeft);
		int right = window.ToLocalX(chunkRight);
		for (int x = left; x <= right; x++)
		{
			if (x < 0 || x >= Main.maxTilesX)
			{
				continue;
			}

			long globalX = window.ToGlobalX(x);
			for (int y = 0; y < geometry.Height; y++)
			{
				int localY = geometry.GetChunkStartY(chunk.Coord) + y;
				if (!window.ContainsLocal(x, localY))
				{
					continue;
				}

				Tile tile = Main.tile[x, localY];
				if (tile == null || !ContainsModBlockId(tile))
				{
					continue;
				}

				TagCompound tag = SaveModTile(tile, globalX, localY);
				if (tag.Count == 0)
				{
					continue;
				}

				chunk.ModTiles.Add(new StoredModTileData
				{
					GlobalX = globalX,
					Y = localY,
					Tag = tag
				});
			}
		}
	}

	private static void CaptureModContainers(ChunkData chunk, ChunkGeometry geometry, ActiveWindow window, long chunkLeft, long chunkRight, int chunkTop, int chunkBottom)
	{
		CaptureMannequinEquipment(chunk, geometry, window, chunkLeft, chunkRight);
		CaptureItemFrames(chunk, window, chunkLeft, chunkRight, chunkTop, chunkBottom);
	}

	private static void CaptureMannequinEquipment(ChunkData chunk, ChunkGeometry geometry, ActiveWindow window, long chunkLeft, long chunkRight)
	{
		int left = window.ToLocalX(chunkLeft);
		int right = window.ToLocalX(chunkRight);
		for (int x = left; x <= right; x++)
		{
			if (x < 0 || x >= Main.maxTilesX)
			{
				continue;
			}

			long globalX = window.ToGlobalX(x);
			for (int y = 0; y < geometry.Height; y++)
			{
				int localY = geometry.GetChunkStartY(chunk.Coord) + y;
				if (!window.ContainsLocal(x, localY))
				{
					continue;
				}

				TagCompound tag = SaveMannequinEquipment(Main.tile[x, localY], globalX, localY);
				if (tag.Count == 0)
				{
					continue;
				}

				chunk.ModContainers.Add(new StoredModContainerData
				{
					HasPosition = true,
					GlobalX = globalX,
					Y = localY,
					Tag = tag
				});
			}
		}
	}

	private static void CaptureItemFrames(ChunkData chunk, ActiveWindow window, long chunkLeft, long chunkRight, int chunkTop, int chunkBottom)
	{
		foreach (TileEntity tileEntity in TileEntity.ByID.Values)
		{
			if (tileEntity is not TEItemFrame itemFrame || !window.ContainsLocal(itemFrame.Position.X, itemFrame.Position.Y))
			{
				continue;
			}

			long globalX = window.ToGlobalX(itemFrame.Position.X);
			if (!IsWithinChunkBounds(globalX, itemFrame.Position.Y, chunkLeft, chunkRight, chunkTop, chunkBottom))
			{
				continue;
			}

			TagCompound itemTag = ItemIO.Save(itemFrame.item);
			if (itemTag.Count == 0)
			{
				continue;
			}

			chunk.ModContainers.Add(new StoredModContainerData
			{
				HasPosition = true,
				GlobalX = globalX,
				Y = itemFrame.Position.Y,
				Tag = new TagCompound
				{
					["kind"] = "itemFrame",
					["item"] = itemTag
				}
			});
		}
	}

	private static void CaptureLiquids(ChunkData chunk, ActiveWindow window, long chunkLeft, long chunkRight, int chunkTop, int chunkBottom)
	{
		for (int i = 0; i < Liquid.numLiquid; i++)
		{
			Liquid liquid = Main.liquid[i];
			if (liquid == null || !window.ContainsLocal(liquid.x, liquid.y) || !IsSafeLiquidUpdateLocation(liquid.x, liquid.y))
			{
				continue;
			}

			long globalX = window.ToGlobalX(liquid.x);
			if (!IsWithinChunkBounds(globalX, liquid.y, chunkLeft, chunkRight, chunkTop, chunkBottom))
			{
				continue;
			}

			chunk.Liquids.Add(new StoredLiquid
			{
				GlobalX = globalX,
				Y = liquid.y,
				Kill = liquid.kill,
				Delay = liquid.delay,
				Deferred = false
			});
		}
	}

	private static void CaptureLiquidBuffers(ChunkData chunk, ActiveWindow window, long chunkLeft, long chunkRight, int chunkTop, int chunkBottom)
	{
		for (int i = 0; i < LiquidBuffer.numLiquidBuffer; i++)
		{
			LiquidBuffer liquidBuffer = Main.liquidBuffer[i];
			if (liquidBuffer == null || !window.ContainsLocal(liquidBuffer.x, liquidBuffer.y) || !IsSafeLiquidUpdateLocation(liquidBuffer.x, liquidBuffer.y))
			{
				continue;
			}

			long globalX = window.ToGlobalX(liquidBuffer.x);
			if (!IsWithinChunkBounds(globalX, liquidBuffer.y, chunkLeft, chunkRight, chunkTop, chunkBottom))
			{
				continue;
			}

			chunk.LiquidBuffers.Add(new StoredLiquidBuffer
			{
				GlobalX = globalX,
				Y = liquidBuffer.y
			});
		}
	}

	private static bool ContainsLiquidUpdate(List<StoredLiquid> liquids, long globalX, int y)
	{
		foreach (StoredLiquid liquid in liquids)
		{
			if (liquid.GlobalX == globalX && liquid.Y == y)
			{
				return true;
			}
		}

		return false;
	}

	private static List<StoredLiquid> GetDeferredLiquidUpdates(List<StoredLiquid> liquids)
	{
		List<StoredLiquid> deferredLiquids = new();
		foreach (StoredLiquid liquid in liquids)
		{
			if (liquid.Deferred)
			{
				deferredLiquids.Add(liquid);
			}
		}

		return deferredLiquids;
	}

	private static StoredItem[] CaptureItems(Item[] items)
	{
		StoredItem[] storedItems = new StoredItem[Chest.maxItems];
		for (int i = 0; i < storedItems.Length; i++)
		{
			Item item = i < items.Length ? items[i] : null;
			storedItems[i] = new StoredItem
			{
				Tag = item == null || item.IsAir
					? new TagCompound()
					: ItemIO.Save(item)
			};
		}

		return storedItems;
	}

	private static TagCompound SaveTileEntity(TileEntity tileEntity)
	{
		TagCompound tag = new()
		{
			["mod"] = "Terraria",
			["name"] = tileEntity.GetType().Name
		};

		if (tileEntity is ModTileEntity modTileEntity)
		{
			tag["mod"] = modTileEntity.Mod.Name;
			tag["name"] = modTileEntity.Name;
		}
		else
		{
			tag["type"] = tileEntity.type;
			tag["binary"] = CaptureTileEntityBinary(tileEntity);
		}

		TagCompound data = new();
		tileEntity.SaveData(data);
		if (data.Count != 0)
		{
			tag["data"] = data;
		}

		return tag;
	}

	private static TagCompound SaveNpc(NPC npc, long globalTileX)
	{
		TagCompound tag = new()
		{
			["mod"] = "Terraria",
			["name"] = NPCID.Search.GetName(npc.type),
			["globalTileX"] = globalTileX,
			["tileY"] = (int)(npc.position.Y / 16f),
			["offsetX"] = npc.position.X - (float)((int)(npc.position.X / 16f) * 16),
			["offsetY"] = npc.position.Y - (float)((int)(npc.position.Y / 16f) * 16)
		};

		if (npc.ModNPC != null)
		{
			tag["mod"] = npc.ModNPC.Mod.Name;
			tag["name"] = npc.ModNPC.Name;
			TagCompound data = new();
			npc.ModNPC.SaveData(data);
			if (data.Count != 0)
			{
				tag["data"] = data;
			}
		}
		else
		{
			tag["netID"] = npc.netID;
		}

		if (npc.townNPC)
		{
			bool homeless = npc.homeless;
			long homeGlobalX = !npc.homeless && npc.homeTileX >= 0 && npc.homeTileY >= 0
				? npc.homeTileX + (long)(globalTileX - (int)(npc.position.X / 16f))
				: -1L;
			int homeTileY = npc.homeTileY;
			if (npc.TryGetGlobalNPC(out InfiniteWorldTownNpcHome home) && home.TryGetTruth(out bool truthHomeless, out long truthHomeGlobalX, out int truthHomeTileY))
			{
				homeless = truthHomeless;
				homeGlobalX = truthHomeGlobalX;
				homeTileY = truthHomeTileY;
			}

			tag["displayName"] = npc.GivenName;
			tag["homeless"] = homeless;
			tag["homeGlobalX"] = homeGlobalX;
			tag["homeTileY"] = homeTileY;
			tag["isShimmered"] = npc.type >= NPCID.None && npc.type < NPC.ShimmeredTownNPCs.Length && NPC.ShimmeredTownNPCs[npc.type];
			tag["npcTownVariationIndex"] = npc.townNpcVariationIndex;
		}

		List<TagCompound> globalData = SaveNpcGlobals(npc);
		if (globalData.Count != 0)
		{
			tag["globalData"] = globalData;
		}

		return tag;
	}

	private static NpcPersistenceKey CreateNpcKey(NPC npc, long globalTileX, int tileY)
	{
		if (npc.ModNPC != null)
		{
			return new NpcPersistenceKey(npc.ModNPC.Mod.Name, npc.ModNPC.Name, 0, globalTileX, tileY);
		}

		return new NpcPersistenceKey("Terraria", NPCID.Search.GetName(npc.type), npc.netID, globalTileX, tileY);
	}

	private static NpcPersistenceKey CreateNpcKey(TagCompound tag)
	{
		string mod = tag.GetString("mod");
		int netId = mod == "Terraria" && tag.ContainsKey("netID") ? tag.GetInt("netID") : 0;
		return new NpcPersistenceKey(mod, tag.GetString("name"), netId, tag.GetLong("globalTileX"), tag.GetInt("tileY"));
	}

	private static List<TagCompound> SaveNpcGlobals(NPC npc)
	{
		List<TagCompound> globalData = new();
		TagCompound data = new();
		foreach (GlobalNPC globalNPC in npc.Globals)
		{
			if (globalNPC is UnloadedGlobalNPC)
			{
				continue;
			}

			globalNPC.SaveData(npc, data);
			if (data.Count == 0)
			{
				continue;
			}

			globalData.Add(new TagCompound
			{
				["mod"] = globalNPC.Mod.Name,
				["name"] = globalNPC.Name,
				["data"] = data
			});
			data = new TagCompound();
		}

		return globalData;
	}

	private static TagCompound SaveMapTile(MapTile mapTile)
	{
		return new TagCompound();
	}

	private static TagCompound SaveModTile(Tile tile, long globalX, int y)
	{
		TagCompound tag = SaveCurrentModTile(tile);
		if (TryGetUnloadedModBlockData(tile, new GlobalTilePosition(globalX, y), out StoredUnloadedBlockData unloadedData))
		{
			if (unloadedData.HasUnloadedTile)
			{
				tag["tile"] = unloadedData.Tag.GetCompound("tile");
			}

			if (unloadedData.HasUnloadedWall)
			{
				tag["wall"] = unloadedData.Tag.GetCompound("wall");
			}
		}

		return tag;
	}

	private static TagCompound SaveCurrentModTile(Tile tile)
	{
		TagCompound tag = new();
		if (TryGetModTile(tile, out ModTile modTile))
		{
			bool frameImportant = IsTileSetEnabled(Main.tileFrameImportant, tile.TileType);
			tag["tile"] = new TagCompound
			{
				["mod"] = modTile.Mod.Name,
				["name"] = modTile.Name,
				["type"] = (int)tile.TileType,
				["fallbackID"] = (int)modTile.VanillaFallbackOnModDeletion,
				["unloadedType"] = GetUnloadedTilePlaceholderFullName(tile.TileType),
				["color"] = tile.TileColor,
				["frameImportant"] = frameImportant
			};
			if (frameImportant)
			{
				TagCompound tileTag = tag.GetCompound("tile");
				tileTag["frameX"] = tile.TileFrameX;
				tileTag["frameY"] = tile.TileFrameY;
			}
		}

		if (TryGetModWall(tile, out ModWall modWall))
		{
			tag["wall"] = new TagCompound
			{
				["mod"] = modWall.Mod.Name,
				["name"] = modWall.Name,
				["type"] = (int)tile.WallType,
				["fallbackID"] = (int)modWall.VanillaFallbackOnModDeletion,
				["unloadedType"] = GetUnloadedWallFullName(),
				["color"] = tile.WallColor
			};
		}

		return tag;
	}

	private static TagCompound SaveMannequinEquipment(Tile tile, long globalX, int y)
	{
		if (tile == null || !tile.HasTile || (tile.TileType != TileID.Mannequin && tile.TileType != TileID.Womannequin) || tile.TileFrameX % 100 % 36 != 0)
		{
			return new TagCompound();
		}

		int slot = tile.TileFrameX / 100;
		int position = tile.TileFrameY / 18;
		EquipType equipType = GetArmorEquipType(position);
		if (!HasModArmor(slot, position))
		{
			return new TagCompound();
		}

		EquipTexture texture = EquipLoader.GetEquipTexture(equipType, slot);
		if (texture?.Item == null)
		{
			return new TagCompound();
		}

		return new TagCompound
		{
			["kind"] = "mannequin",
			["position"] = position,
			["mod"] = texture.Item.Mod.Name,
			["name"] = texture.Item.Name
		};
	}

	private static byte[] CaptureTileEntityBinary(TileEntity tileEntity)
	{
		using MemoryStream stream = new();
		using BinaryWriter writer = new(stream);
		TileEntity.Write(writer, tileEntity);
		return stream.ToArray();
	}

	private static void ClearChests(ActiveWindow window, long chunkLeft, long chunkRight, int chunkTop, int chunkBottom)
	{
		for (int i = 0; i < Main.chest.Length; i++)
		{
			Chest chest = Main.chest[i];
			if (chest == null || !window.ContainsLocal(chest.x, chest.y))
			{
				continue;
			}

			long globalX = window.ToGlobalX(chest.x);
			if (IsWithinChunkBounds(globalX, chest.y, chunkLeft, chunkRight, chunkTop, chunkBottom))
			{
				Main.chest[i] = null;
			}
		}
	}

	private static void ClearSigns(ActiveWindow window, long chunkLeft, long chunkRight, int chunkTop, int chunkBottom)
	{
		for (int i = 0; i < Main.sign.Length; i++)
		{
			Sign sign = Main.sign[i];
			if (sign == null || !window.ContainsLocal(sign.x, sign.y))
			{
				continue;
			}

			long globalX = window.ToGlobalX(sign.x);
			if (IsWithinChunkBounds(globalX, sign.y, chunkLeft, chunkRight, chunkTop, chunkBottom))
			{
				Main.sign[i] = null;
			}
		}
	}

	private static void ClearTileEntities(ActiveWindow window, long chunkLeft, long chunkRight, int chunkTop, int chunkBottom)
	{
		lock (TileEntity.EntityCreationLock)
		{
			List<int> ids = new();
			foreach (KeyValuePair<int, TileEntity> pair in TileEntity.ByID)
			{
				if (!window.ContainsLocal(pair.Value.Position.X, pair.Value.Position.Y))
				{
					continue;
				}

				long globalX = window.ToGlobalX(pair.Value.Position.X);
				if (IsWithinChunkBounds(globalX, pair.Value.Position.Y, chunkLeft, chunkRight, chunkTop, chunkBottom))
				{
					ids.Add(pair.Key);
				}
			}

			foreach (int id in ids)
			{
				if (TileEntity.ByID.TryGetValue(id, out TileEntity tileEntity))
				{
					TileEntity.ByPosition.Remove(tileEntity.Position);
					TileEntity.ByID.Remove(id);
				}
			}
		}
	}

	private static void ClearPressurePlates(ActiveWindow window, long chunkLeft, long chunkRight, int chunkTop, int chunkBottom)
	{
		lock (PressurePlateHelper.EntityCreationLock)
		{
			List<Point> points = new();
			foreach (Point point in PressurePlateHelper.PressurePlatesPressed.Keys)
			{
				if (!window.ContainsLocal(point.X, point.Y))
				{
					continue;
				}

				long globalX = window.ToGlobalX(point.X);
				if (IsWithinChunkBounds(globalX, point.Y, chunkLeft, chunkRight, chunkTop, chunkBottom))
				{
					points.Add(point);
				}
			}

			foreach (Point point in points)
			{
				PressurePlateHelper.PressurePlatesPressed.Remove(point);
			}
		}
	}

	private static void ClearNpcs(ActiveWindow window, long chunkLeft, long chunkRight, int chunkTop, int chunkBottom, IReadOnlySet<NpcPersistenceKey>? carriedNpcs)
	{
		for (int i = 0; i < Main.npc.Length; i++)
		{
			NPC npc = Main.npc[i];
			if (!npc.active || !NPCLoader.SavesAndLoads(npc))
			{
				continue;
			}

			int tileX = (int)(npc.position.X / 16f);
			int tileY = (int)(npc.position.Y / 16f);
			if (!window.ContainsLocal(tileX, tileY))
			{
				continue;
			}

			long globalX = window.ToGlobalX(tileX);
			if (IsWithinChunkBounds(globalX, tileY, chunkLeft, chunkRight, chunkTop, chunkBottom))
			{
				if (carriedNpcs?.Contains(CreateNpcKey(npc, globalX, tileY)) == true)
				{
					continue;
				}

				npc.active = false;
			}
		}
	}

	private static void ClearMapTiles(ChunkData chunk, ChunkGeometry geometry, ActiveWindow window, long chunkLeft, long chunkRight)
	{
		if (Main.Map == null ||
			!TryGetChunkLocalMapBounds(chunk, geometry, window, chunkLeft, chunkRight, out int left, out int right, out int top, out int bottom))
		{
			return;
		}

		for (int x = left; x <= right; x++)
		{
			for (int y = top; y <= bottom; y++)
			{
				MapTile mapTile = Main.Map[x, y];
				mapTile.Clear();
				Main.Map.SetTile(x, y, ref mapTile);
			}
		}
	}

	private static void ClearModTiles(ChunkData chunk, ChunkGeometry geometry, ActiveWindow window, long chunkLeft, long chunkRight)
	{
		int left = window.ToLocalX(chunkLeft);
		int right = window.ToLocalX(chunkRight);
		for (int x = left; x <= right; x++)
		{
			if (x < 0 || x >= Main.maxTilesX)
			{
				continue;
			}

			for (int y = 0; y < geometry.Height; y++)
			{
				int localY = geometry.GetChunkStartY(chunk.Coord) + y;
				if (!window.ContainsLocal(x, localY))
				{
					continue;
				}

				Tile tile = Main.tile[x, localY];
				if (tile == null)
				{
					continue;
				}

				if (IsModTile(tile))
				{
					tile.HasTile = false;
				}

				if (IsModWall(tile))
				{
					tile.WallType = WallID.None;
				}
			}
		}
	}

	private static void ClearLiquids(ActiveWindow window, long chunkLeft, long chunkRight, int chunkTop, int chunkBottom)
	{
		for (int i = Liquid.numLiquid - 1; i >= 0; i--)
		{
			Liquid liquid = Main.liquid[i];
			if (liquid == null || !window.ContainsLocal(liquid.x, liquid.y))
			{
				continue;
			}

			long globalX = window.ToGlobalX(liquid.x);
			if (IsWithinChunkBounds(globalX, liquid.y, chunkLeft, chunkRight, chunkTop, chunkBottom))
			{
				RemoveLiquidAt(i);
			}
		}
	}

	private static void ClearLiquidBuffers(ActiveWindow window, long chunkLeft, long chunkRight, int chunkTop, int chunkBottom)
	{
		for (int i = LiquidBuffer.numLiquidBuffer - 1; i >= 0; i--)
		{
			LiquidBuffer liquidBuffer = Main.liquidBuffer[i];
			if (liquidBuffer == null || !window.ContainsLocal(liquidBuffer.x, liquidBuffer.y))
			{
				continue;
			}

			long globalX = window.ToGlobalX(liquidBuffer.x);
			if (IsWithinChunkBounds(globalX, liquidBuffer.y, chunkLeft, chunkRight, chunkTop, chunkBottom))
			{
				RemoveLiquidBufferAt(i);
			}
		}
	}

	private static void RestoreChests(ChunkData chunk, ActiveWindow window)
	{
		foreach (StoredChest storedChest in chunk.Chests)
		{
			int localX = window.ToLocalX(storedChest.GlobalX);
			if (!window.ContainsLocal(localX, storedChest.Y))
			{
				continue;
			}

			int index = Chest.FindChest(localX, storedChest.Y);
			if (index == -1)
			{
				index = FindFreeChestIndex();
			}

			if (index == -1)
			{
				continue;
			}

			Chest chest = new()
			{
				x = localX,
				y = storedChest.Y,
				name = storedChest.Name ?? string.Empty
			};
			for (int i = 0; i < Chest.maxItems; i++)
			{
				chest.item[i] = RestoreItem(i < storedChest.Items.Length ? storedChest.Items[i] : null);
			}

			Main.chest[index] = chest;
		}
	}

	private static void RestoreSigns(ChunkData chunk, ActiveWindow window)
	{
		foreach (StoredSign storedSign in chunk.Signs)
		{
			int localX = window.ToLocalX(storedSign.GlobalX);
			if (!window.ContainsLocal(localX, storedSign.Y))
			{
				continue;
			}

			int index = Sign.ReadSign(localX, storedSign.Y, CreateIfMissing: false);
			if (index == -1)
			{
				index = FindFreeSignIndex();
			}

			if (index == -1)
			{
				continue;
			}

			Main.sign[index] = new Sign
			{
				x = localX,
				y = storedSign.Y,
				text = storedSign.Text ?? string.Empty
			};
		}
	}

	private static void RestoreTileEntities(ChunkData chunk, ActiveWindow window)
	{
		lock (TileEntity.EntityCreationLock)
		{
			foreach (StoredTileEntity storedTileEntity in chunk.TileEntities)
			{
				TagCompound tag = storedTileEntity.Tag;
				if (storedTileEntity.HasPosition)
				{
					tag["globalX"] = storedTileEntity.GlobalX;
					tag["y"] = storedTileEntity.Y;
				}

				long globalX = tag.GetLong("globalX");
				int y = tag.GetInt("y");
				int localX = window.ToLocalX(globalX);
				if (!window.ContainsLocal(localX, y))
				{
					continue;
				}

				TileEntity tileEntity = RestoreTileEntity(tag, localX, y);
				if (tileEntity == null)
				{
					continue;
				}

				if (TileEntity.ByPosition.TryGetValue(tileEntity.Position, out TileEntity existing))
				{
					TileEntity.ByID.Remove(existing.ID);
				}

				tileEntity.ID = TileEntity.AssignNewID();
				TileEntity.ByID[tileEntity.ID] = tileEntity;
				TileEntity.ByPosition[tileEntity.Position] = tileEntity;
			}
		}
	}

	private static void RestorePressurePlates(ChunkData chunk, ActiveWindow window)
	{
		lock (PressurePlateHelper.EntityCreationLock)
		{
			foreach (StoredPressurePlate storedPressurePlate in chunk.PressurePlates)
			{
				int localX = window.ToLocalX(storedPressurePlate.GlobalX);
				if (!window.ContainsLocal(localX, storedPressurePlate.Y))
				{
					continue;
				}

				PressurePlateHelper.PressurePlatesPressed[new Point(localX, storedPressurePlate.Y)] = new bool[255];
				PressurePlateHelper.NeedsFirstUpdate = true;
			}
		}
	}

	private static void RestoreNpcs(ChunkData chunk, ActiveWindow window, IReadOnlySet<NpcPersistenceKey>? carriedNpcs)
	{
		foreach (StoredNpc storedNpc in chunk.Npcs)
		{
			TagCompound tag = storedNpc.Tag;
			long globalTileX = tag.GetLong("globalTileX");
			int tileY = tag.GetInt("tileY");
			int localTileX = window.ToLocalX(globalTileX);
			if (!window.ContainsLocal(localTileX, tileY))
			{
				continue;
			}

			if (carriedNpcs?.Contains(CreateNpcKey(tag)) == true)
			{
				continue;
			}

			NPC npc = RestoreNpc(tag, localTileX, tileY, window);
			if (npc == null)
			{
				continue;
			}

			LoadNpcGlobals(npc, tag.GetList<TagCompound>("globalData"));
			InfiniteWorldSystem.AssignNpcCurrentView(npc);
		}
	}

	private static void RestoreMapTiles(ChunkData chunk, ActiveWindow window)
	{
		if (Main.Map == null)
		{
			return;
		}

		foreach (StoredMapTile storedMapTile in chunk.MapTiles)
		{
			int localX = window.ToLocalX(storedMapTile.GlobalX);
			if (!window.ContainsLocal(localX, storedMapTile.Y))
			{
				continue;
			}

			MapTile mapTile = storedMapTile.Tag.Count == 0
				? MapTile.Create(storedMapTile.Type, storedMapTile.Light, storedMapTile.Color)
				: RestoreMapTile(storedMapTile.Tag);
			Main.Map.SetTile(localX, storedMapTile.Y, ref mapTile);
		}
	}

	private static void RestoreModTiles(ChunkData chunk, ActiveWindow window)
	{
		foreach (StoredModTileData storedModTile in chunk.ModTiles)
		{
			int localX = window.ToLocalX(storedModTile.GlobalX);
			if (!window.ContainsLocal(localX, storedModTile.Y))
			{
				continue;
			}

			RestoreModTile(Main.tile[localX, storedModTile.Y], storedModTile.Tag, storedModTile.GlobalX, storedModTile.Y);
		}
	}

	private static void RestoreModContainers(ChunkData chunk, ActiveWindow window)
	{
		foreach (StoredModContainerData storedModContainer in chunk.ModContainers)
		{
			TagCompound tag = storedModContainer.Tag;
			if (storedModContainer.HasPosition)
			{
				tag["globalX"] = storedModContainer.GlobalX;
				tag["y"] = storedModContainer.Y;
			}

			string kind = tag.GetString("kind");
			if (kind == "mannequin")
			{
				RestoreMannequinEquipment(tag, window);
			}
			else if (kind == "itemFrame")
			{
				RestoreItemFrame(tag, window);
			}
		}
	}

	private static void RestoreLiquids(ChunkData chunk, ActiveWindow window)
	{
		List<StoredLiquid> restoredDeferredLiquids = new();
		foreach (StoredLiquid storedLiquid in chunk.Liquids)
		{
			int localX = window.ToLocalX(storedLiquid.GlobalX);
			if (storedLiquid.Deferred && !window.ContainsLocal(localX, storedLiquid.Y))
			{
				continue;
			}

			if (!window.ContainsLocal(localX, storedLiquid.Y) || !IsSafeLiquidUpdateLocation(localX, storedLiquid.Y) || Liquid.numLiquid >= Main.liquid.Length)
			{
				continue;
			}

			Tile tile = Main.tile[localX, storedLiquid.Y];
			if (tile == null || tile.LiquidAmount == 0)
			{
				continue;
			}

			tile.CheckingLiquid = true;
			Liquid liquid = Main.liquid[Liquid.numLiquid];
			liquid.x = localX;
			liquid.y = storedLiquid.Y;
			liquid.kill = storedLiquid.Kill;
			liquid.delay = storedLiquid.Delay;
			Liquid.numLiquid++;
			if (storedLiquid.Deferred)
			{
				restoredDeferredLiquids.Add(storedLiquid);
			}
		}

		foreach (StoredLiquid restoredDeferredLiquid in restoredDeferredLiquids)
		{
			chunk.Liquids.Remove(restoredDeferredLiquid);
		}

		if (restoredDeferredLiquids.Count > 0)
		{
			chunk.Dirty = true;
		}
	}

	private static void RestoreLiquidBuffers(ChunkData chunk, ActiveWindow window)
	{
		foreach (StoredLiquidBuffer storedLiquidBuffer in chunk.LiquidBuffers)
		{
			int localX = window.ToLocalX(storedLiquidBuffer.GlobalX);
			if (!window.ContainsLocal(localX, storedLiquidBuffer.Y) || !IsSafeLiquidUpdateLocation(localX, storedLiquidBuffer.Y) || LiquidBuffer.numLiquidBuffer >= Main.liquidBuffer.Length)
			{
				continue;
			}

			Tile tile = Main.tile[localX, storedLiquidBuffer.Y];
			if (tile == null || tile.LiquidAmount == 0)
			{
				continue;
			}

			tile.CheckingLiquid = true;
			LiquidBuffer liquidBuffer = Main.liquidBuffer[LiquidBuffer.numLiquidBuffer];
			liquidBuffer.x = localX;
			liquidBuffer.y = storedLiquidBuffer.Y;
			LiquidBuffer.numLiquidBuffer++;
		}
	}

	private static bool IsWithinChunkBounds(long globalX, int y, long chunkLeft, long chunkRight, int chunkTop, int chunkBottom)
	{
		return globalX >= chunkLeft
			&& globalX <= chunkRight
			&& y >= chunkTop
			&& y <= chunkBottom;
	}

	private static Item RestoreItem(StoredItem? storedItem)
	{
		return storedItem == null || storedItem.Tag.Count == 0
			? new Item()
			: ItemIO.Load(storedItem.Tag);
	}

	private static TileEntity? RestoreTileEntity(TagCompound tag, int localX, int y)
	{
		TileEntity tileEntity;
		if (tag.GetString("mod") == "Terraria")
		{
			if (tag.ContainsKey("binary"))
			{
				tileEntity = RestoreTileEntityBinary(tag.GetByteArray("binary"));
			}
			else
			{
				int type = tag.GetInt("type");
				tileEntity = TileEntity.manager.GenerateInstance(type);
				if (tileEntity == null)
				{
					return null;
				}

				tileEntity.type = (byte)type;
			}

			if (tileEntity == null)
			{
				return null;
			}
		}
		else if (ModContent.TryFind<ModTileEntity>(tag.GetString("mod"), tag.GetString("name"), out ModTileEntity modTileEntity))
		{
			tileEntity = ModTileEntity.ConstructFromBase(modTileEntity);
			tileEntity.type = (byte)modTileEntity.Type;
		}
		else
		{
			UnloadedTileEntity unloadedTileEntity = ModContent.GetInstance<UnloadedTileEntity>();
			tileEntity = ModTileEntity.ConstructFromBase(unloadedTileEntity);
			tileEntity.type = (byte)unloadedTileEntity.Type;
		}

		tileEntity.Position = new Point16(localX, y);
		if (tileEntity is UnloadedTileEntity)
		{
			tileEntity.LoadData(tag);
		}
		else if (tag.ContainsKey("data"))
		{
			tileEntity.LoadData(tag.GetCompound("data"));
		}

		return tileEntity;
	}

	private static NPC? RestoreNpc(TagCompound tag, int localTileX, int tileY, ActiveWindow window)
	{
		int index = FindFreeNpcIndex();
		if (index == -1)
		{
			return null;
		}

		NPC npc = Main.npc[index];
		if (tag.GetString("mod") == "Terraria")
		{
			int type = tag.ContainsKey("netID") ? tag.GetInt("netID") : NPCID.Search.GetId(tag.GetString("name"));
			npc.SetDefaults(type);
		}
		else if (ModContent.TryFind<ModNPC>(tag.GetString("mod"), tag.GetString("name"), out ModNPC modNPC))
		{
			npc.SetDefaults(modNPC.Type);
			if (tag.ContainsKey("data"))
			{
				npc.ModNPC.LoadData(tag.GetCompound("data"));
			}
		}
		else
		{
			return null;
		}

		npc.active = true;
		npc.position.X = localTileX * 16f + tag.GetFloat("offsetX");
		npc.position.Y = tileY * 16f + tag.GetFloat("offsetY");
		if (npc.townNPC)
		{
			npc.GivenName = tag.GetString("displayName");
			bool homeless = tag.GetBool("homeless");
			long homeGlobalX = tag.ContainsKey("homeGlobalX") ? tag.GetLong("homeGlobalX") : -1L;
			int homeTileY = tag.ContainsKey("homeTileY") ? tag.GetInt("homeTileY") : -1;
			if (!homeless && (homeGlobalX < 0L || homeTileY <= 0 || homeTileY >= window.Height))
			{
				homeless = true;
				homeGlobalX = -1L;
				homeTileY = -1;
			}
			if (npc.TryGetGlobalNPC(out InfiniteWorldTownNpcHome home))
			{
				home.SetTruth(homeless, homeGlobalX, homeTileY);
				home.ApplyProjectedHome(npc, window.OriginX, window.Width, window.Height);
			}
			else
			{
				npc.homeless = homeless;
				npc.homeTileX = localTileX;
				npc.homeTileY = homeTileY >= 0 ? homeTileY : tileY;
			}
			if (npc.type >= NPCID.None && npc.type < NPC.ShimmeredTownNPCs.Length)
			{
				NPC.ShimmeredTownNPCs[npc.type] = tag.GetBool("isShimmered");
			}

			npc.townNpcVariationIndex = tag.GetInt("npcTownVariationIndex");
		}

		return npc;
	}

	private static void LoadNpcGlobals(NPC npc, IList<TagCompound> globalData)
	{
		foreach (TagCompound tag in globalData)
		{
			if (ModContent.TryFind<GlobalNPC>(tag.GetString("mod"), tag.GetString("name"), out GlobalNPC globalNPC) &&
				npc.TryGetGlobalNPC(globalNPC, out GlobalNPC result))
			{
				result.LoadData(npc, tag.GetCompound("data"));
				continue;
			}

		}
	}

	private static MapTile RestoreMapTile(TagCompound tag)
	{
		return MapTile.Create((ushort)tag.GetInt("type"), tag.GetByte("light"), tag.GetByte("color"));
	}

	private static void RestoreModTile(Tile tile, TagCompound tag, long globalX, int y)
	{
		bool restoredUnloadedTile = false;
		bool restoredUnloadedWall = false;
		if (tag.ContainsKey("tile"))
		{
			TagCompound tileTag = tag.GetCompound("tile");
			if (ModContent.TryFind<ModTile>(tileTag.GetString("mod"), tileTag.GetString("name"), out ModTile modTile))
			{
				tile.TileType = (ushort)modTile.Type;
				restoredUnloadedTile = false;
			}
			else if (ModContent.TryFind<ModTile>(tileTag.GetString("unloadedType"), out ModTile unloadedTile))
			{
				tile.TileType = (ushort)unloadedTile.Type;
				restoredUnloadedTile = true;
			}
			else
			{
				tile.TileType = (ushort)tileTag.GetInt("fallbackID");
				restoredUnloadedTile = false;
			}

			tile.HasTile = true;
			tile.TileColor = tileTag.GetByte("color");
			if (tileTag.GetBool("frameImportant"))
			{
				tile.TileFrameX = tileTag.Get<short>("frameX");
				tile.TileFrameY = tileTag.Get<short>("frameY");
			}
		}

		if (tag.ContainsKey("wall"))
		{
			TagCompound wallTag = tag.GetCompound("wall");
			if (ModContent.TryFind<ModWall>(wallTag.GetString("mod"), wallTag.GetString("name"), out ModWall modWall))
			{
				tile.WallType = (ushort)modWall.Type;
				restoredUnloadedWall = false;
			}
			else if (ModContent.TryFind<ModWall>(wallTag.GetString("unloadedType"), out ModWall unloadedWall))
			{
				tile.WallType = (ushort)unloadedWall.Type;
				restoredUnloadedWall = true;
			}
			else
			{
				tile.WallType = (ushort)wallTag.GetInt("fallbackID");
				restoredUnloadedWall = false;
			}

			tile.WallColor = wallTag.GetByte("color");
		}

		GlobalTilePosition position = new(globalX, y);
		if (restoredUnloadedTile || restoredUnloadedWall)
		{
			UnloadedModBlockData[position] = new StoredUnloadedBlockData(tag, restoredUnloadedTile, restoredUnloadedWall);
		}
		else
		{
			UnloadedModBlockData.Remove(position);
		}
	}

	private static void RestoreMannequinEquipment(TagCompound tag, ActiveWindow window)
	{
		int localX = window.ToLocalX(tag.GetLong("globalX"));
		int y = tag.GetInt("y");
		if (!window.ContainsLocal(localX, y))
		{
			return;
		}

		Tile left = Main.tile[localX, y];
		if (!left.HasTile || (left.TileType != TileID.Mannequin && left.TileType != TileID.Womannequin))
		{
			return;
		}

		if (localX + 1 >= Main.maxTilesX)
		{
			return;
		}

		Tile right = Main.tile[localX + 1, y];
		if (!right.HasTile || right.TileType != left.TileType || right.TileFrameX != left.TileFrameX + 18 || right.TileFrameY != left.TileFrameY)
		{
			return;
		}

		int position = tag.GetInt("position");
		if ((left.TileFrameX != 0 && left.TileFrameX != 36) || left.TileFrameY / 18 != position)
		{
			return;
		}

		if (!ModContent.TryFind(tag.GetString("mod"), tag.GetString("name"), out ModItem item))
		{
			return;
		}

		int slot = GetArmorSlot(item.Item, position);
		if (slot >= 0)
		{
			left.TileFrameX += (short)(100 * slot);
		}
	}

	private static void RestoreItemFrame(TagCompound tag, ActiveWindow window)
	{
		int localX = window.ToLocalX(tag.GetLong("globalX"));
		int y = tag.GetInt("y");
		if (!window.ContainsLocal(localX, y) || !TileEntity.ByPosition.TryGetValue(new Point16(localX, y), out TileEntity tileEntity) || tileEntity is not TEItemFrame itemFrame)
		{
			return;
		}

		ItemIO.Load(itemFrame.item, tag.GetCompound("item"));
	}

	private static TileEntity RestoreTileEntityBinary(byte[] data)
	{
		using MemoryStream stream = new(data);
		using BinaryReader reader = new(stream);
		return TileEntity.Read(reader);
	}

	private static int FindFreeChestIndex()
	{
		for (int i = 0; i < Main.chest.Length; i++)
		{
			if (Main.chest[i] == null)
			{
				return i;
			}
		}

		return -1;
	}

	private static int FindFreeSignIndex()
	{
		for (int i = 0; i < Main.sign.Length; i++)
		{
			if (Main.sign[i] == null)
			{
				return i;
			}
		}

		return -1;
	}

	private static int FindFreeNpcIndex()
	{
		for (int i = 0; i < Main.npc.Length; i++)
		{
			if (!Main.npc[i].active)
			{
				return i;
			}
		}

		return -1;
	}

	private static void RemoveLiquidAt(int index)
	{
		Liquid.numLiquid--;
		Liquid liquid = Main.liquid[index];
		ClearLiquidCheck(liquid?.x ?? -1, liquid?.y ?? -1);

		if (index != Liquid.numLiquid)
		{
			Liquid replacement = Main.liquid[Liquid.numLiquid];
			liquid ??= Main.liquid[index] = new Liquid();
			liquid.x = replacement.x;
			liquid.y = replacement.y;
			liquid.kill = replacement.kill;
			liquid.delay = replacement.delay;
		}
	}

	private static void RemoveLiquidBufferAt(int index)
	{
		LiquidBuffer.numLiquidBuffer--;
		LiquidBuffer liquidBuffer = Main.liquidBuffer[index];
		ClearLiquidCheck(liquidBuffer?.x ?? -1, liquidBuffer?.y ?? -1);

		if (index != LiquidBuffer.numLiquidBuffer)
		{
			LiquidBuffer replacement = Main.liquidBuffer[LiquidBuffer.numLiquidBuffer];
			liquidBuffer ??= Main.liquidBuffer[index] = new LiquidBuffer();
			liquidBuffer.x = replacement.x;
			liquidBuffer.y = replacement.y;
		}
	}

	private static bool IsSafeLiquidUpdateLocation(int x, int y)
	{
		return x >= LiquidUpdatePadding
			&& x < Main.maxTilesX - LiquidUpdatePadding
			&& y >= LiquidUpdatePadding
			&& y < Main.maxTilesY - LiquidUpdatePadding;
	}

	private static void ClearLiquidCheck(int x, int y)
	{
		if (x < 0 || x >= Main.maxTilesX || y < 0 || y >= Main.maxTilesY)
		{
			return;
		}

		Tile tile = Main.tile[x, y];
		if (tile != null)
		{
			tile.CheckingLiquid = false;
		}
	}

	private static string GetUnloadedTilePlaceholderFullName(ushort type)
	{
		if (UnloadedTilePlaceholderFullNames.TryGetValue(type, out string fullName))
		{
			return fullName;
		}

		if (IsTileSetEnabled(TileID.Sets.BasicChest, type))
		{
			fullName = ModContent.GetInstance<UnloadedChest>().FullName;
		}
		else if (IsTileSetEnabled(TileID.Sets.BasicDresser, type))
		{
			fullName = ModContent.GetInstance<UnloadedDresser>().FullName;
		}
		else if (IsRoomNeedTile(type))
		{
			fullName = ModContent.GetInstance<UnloadedSupremeFurniture>().FullName;
		}
		else if (IsTileSetEnabled(Main.tileSolidTop, type))
		{
			fullName = ModContent.GetInstance<UnloadedSemiSolidTile>().FullName;
		}
		else if (!IsTileSetEnabled(Main.tileSolid, type))
		{
			fullName = ModContent.GetInstance<UnloadedNonSolidTile>().FullName;
		}
		else
		{
			fullName = ModContent.GetInstance<UnloadedSolidTile>().FullName;
		}

		UnloadedTilePlaceholderFullNames[type] = fullName;
		return fullName;
	}

	private static string GetUnloadedWallFullName()
	{
		return UnloadedWallFullName ??= ModContent.GetInstance<UnloadedWall>().FullName;
	}

	private static bool TryGetUnloadedModBlockData(Tile tile, GlobalTilePosition position, out StoredUnloadedBlockData data)
	{
		if (UnloadedModBlockData.TryGetValue(position, out data) && IsRestoredUnloadedBlock(tile, data))
		{
			return true;
		}

		data = default;
		UnloadedModBlockData.Remove(position);
		return false;
	}

	private static bool IsRestoredUnloadedBlock(Tile tile, StoredUnloadedBlockData data)
	{
		bool hasUnloadedTile = false;
		if (data.HasUnloadedTile && data.Tag.ContainsKey("tile"))
		{
			TagCompound tileTag = data.Tag.GetCompound("tile");
			hasUnloadedTile = ModContent.TryFind<ModTile>(tileTag.GetString("unloadedType"), out ModTile unloadedTile) && tile.HasTile && tile.TileType == unloadedTile.Type;
		}

		bool hasUnloadedWall = false;
		if (data.HasUnloadedWall && data.Tag.ContainsKey("wall"))
		{
			TagCompound wallTag = data.Tag.GetCompound("wall");
			hasUnloadedWall = ModContent.TryFind<ModWall>(wallTag.GetString("unloadedType"), out ModWall unloadedWall) && tile.WallType == unloadedWall.Type;
		}

		return hasUnloadedTile == data.HasUnloadedTile && hasUnloadedWall == data.HasUnloadedWall;
	}

	private readonly record struct StoredUnloadedBlockData(TagCompound Tag, bool HasUnloadedTile, bool HasUnloadedWall);

	private static EquipType GetArmorEquipType(int position)
	{
		return position switch
		{
			0 => EquipType.Head,
			1 => EquipType.Body,
			_ => EquipType.Legs
		};
	}

	private static bool HasModArmor(int slot, int position)
	{
		return position switch
		{
			0 => slot >= ArmorIDs.Head.Count,
			1 => slot >= ArmorIDs.Body.Count,
			2 => slot >= ArmorIDs.Legs.Count,
			_ => false
		};
	}

	private static int GetArmorSlot(Item item, int position)
	{
		return position switch
		{
			0 => item.headSlot,
			1 => item.bodySlot,
			2 => item.legSlot,
			_ => -1
		};
	}

	private static bool IsRoomNeedTile(ushort type)
	{
		return GetRoomNeedTileIds().Contains(type);
	}

	private static HashSet<int> GetRoomNeedTileIds()
	{
		if (RoomNeedTileIds != null)
		{
			return RoomNeedTileIds;
		}

		HashSet<int> types = new();
		AddTileIds(types, TileID.Sets.RoomNeeds.CountsAsChair);
		AddTileIds(types, TileID.Sets.RoomNeeds.CountsAsDoor);
		AddTileIds(types, TileID.Sets.RoomNeeds.CountsAsTable);
		AddTileIds(types, TileID.Sets.RoomNeeds.CountsAsTorch);
		RoomNeedTileIds = types;
		return types;
	}

	private static void AddTileIds(HashSet<int> target, IReadOnlyList<int> source)
	{
		for (int i = 0; i < source.Count; i++)
		{
			target.Add(source[i]);
		}
	}

	private static bool IsTileSetEnabled(IReadOnlyList<bool> values, ushort type)
	{
		return type < values.Count && values[type];
	}

	private static bool IsModTile(Tile tile)
	{
		return TryGetModTile(tile, out _);
	}

	private static bool IsModWall(Tile tile)
	{
		return TryGetModWall(tile, out _);
	}

	private static bool ContainsModBlockId(Tile tile)
	{
		return (tile.HasTile && tile.TileType >= TileID.Count) || tile.WallType >= WallID.Count;
	}

	private static bool TryGetModTile(Tile tile, out ModTile modTile)
	{
		modTile = null;
		if (!tile.HasTile || tile.TileType < TileID.Count)
		{
			return false;
		}

		modTile = TileLoader.GetTile(tile.TileType);
		return modTile != null;
	}

	private static bool TryGetModWall(Tile tile, out ModWall modWall)
	{
		modWall = null;
		if (tile.WallType < WallID.Count)
		{
			return false;
		}

		modWall = WallLoader.GetWall(tile.WallType);
		return modWall != null;
	}
}
