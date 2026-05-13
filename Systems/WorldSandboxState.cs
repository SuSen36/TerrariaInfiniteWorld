using System;
using Terraria;
using Terraria.IO;

namespace TerrariaInfiniteWorld.Systems;

public sealed class WorldSandboxState
{
	private readonly Chest[] _chests;
	private readonly Sign[] _signs;
	private readonly Item[] _items;
	private readonly NPC[] _npcs;
	private readonly Projectile[] _projectiles;

	private WorldSandboxState(int maxTilesX, int maxTilesY, double worldSurface, double rockLayer, int spawnTileX, int spawnTileY, int dungeonX, int dungeonY, string worldName, int worldId, string worldPathName, bool gameMenu, WorldFileData activeWorldFileData, Chest[] chests, Sign[] signs, Item[] items, NPC[] npcs, Projectile[] projectiles)
	{
		MaxTilesX = maxTilesX;
		MaxTilesY = maxTilesY;
		WorldSurface = worldSurface;
		RockLayer = rockLayer;
		SpawnTileX = spawnTileX;
		SpawnTileY = spawnTileY;
		DungeonX = dungeonX;
		DungeonY = dungeonY;
		WorldName = worldName;
		WorldId = worldId;
		WorldPathName = worldPathName;
		GameMenu = gameMenu;
		ActiveWorldFileData = activeWorldFileData;
		_chests = chests;
		_signs = signs;
		_items = items;
		_npcs = npcs;
		_projectiles = projectiles;
	}

	public int MaxTilesX { get; }

	public int MaxTilesY { get; }

	public double WorldSurface { get; }

	public double RockLayer { get; }

	public int SpawnTileX { get; }

	public int SpawnTileY { get; }

	public int DungeonX { get; }

	public int DungeonY { get; }

	public string WorldName { get; }

	public int WorldId { get; }

	public string WorldPathName { get; }

	public bool GameMenu { get; }

	public WorldFileData ActiveWorldFileData { get; }

	public static WorldSandboxState Capture()
	{
		return new WorldSandboxState(Main.maxTilesX, Main.maxTilesY, Main.worldSurface, Main.rockLayer, Main.spawnTileX, Main.spawnTileY, Main.dungeonX, Main.dungeonY, Main.worldName, Main.worldID, Main.worldPathName, Main.gameMenu, Main.ActiveWorldFileData, (Chest[])Main.chest.Clone(), (Sign[])Main.sign.Clone(), (Item[])Main.item.Clone(), (NPC[])Main.npc.Clone(), (Projectile[])Main.projectile.Clone());
	}

	public void Restore()
	{
		Main.maxTilesX = MaxTilesX;
		Main.maxTilesY = MaxTilesY;
		WorldGen.setWorldSize();
		Main.worldSurface = WorldSurface;
		Main.rockLayer = RockLayer;
		Main.spawnTileX = SpawnTileX;
		Main.spawnTileY = SpawnTileY;
		Main.dungeonX = DungeonX;
		Main.dungeonY = DungeonY;
		Main.worldName = WorldName;
		Main.worldID = WorldId;
		Main.worldPathName = WorldPathName;
		Main.gameMenu = GameMenu;
		Main.ActiveWorldFileData = ActiveWorldFileData;
		RestoreArray(_chests, Main.chest);
		RestoreArray(_signs, Main.sign);
		RestoreArray(_items, Main.item);
		RestoreArray(_npcs, Main.npc);
		RestoreArray(_projectiles, Main.projectile);
	}

	private static void RestoreArray<T>(T[] source, T[] destination)
	{
		int length = Math.Min(source.Length, destination.Length);
		Array.Copy(source, destination, length);
		for (int i = length; i < destination.Length; i++)
		{
			destination[i] = default!;
		}
	}
}
