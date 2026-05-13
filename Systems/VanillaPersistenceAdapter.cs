using System.Collections.Generic;
using System.IO;
using Terraria;
using Terraria.DataStructures;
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
			if (chest == null)
			{
				continue;
			}

			if (!window.ContainsLocal(chest.x, chest.y))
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
			if (sign == null || sign.text == null)
			{
				continue;
			}

			if (!window.ContainsLocal(sign.x, sign.y))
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

				chunk.TileEntities.Add(new StoredTileEntity
				{
					GlobalX = globalX,
					Y = tileEntity.Position.Y,
					Data = CaptureTileEntity(tileEntity)
				});
			}
		}
	}

	private static StoredItem[] CaptureItems(Item[] items)
	{
		StoredItem[] storedItems = new StoredItem[Chest.maxItems];
		for (int i = 0; i < storedItems.Length; i++)
		{
			storedItems[i] = CaptureItem(i < items.Length ? items[i] : null);
		}

		return storedItems;
	}

	private static StoredItem CaptureItem(Item? item)
	{
		if (item == null || item.IsAir)
		{
			return new StoredItem();
		}

		return new StoredItem
		{
			NetId = item.netID,
			Stack = item.stack,
			Prefix = item.prefix,
			ModData = CaptureItemModData(item)
		};
	}

	private static byte[] CaptureItemModData(Item item)
	{
		TagCompound tag = ItemIO.Save(item);
		if (tag.Count == 0)
		{
			return System.Array.Empty<byte>();
		}

		using MemoryStream stream = new();
		TagIO.ToStream(tag, stream, compress: false);
		return stream.ToArray();
	}

	private static byte[] CaptureTileEntity(TileEntity tileEntity)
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
			if (chest == null)
			{
				continue;
			}

			if (!window.ContainsLocal(chest.x, chest.y))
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
			if (sign == null)
			{
				continue;
			}

			if (!window.ContainsLocal(sign.x, sign.y))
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

			int index = FindFreeChestIndex();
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

			int index = FindFreeSignIndex();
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
				int localX = window.ToLocalX(storedTileEntity.GlobalX);
				if (!window.ContainsLocal(localX, storedTileEntity.Y))
				{
					continue;
				}

				TileEntity tileEntity = RestoreTileEntity(storedTileEntity, localX);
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
		if (storedItem == null || (storedItem.NetId == 0 && storedItem.ModData.Length == 0))
		{
			return new Item();
		}

		if (storedItem.ModData.Length > 0)
		{
			using MemoryStream stream = new(storedItem.ModData);
			return ItemIO.Load(TagIO.FromStream(stream, compressed: false));
		}

		Item item = new();
		item.netDefaults(storedItem.NetId);
		item.stack = storedItem.Stack;
		item.Prefix(storedItem.Prefix);
		return item;
	}

	private static TileEntity RestoreTileEntity(StoredTileEntity storedTileEntity, int localX)
	{
		using MemoryStream stream = new(storedTileEntity.Data);
		using BinaryReader reader = new(stream);
		TileEntity tileEntity = TileEntity.Read(reader);
		tileEntity.Position = new Point16(localX, storedTileEntity.Y);
		return tileEntity;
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
