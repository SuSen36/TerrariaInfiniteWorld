using Terraria;
using Terraria.ID;
using Terraria.Utilities;
using Terraria.WorldBuilding;
using static Terraria.WorldGen;

namespace TerrariaInfiniteWorld.Core.Generation;

/// <summary>
/// Provides access to private WorldGen helper methods needed for world generation,
/// with internal Terraria APIs replaced by their public tModLoader equivalents.
/// </summary>
public static class WorldGenHelper
{
	public static void NotTheBees()
	{
		int num = Main.maxTilesX / 7;
		if (!notTheBees)
		{
			return;
		}
		for (int i = 0; i < Main.maxTilesX; i++)
		{
			for (int j = 0; j < Main.maxTilesY - 180; j++)
			{
				if (remixWorldGen && (i < num + genRand.Next(3) || i >= Main.maxTilesX - num - genRand.Next(3) || ((double)j > (Main.worldSurface * 2.0 + Main.rockLayer) / 3.0 + (double)genRand.Next(3) && j < Main.maxTilesY - 350 - genRand.Next(3))))
				{
					continue;
				}
				if (Main.tile[i, j].TileType == TileID.Vines)
				{
					Main.tile[i, j].TileType = TileID.JungleVines;
				}
				if ((SolidOrSlopedTile(i, j) || TileID.Sets.CrackedBricks[Main.tile[i, j].TileType]) && !TileID.Sets.Ore[Main.tile[i, j].TileType] && Main.tile[i, j].TileType != TileID.Silt && Main.tile[i, j].TileType != TileID.ClayBlock)
				{
					if (Main.tile[i, j].TileType == TileID.LivingWood || Main.tile[i, j].TileType == TileID.LivingMahogany)
					{
						if (!remixWorldGen)
						{
							Main.tile[i, j].TileType = TileID.LivingMahogany;
						}
					}
					else if (Main.tile[i, j].TileType == TileID.LeafBlock || Main.tile[i, j].TileType == TileID.LivingMahoganyLeaves)
					{
						if (!remixWorldGen)
						{
							Main.tile[i, j].TileType = TileID.LivingMahoganyLeaves;
						}
					}
					else if (Main.tile[i, j].TileType != TileID.SandstoneBrick && Main.tile[i, j].TileType != TileID.CrimsonJungleGrass && Main.tile[i, j].TileType != TileID.CorruptJungleGrass && Main.tile[i, j].TileType != TileID.Cloud && Main.tile[i, j].TileType != TileID.RainCloud && Main.tile[i, j].TileType != TileID.Mudstone && Main.tile[i, j].TileType != TileID.RichMahogany && Main.tile[i, j].TileType != TileID.TinBrick && Main.tile[i, j].TileType != TileID.GoldBrick && Main.tile[i, j].TileType != TileID.IridescentBrick)
					{
						if (Main.tile[i, j].TileType >= TileID.Sapphire && Main.tile[i, j].TileType <= TileID.Diamond)
						{
							Main.tile[i, j].TileType = TileID.CrispyHoneyBlock;
						}
						else if (Main.tile[i, j].TileType != TileID.Ash && Main.tile[i, j].TileType != TileID.HellstoneBrick && Main.tile[i, j].TileType != TileID.ObsidianBrick && Main.tile[i, j].TileType != TileID.HoneyBlock && Main.tile[i, j].TileType != TileID.CrispyHoneyBlock && Main.tile[i, j].TileType != TileID.FossilOre && Main.tile[i, j].TileType != TileID.DesertFossil)
						{
							if (Main.tile[i, j].TileType == TileID.Slush)
							{
								Main.tile[i, j].TileType = TileID.HoneyBlock;
							}
							else if (Main.tile[i, j].TileType == TileID.Sand)
							{
								if (i < beachDistance + genRand.Next(3) || i > Main.maxTilesX - beachDistance - genRand.Next(3))
								{
									Main.tile[i, j].TileType = TileID.HoneyBlock;
								}
							}
							else if ((i <= beachDistance - genRand.Next(3) || i >= Main.maxTilesX - beachDistance + genRand.Next(3) || (Main.tile[i, j].TileType != TileID.HardenedSand && Main.tile[i, j].TileType != TileID.Sandstone)) && Main.tile[i, j].TileType != TileID.ClosedDoor && Main.tile[i, j].TileType != TileID.Crimstone && Main.tile[i, j].TileType != TileID.Ebonstone && Main.tile[i, j].TileType != TileID.Traps && Main.tile[i, j].TileType != TileID.Boulder && Main.tile[i, j].TileType != TileID.Explosives)
							{
								Tile t0 = Main.tile[i, j];
								if (Main.tileDungeon[t0.TileType] || TileID.Sets.CrackedBricks[t0.TileType])
								{
									t0.TileColor = PaintID.DeepOrangePaint;
								}
								else if (t0.TileType == TileID.LihzahrdBrick)
								{
									t0.TileColor = PaintID.DeepYellowPaint;
								}
								else if (Main.tile[i, j].TileType != TileID.Sunplate && Main.tile[i, j].TileType != TileID.MushroomGrass && Main.tile[i, j].TileType != TileID.Spikes && Main.tile[i, j].TileType != TileID.WoodenSpikes)
								{
									if (TileID.Sets.Conversion.Grass[Main.tile[i, j].TileType] || Main.tile[i, j].TileType == TileID.JungleGrass || Main.tile[i, j].TileType == TileID.MushroomGrass)
									{
										if (j > GenVars.lavaLine + genRand.Next(-2, 3) + 2)
										{
											Main.tile[i, j].TileType = TileID.MushroomGrass;
										}
										else
										{
											Main.tile[i, j].TileType = TileID.JungleGrass;
										}
									}
									else if (Main.tile[i, j].TileType == TileID.Dirt || Main.tile[i, j].TileType == TileID.Mud)
									{
										Main.tile[i, j].TileType = TileID.Mud;
									}
									else if (Main.tile[i, j].TileType != TileID.AshGrass)
									{
										if (j > GenVars.lavaLine + genRand.Next(-2, 3) + 2)
										{
											Main.tile[i, j].TileType = TileID.CrispyHoneyBlock;
										}
										else if (!remixWorldGen || (double)j > Main.worldSurface + (double)genRand.Next(-1, 2))
										{
											Main.tile[i, j].TileType = TileID.Hive;
										}
									}
								}
							}
						}
					}
				}
				if (Main.tile[i, j].WallType != WallID.MudUnsafe && Main.tile[i, j].WallType != WallID.JungleUnsafe && Main.tile[i, j].WallType != WallID.JungleUnsafe1 && Main.tile[i, j].WallType != WallID.JungleUnsafe2 && Main.tile[i, j].WallType != WallID.JungleUnsafe3 && Main.tile[i, j].WallType != WallID.JungleUnsafe4 && Main.tile[i, j].WallType != WallID.IridescentBrick && Main.tile[i, j].WallType != WallID.MudstoneBrick && Main.tile[i, j].WallType != WallID.RichMaogany && Main.tile[i, j].WallType != WallID.GoldBrick && Main.tile[i, j].WallType != WallID.Glass && Main.tile[i, j].WallType != WallID.DiscWall && Main.tile[i, j].WallType != WallID.Sandstone && Main.tile[i, j].WallType != WallID.HardenedSand && Main.tile[i, j].WallType != WallID.SandstoneBrick && Main.tile[i, j].WallType != WallID.LivingWoodUnsafe)
				{
					Tile t1 = Main.tile[i, j];
					if (t1.WallType == WallID.LihzahrdBrickUnsafe)
					{
						t1.WallColor = PaintID.DeepYellowPaint;
					}
					else if (Main.wallDungeon[t1.WallType])
					{
						t1.WallColor = PaintID.DeepOrangePaint;
					}
					else if (Main.tile[i, j].WallType == WallID.DirtUnsafe)
					{
						Main.tile[i, j].WallType = WallID.DirtUnsafe;
					}
					else if (Main.tile[i, j].WallType == WallID.DirtUnsafe1)
					{
						Main.tile[i, j].WallType = WallID.DirtUnsafe1;
					}
					else if (Main.tile[i, j].WallType == WallID.DirtUnsafe2)
					{
						Main.tile[i, j].WallType = WallID.DirtUnsafe2;
					}
					else if (Main.tile[i, j].WallType == WallID.DirtUnsafe3)
					{
						Main.tile[i, j].WallType = WallID.DirtUnsafe3;
					}
					else if (Main.tile[i, j].WallType == WallID.DirtUnsafe4)
					{
						Main.tile[i, j].WallType = WallID.DirtUnsafe4;
					}
					else if (Main.tile[i, j].WallType == WallID.GrassUnsafe)
					{
						Main.tile[i, j].WallType = WallID.JungleUnsafe;
					}
					else if (Main.tile[i, j].WallType != WallID.EbonstoneUnsafe && Main.tile[i, j].WallType != WallID.CrimstoneUnsafe && Main.tile[i, j].WallType != WallID.Cloud && Main.tile[i, j].WallType != WallID.SpiderUnsafe && Main.tile[i, j].WallType != WallID.HellstoneBrickUnsafe && Main.tile[i, j].WallType != WallID.ObsidianBrickUnsafe && Main.tile[i, j].WallType > WallID.None && (!remixWorldGen || (double)j > Main.worldSurface + (double)genRand.Next(-1, 2)))
					{
						Main.tile[i, j].WallType = WallID.HiveUnsafe;
					}
				}
				if (Main.tile[i, j].LiquidAmount > 0 && j <= GenVars.lavaLine + 2)
				{
					if ((double)j > Main.rockLayer && (i < beachDistance + 200 || i > Main.maxTilesX - beachDistance - 200))
					{
						SetIsLiquidType(Main.tile[i, j], 2, false);
					}
					else if (Main.wallDungeon[Main.tile[i, j].WallType])
					{
						SetIsLiquidType(Main.tile[i, j], 2, false);
					}
					else
					{
						SetIsLiquidType(Main.tile[i, j], 2, true);
					}
				}
			}
		}
	}

	public static void FinishNotTheBees()
	{
		if (!notTheBees)
		{
			return;
		}
		int num = 0;
		for (int i = 20; (double)i < Main.worldSurface; i++)
		{
			for (int j = 20; j < Main.maxTilesX - 20; j++)
			{
				if (Main.tile[j, i].HasTile && TileID.Sets.Clouds[Main.tile[j, i].TileType])
				{
					num = i;
					break;
				}
			}
		}
		for (int k = 25; k < Main.maxTilesX - 25; k++)
		{
			for (int l = 25; l < Main.maxTilesY - 25; l++)
			{
				if (Main.tile[k, l].TileType == TileID.Bamboo)
				{
					TileFrame(k, l);
				}
				int num2 = 20;
				if (remixWorldGen)
				{
					num2 = 10;
				}
				if (Main.tile[k, l].TileType == TileID.Ebonstone || (remixWorldGen && Main.tile[k, l].TileType == TileID.CorruptGrass && (double)l < Main.worldSurface))
				{
					for (int m = k - num2; m <= k + num2; m++)
					{
						for (int n = l - num2; n <= l + num2; n++)
						{
							if (Main.tile[m, n].TileType == TileID.JungleGrass)
							{
								if (Main.tile[m, n + 1].TileType == TileID.BeeHive)
								{
									KillTile(m, n + 1);
								}
								Main.tile[m, n].TileType = TileID.CorruptJungleGrass;
								if (Main.tile[m, n - 1].TileType == TileID.JunglePlants || Main.tile[m, n - 1].TileType == TileID.JunglePlants2)
								{
									Tile t2 = Main.tile[m, n - 1];
									t2.HasTile = false;
									PlaceTile(m, n - 1, 24);
								}
							}
							else if (Main.tile[m, n - 1].TileType == TileID.PlantDetritus || Main.tile[m, n - 1].TileType == TileID.ImmatureHerbs)
							{
								KillTile(m, n - 1);
							}
						}
					}
				}
				else if (Main.tile[k, l].TileType == TileID.Crimstone || (remixWorldGen && Main.tile[k, l].TileType == TileID.CrimsonGrass && (double)l < Main.worldSurface))
				{
					for (int num3 = k - num2; num3 <= k + num2; num3++)
					{
						for (int num4 = l - num2; num4 <= l + num2; num4++)
						{
							if (Main.tile[num3, num4].TileType == TileID.JungleGrass)
							{
								if (Main.tile[num3, num4 + 1].TileType == TileID.BeeHive)
								{
									KillTile(num3, num4 + 1);
								}
								Main.tile[num3, num4].TileType = TileID.CrimsonJungleGrass;
								if (Main.tile[num3, num4 - 1].TileType == TileID.JunglePlants || Main.tile[num3, num4 - 1].TileType == TileID.JunglePlants2)
								{
									Tile t3 = Main.tile[num3, num4 - 1];
									t3.HasTile = false;
									PlaceTile(num3, num4 - 1, 201);
								}
								else if (Main.tile[num3, num4 - 1].TileType == TileID.PlantDetritus || Main.tile[num3, num4 - 1].TileType == TileID.ImmatureHerbs)
								{
									KillTile(num3, num4 - 1);
								}
							}
						}
					}
				}
				if (Main.tile[k, l].TileType == TileID.VineFlowers || Main.tile[k, l].TileType == TileID.Vines)
				{
					Main.tile[k, l].TileType = TileID.JungleVines;
				}
				if (l > GenVars.lavaLine + genRand.Next(-2, 3) + 2)
				{
					if (!remixWorldGen)
					{
						SpreadGrass(k, l, 59, 70);
					}
				}
				else
				{
					SpreadGrass(k, l, 59, 60);
				}
				if ((double)l > Main.rockLayer + 20.0 + (double)genRand.Next(-2, 3) && l <= GenVars.lavaLine + 2 - 20 - genRand.Next(-2, 3) && (k < beachDistance + 200 - 20 - genRand.Next(-2, 3) || k > Main.maxTilesX - beachDistance - 200 + 20 + genRand.Next(-2, 3)))
				{
					if (Main.tile[k, l].LiquidAmount > 0)
					{
						SetIsLiquidType(Main.tile[k, l], 2, false);
						SetIsLiquidType(Main.tile[k, l], 1, false);
					}
					if (Main.tile[k, l].TileType == TileID.Mud)
					{
						bool flag = false;
						for (int num5 = k - 1; num5 <= k + 1; num5++)
						{
							for (int num6 = l - 1; num6 <= l + 1; num6++)
							{
								if (Main.tile[num5, num6].TileType == TileID.JungleGrass)
								{
									flag = true;
								}
							}
						}
						if (!flag)
						{
							if ((double)l < (Main.rockLayer + (double)GenVars.lavaLine) / 2.0)
							{
								Main.tile[k, l].TileType = TileID.IceBlock;
							}
							else
							{
								Main.tile[k, l].TileType = TileID.SnowBlock;
							}
						}
					}
				}
				if (!remixWorldGen)
				{
					if ((Main.tile[k, l].TileType == TileID.Copper || Main.tile[k, l].TileType == TileID.Tin || Main.tile[k, l].TileType == TileID.Iron || Main.tile[k, l].TileType == TileID.Lead) && (double)l > ((double)GenVars.lavaLine + Main.rockLayer * 2.0) / 3.0 + (double)genRand.Next(-2, 3) + 2.0)
					{
						Main.tile[k, l].TileType = TileID.Dirt;
					}
				}
				else if (!remixWorldGen && (Main.tile[k, l].TileType == TileID.Silt || Main.tile[k, l].TileType == TileID.ClayBlock) && (double)l > ((double)GenVars.lavaLine + Main.rockLayer) / 2.0 + (double)genRand.Next(-2, 3) + 2.0)
				{
					Main.tile[k, l].TileType = TileID.Stone;
				}
				if (l <= num || (Main.tile[k, l].LiquidAmount != 0 && (Main.tile[k, l].LiquidType == LiquidID.Lava || Main.tile[k, l].LiquidType == LiquidID.Shimmer)))
				{
					continue;
				}
				if (getGoodWorldGen)
				{
					if (genRand.Next(150) == 0)
					{
						PlaceTile(k, l, 231, mute: true);
					}
				}
				else if (genRand.Next(25) == 0)
				{
					PlaceTile(k, l, 231, mute: true);
				}
			}
		}
		for (int num7 = 20; num7 < num; num7++)
		{
			for (int num8 = 20; num8 <= Main.maxTilesX - 20; num8++)
			{
				SetIsLiquidType(Main.tile[num8, num7], 2, false);
				if (Main.tile[num8, num7].TileType == TileID.HoneyDrip)
				{
					Main.tile[num8, num7].TileType = TileID.WaterDrip;
				}
				if (!remixWorldGen)
				{
					if (Main.tile[num8, num7].TileType == TileID.JungleGrass)
					{
						Main.tile[num8, num7].TileType = TileID.Grass;
						if (genRand.Next(2) == 0)
						{
							GrowTreeWithSettings(num8, num7, GrowTreeSettings.Profiles.VanityTree_Willow);
						}
						else
						{
							GrowTreeWithSettings(num8, num7, GrowTreeSettings.Profiles.VanityTree_Sakura);
						}
						if (!Main.tile[num8, num7 - 1].HasTile)
						{
							PlaceTile(num8, num7 - 1, 3);
						}
					}
					if (Main.tile[num8, num7].TileType == TileID.Mud)
					{
						Main.tile[num8, num7].TileType = TileID.Dirt;
					}
				}
				else
				{
					GrowTree(num8, num7);
				}
			}
		}
	}

	/// <summary>
	/// Replaces the internal Tile.SetIsLiquidType method.
	/// When value is true, sets LiquidType to liquidId; when false and current LiquidType matches, resets to 0.
	/// </summary>
	private static void SetIsLiquidType(Tile tile, int liquidId, bool value)
	{
		if (value)
		{
			tile.LiquidType = liquidId;
		}
		else if (tile.LiquidType == liquidId)
		{
			tile.LiquidType = LiquidID.Water;
		}
	}
}