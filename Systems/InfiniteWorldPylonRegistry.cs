using System.Collections.Generic;
using Terraria;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.GameContent.Tile_Entities;
using Terraria.ModLoader;
using Terraria.ModLoader.Default;
using Terraria.ModLoader.IO;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Systems;

internal readonly record struct StoredPylonEntry(long GlobalX, int Y, TeleportPylonType PylonType);

internal sealed class InfiniteWorldPylonRegistry
{
	private readonly Dictionary<(long GlobalX, int Y), TeleportPylonType> _pylons = new();

	public int Count => _pylons.Count;

	public IReadOnlyDictionary<(long GlobalX, int Y), TeleportPylonType> All => _pylons;

	public void Clear()
	{
		_pylons.Clear();
	}

	public void UpdateFromActiveWindow(ActiveWindow window)
	{
		List<(long, int)> toRemove = new();
		foreach (var key in _pylons.Keys)
		{
			if (window.ContainsGlobal(key.GlobalX, key.Y))
			{
				toRemove.Add(key);
			}
		}

		foreach (var key in toRemove)
		{
			_pylons.Remove(key);
		}

		lock (TileEntity.EntityCreationLock)
		{
			foreach (TileEntity te in TileEntity.ByID.Values)
			{
				if (!window.ContainsLocal(te.Position.X, te.Position.Y))
				{
					continue;
				}

				TeleportPylonType? pylonType = GetPylonType(te);
				if (pylonType == null)
				{
					continue;
				}

				long globalX = window.ToGlobalX(te.Position.X);
				_pylons[(globalX, te.Position.Y)] = pylonType.Value;
			}
		}
	}

	public List<StoredPylonEntry> GetSortedEntries()
	{
		List<StoredPylonEntry> entries = new(_pylons.Count);
		foreach (var kvp in _pylons)
		{
			entries.Add(new StoredPylonEntry(kvp.Key.GlobalX, kvp.Key.Y, kvp.Value));
		}

		entries.Sort((a, b) => a.GlobalX.CompareTo(b.GlobalX));
		return entries;
	}

	public void Save(TagCompound tag)
	{
		List<TagCompound> pylonTags = new(_pylons.Count);
		foreach (var kvp in _pylons)
		{
			pylonTags.Add(new TagCompound
			{
				["globalX"] = kvp.Key.GlobalX,
				["y"] = kvp.Key.Y,
				["type"] = (byte)kvp.Value
			});
		}

		tag["pylonRegistry"] = pylonTags;
	}

	public void Load(TagCompound tag)
	{
		_pylons.Clear();
		if (!tag.ContainsKey("pylonRegistry"))
		{
			return;
		}

		var pylonTags = tag.GetList<TagCompound>("pylonRegistry");
		foreach (TagCompound pt in pylonTags)
		{
			long globalX = pt.GetLong("globalX");
			int y = pt.Get<int>("y");
			byte type = pt.GetByte("type");
			_pylons[(globalX, y)] = (TeleportPylonType)type;
		}
	}

	private static TeleportPylonType? GetPylonType(TileEntity te)
	{
		if (te is TETeleportationPylon vanillaPylon && vanillaPylon.TryGetPylonType(out var pylonType))
		{
			return pylonType;
		}

		if (te is IPylonTileEntity && TEModdedPylon.GetModPylonFromCoords(te.Position.X, te.Position.Y, out var modPylon))
		{
			return modPylon.PylonType;
		}

		return null;
	}
}
