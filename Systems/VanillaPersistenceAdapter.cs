using System.Collections.Generic;
using System.IO;
using Terraria;
using Terraria.DataStructures;
using Terraria.ModLoader;
using Terraria.ModLoader.Default;
using Terraria.ModLoader.IO;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.Persistence;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Systems;

internal static class VanillaPersistenceAdapter
{
	public static void Capture(ChunkData chunk, ChunkGeometry geometry, ActiveWindow window)
	{
		chunk.Chests.Clear();
		chunk.Signs.Clear();
		chunk.TileEntities.Clear();

		long chunkLeft = geometry.GetChunkStartX(chunk.Coord);
		long chunkRight = chunkLeft + geometry.Width - 1L;
		CaptureChests(chunk, window, chunkLeft, chunkRight);
		CaptureSigns(chunk, window, chunkLeft, chunkRight);
		CaptureTileEntities(chunk, window, chunkLeft, chunkRight);
	}

	public static void ClearLocalRange(ChunkData chunk, ChunkGeometry geometry, ActiveWindow window)
	{
		long chunkLeft = geometry.GetChunkStartX(chunk.Coord);
		long chunkRight = chunkLeft + geometry.Width - 1L;
		ClearChests(window, chunkLeft, chunkRight);
		ClearSigns(window, chunkLeft, chunkRight);
		ClearTileEntities(window, chunkLeft, chunkRight);
	}

	public static void Restore(ChunkData chunk, ActiveWindow window)
	{
		RestoreChests(chunk, window);
		RestoreSigns(chunk, window);
		RestoreTileEntities(chunk, window);
	}

	private static void CaptureChests(ChunkData chunk, ActiveWindow window, long chunkLeft, long chunkRight)
	{
		for (int i = 0; i < Main.chest.Length; i++)
		{
			Chest chest = Main.chest[i];
			if (chest == null || !window.ContainsLocal(chest.x, chest.y))
			{
				continue;
			}

			long globalX = window.ToGlobalX(chest.x);
			if (globalX < chunkLeft || globalX > chunkRight)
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

	private static void CaptureSigns(ChunkData chunk, ActiveWindow window, long chunkLeft, long chunkRight)
	{
		for (int i = 0; i < Main.sign.Length; i++)
		{
			Sign sign = Main.sign[i];
			if (sign == null || sign.text == null || !window.ContainsLocal(sign.x, sign.y))
			{
				continue;
			}

			long globalX = window.ToGlobalX(sign.x);
			if (globalX < chunkLeft || globalX > chunkRight)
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

	private static void CaptureTileEntities(ChunkData chunk, ActiveWindow window, long chunkLeft, long chunkRight)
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
				if (globalX < chunkLeft || globalX > chunkRight)
				{
					continue;
				}

				TagCompound tag = SaveTileEntity(tileEntity);
				tag["globalX"] = globalX;
				tag["y"] = tileEntity.Position.Y;
				chunk.TileEntities.Add(new StoredTileEntity
				{
					Data = WriteTag(tag)
				});
			}
		}
	}

	private static StoredItem[] CaptureItems(Item[] items)
	{
		StoredItem[] storedItems = new StoredItem[Chest.maxItems];
		for (int i = 0; i < storedItems.Length; i++)
		{
			Item item = i < items.Length ? items[i] : null;
			storedItems[i] = new StoredItem
			{
				Data = item == null || item.IsAir
					? System.Array.Empty<byte>()
					: WriteTag(ItemIO.Save(item))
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

	private static byte[] CaptureTileEntityBinary(TileEntity tileEntity)
	{
		using MemoryStream stream = new();
		using BinaryWriter writer = new(stream);
		TileEntity.Write(writer, tileEntity);
		return stream.ToArray();
	}

	private static void ClearChests(ActiveWindow window, long chunkLeft, long chunkRight)
	{
		for (int i = 0; i < Main.chest.Length; i++)
		{
			Chest chest = Main.chest[i];
			if (chest == null || !window.ContainsLocal(chest.x, chest.y))
			{
				continue;
			}

			long globalX = window.ToGlobalX(chest.x);
			if (globalX >= chunkLeft && globalX <= chunkRight)
			{
				Main.chest[i] = null;
			}
		}
	}

	private static void ClearSigns(ActiveWindow window, long chunkLeft, long chunkRight)
	{
		for (int i = 0; i < Main.sign.Length; i++)
		{
			Sign sign = Main.sign[i];
			if (sign == null || !window.ContainsLocal(sign.x, sign.y))
			{
				continue;
			}

			long globalX = window.ToGlobalX(sign.x);
			if (globalX >= chunkLeft && globalX <= chunkRight)
			{
				Main.sign[i] = null;
			}
		}
	}

	private static void ClearTileEntities(ActiveWindow window, long chunkLeft, long chunkRight)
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
				if (globalX >= chunkLeft && globalX <= chunkRight)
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
				TagCompound tag = ReadTag(storedTileEntity.Data);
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

	private static Item RestoreItem(StoredItem? storedItem)
	{
		return storedItem == null || storedItem.Data.Length == 0
			? new Item()
			: ItemIO.Load(ReadTag(storedItem.Data));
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
		else if (ModContent.TryFind(tag.GetString("mod"), tag.GetString("name"), out ModTileEntity modTileEntity))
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

	private static TileEntity RestoreTileEntityBinary(byte[] data)
	{
		using MemoryStream stream = new(data);
		using BinaryReader reader = new(stream);
		return TileEntity.Read(reader);
	}

	private static byte[] WriteTag(TagCompound tag)
	{
		using MemoryStream stream = new();
		TagIO.ToStream(tag, stream, compress: false);
		return stream.ToArray();
	}

	private static TagCompound ReadTag(byte[] data)
	{
		using MemoryStream stream = new(data);
		return TagIO.FromStream(stream, compressed: false);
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
}
