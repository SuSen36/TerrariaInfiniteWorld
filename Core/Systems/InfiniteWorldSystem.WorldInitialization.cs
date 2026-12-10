using System;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.GameContent.Events;
using Terraria.ID;
using Terraria.Localization;
using Terraria.WorldBuilding;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Systems;

public sealed partial class InfiniteWorldSystem
{
	private void PlaceInitialSpawn()
	{
		if (_generator is not ChunkGenerator generator || generator.InitialRegion.SpawnCandidate is not GlobalTilePosition candidate || _window == null || !_window.ContainsGlobal(candidate.X, candidate.Y))
			throw new InvalidOperationException("Missing initial spawn in the active window.");

		RegionalTerrain region = generator.InitialRegion;
		if (region.Settings.Anniversary && !region.Settings.Remix) WorldGen.genRand.Next(2);
		for (int attempt = 0; attempt < region.SpawnAttempts; attempt++) WorldGen.genRand.Next(-5 - attempt, 6 + attempt);
		_worldSpawnGlobalX = candidate.X;
		_worldSpawnTileY = candidate.Y;
		_hasWorldSpawn = true;
		Main.spawnTileX = _window.ToLocalX(candidate.X);
		Main.spawnTileY = candidate.Y;
	}

	private static void PlaceInitialTownNpcs(GenerationProgress progress, double endProgress)
	{
		progress.Set(endProgress);
		if (Main.tenthAnniversaryWorld)
		{
			BirthdayParty.GenuineParty = true;
			BirthdayParty.PartyDaysOnCooldown = 5;
			if (WorldGen.getGoodWorldGen)
			{
				Main.afterPartyOfDoom = true;
			}
			int num;
			if (WorldGen.remixWorldGen)
			{
				num = NPC.NewNPC(new EntitySource_WorldGen(), Main.spawnTileX * 16, Main.spawnTileY * 16, NPCID.TaxCollector);
				NPC.savedTaxCollector = true;
			}
			else
			{
				num = NPC.NewNPC(new EntitySource_WorldGen(), Main.spawnTileX * 16, Main.spawnTileY * 16, NPCID.Guide);
			}
			Main.npc[num].homeTileX = Main.spawnTileX;
			Main.npc[num].homeTileY = Main.spawnTileY;
			Main.npc[num].direction = 1;
			Main.npc[num].homeless = true;
			Main.npc[num].GivenName = Language.GetTextValue("GuideNames.Andrew");
			BirthdayParty.CelebratingNPCs.Add(num);
			Point adjustedFloorPosition = GetAdjustedFloorPosition(Main.spawnTileX + 2, Main.spawnTileY);
			num = NPC.NewNPC(new EntitySource_WorldGen(), adjustedFloorPosition.X * 16, adjustedFloorPosition.Y * 16, NPCID.Steampunker);
			Main.npc[num].homeTileX = adjustedFloorPosition.X;
			Main.npc[num].homeTileY = adjustedFloorPosition.Y;
			Main.npc[num].direction = -1;
			Main.npc[num].homeless = true;
			Main.npc[num].GivenName = Language.GetTextValue("SteampunkerNames.Whitney");
			BirthdayParty.CelebratingNPCs.Add(num);
			adjustedFloorPosition = GetAdjustedFloorPosition(Main.spawnTileX - 2, Main.spawnTileY);
			num = NPC.NewNPC(new EntitySource_WorldGen(), adjustedFloorPosition.X * 16, adjustedFloorPosition.Y * 16, NPCID.Princess);
			Main.npc[num].homeTileX = adjustedFloorPosition.X;
			Main.npc[num].homeTileY = adjustedFloorPosition.Y;
			Main.npc[num].direction = 1;
			Main.npc[num].homeless = true;
			Main.npc[num].GivenName = Language.GetTextValue("PrincessNames.Yorai");
			BirthdayParty.CelebratingNPCs.Add(num);
			NPC.unlockedPrincessSpawn = true;
			adjustedFloorPosition = GetAdjustedFloorPosition(Main.spawnTileX + 4, Main.spawnTileY);
			num = NPC.NewNPC(new EntitySource_WorldGen(), adjustedFloorPosition.X * 16, adjustedFloorPosition.Y * 16, NPCID.PartyGirl);
			Main.npc[num].homeTileX = adjustedFloorPosition.X;
			Main.npc[num].homeTileY = adjustedFloorPosition.Y;
			Main.npc[num].direction = -1;
			Main.npc[num].homeless = true;
			Main.npc[num].GivenName = Language.GetTextValue("PartyGirlNames.Amanda");
			BirthdayParty.CelebratingNPCs.Add(num);
			NPC.unlockedPartyGirlSpawn = true;
			adjustedFloorPosition = GetAdjustedFloorPosition(Main.spawnTileX - 4, Main.spawnTileY);
			if (Main.remixWorld)
			{
				num = NPC.NewNPC(new EntitySource_WorldGen(), adjustedFloorPosition.X * 16, adjustedFloorPosition.Y * 16, NPCID.TownSlimeRainbow);
				Main.npc[num].GivenName = Language.GetTextValue("SlimeNames_Rainbow.Slimestar");
				NPC.unlockedSlimeRainbowSpawn = true;
			}
			else
			{
				num = NPC.NewNPC(new EntitySource_WorldGen(), adjustedFloorPosition.X * 16, adjustedFloorPosition.Y * 16, NPCID.TownBunny);
				NPC.boughtBunny = true;
				Main.npc[num].townNpcVariationIndex = 1;
			}
			Main.npc[num].homeTileX = adjustedFloorPosition.X;
			Main.npc[num].homeTileY = adjustedFloorPosition.Y;
			Main.npc[num].direction = 1;
			Main.npc[num].homeless = true;
		}
		else
		{
			int type = NPCID.Guide;
			if (WorldGen.remixWorldGen) type = NPCID.TaxCollector;
			else if (WorldGen.notTheBees) type = NPCID.Merchant;
			else if (WorldGen.drunkWorldGen) type = NPCID.PartyGirl;
			else if (WorldGen.getGoodWorldGen) type = NPCID.Demolitionist;
			int slot = NPC.NewNPC(new EntitySource_WorldGen(), Main.spawnTileX * 16, Main.spawnTileY * 16, type);
			NPC npc = Main.npc[slot];
			npc.homeTileX = Main.spawnTileX;
			npc.homeTileY = Main.spawnTileY;
			npc.direction = 1;
			npc.homeless = true;
			if (type == NPCID.TaxCollector) NPC.savedTaxCollector = true;
			else if (type == NPCID.Merchant) NPC.unlockedMerchantSpawn = true;
			else if (type == NPCID.PartyGirl) NPC.unlockedPartyGirlSpawn = true;
			else if (type == NPCID.Demolitionist) NPC.unlockedDemolitionistSpawn = true;
		}
	}
	private static Point GetAdjustedFloorPosition(int x, int y)
	{
		int num = x - 1;
		int num2 = y - 2;
		bool isEmpty = false;
		bool hasFloor = false;
		while (!isEmpty && num2 > Main.spawnTileY - 10)
		{
			Scan3By3(num, num2, out isEmpty, out hasFloor);
			if (!isEmpty)
			{
				num2--;
			}
		}
		while (!hasFloor && num2 < Main.spawnTileY + 10)
		{
			Scan3By3(num, num2, out isEmpty, out hasFloor);
			if (!hasFloor)
			{
				num2++;
			}
		}
		return new Point(num + 1, num2 + 2);
	}

	private static void Scan3By3(int topLeftX, int topLeftY, out bool isEmpty, out bool hasFloor)
	{
		isEmpty = true;
		hasFloor = false;
		for (int x = topLeftX; isEmpty && x < topLeftX + 3; x++)
			for (int y = topLeftY; isEmpty && y < topLeftY + 3; y++)
				isEmpty = !WorldGen.SolidTile(x, y);
		for (int x = topLeftX; !hasFloor && x < topLeftX + 3; x++)
			hasFloor = WorldGen.SolidTile(x, topLeftY + 3);
	}
}
