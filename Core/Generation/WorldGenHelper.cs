using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using ReLogic.Utilities;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader.IO;
using Terraria.Utilities;
using Terraria.WorldBuilding;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.Persistence;
using TerrariaInfiniteWorld.Systems;
using static Terraria.WorldGen;

namespace TerrariaInfiniteWorld.Core.Generation;

/// <summary>
/// Provides chunk-aware wrappers for vanilla WorldGen methods used in infinite world generation.
/// <para/>
/// In vanilla Terraria, WorldGen methods operate on the full world tile array using world coordinates.
/// In the infinite world system, each chunk generates independently with an active window covering
/// only [ChunkStartX, ChunkStartX + Width). These wrappers ensure that operations targeting
/// world coordinates outside the current chunk are safely skipped.
/// <para/>
/// Design principles (matching DeterministicTerrainGenerator's approach):
/// - All genRand.Next() calls are replaced with ctx.HashRange()/ctx.HashDouble() for determinism
/// - Methods that take a single (x, y) point: skip if x is outside the chunk
/// - Methods that traverse the entire world: restrict traversal to the chunk's X range
/// - For vanilla methods requiring UnifiedRandom parameter, pass DeterministicRandom(ctx, salt)
/// - TileRunner spreading outside the chunk is acceptable: those tiles will be overwritten
///   when the neighboring chunk generates
/// </summary>
public static class WorldGenHelper
{
	// ============================================================
	// Core chunk bounds utilities
	// ============================================================

	/// <summary>
	/// Check if a world X coordinate falls within the current chunk's active window.
	/// </summary>
	public static bool IsInChunkX(ChunkGenContext ctx, int x)
		=> ctx.WorldToLocalX(x) >= 0;

	/// <summary>
	/// Check if a world X coordinate falls within the current chunk's active window (long overload).
	/// </summary>
	public static bool IsInChunkX(ChunkGenContext ctx, long x)
		=> x >= ctx.ChunkStartX && x < ctx.ChunkStartX + ctx.Geometry.Width;

	/// <summary>
	/// Infinite-world equivalent of WorldGen.InWorld.
	/// Checks X against chunk bounds instead of Main.maxTilesX, Y against Main.maxTilesY as normal.
	/// </summary>
	public static bool InWorld(ChunkGenContext ctx, int x, int y, int padding = 0)
		=> IsInChunkX(ctx, x) && y >= padding && y < Main.maxTilesY - padding;

	// ============================================================
	// Simple bounds-checked WorldGen wrappers
	// Each method checks IsInChunkX before calling the original WorldGen method.
	// If the target X is outside the chunk, the operation is skipped.
	// ============================================================

	/// <summary>
	/// Chunk-aware WorldGen.TileRunner. Only executes if the starting X is within the chunk.
	/// TileRunner may spread outside the chunk — that is acceptable, as those tiles
	/// will be overwritten when the neighboring chunk generates.
	/// </summary>
	public static void TileRunner(ChunkGenContext ctx, int x, int y, double strength, int steps, int type,
		bool addTile = false, double speedX = 0.0, double speedY = 0.0, bool noYChange = false,
		bool overRide = false, int wallType = -1)
	{
		if (!IsInChunkX(ctx, x)) return;
		WorldGen.TileRunner(x, y, strength, steps, type, addTile, speedX, speedY, noYChange, overRide, wallType);
	}

	/// <summary>Chunk-aware WorldGen.MudWallRunner.</summary>
	public static void MudWallRunner(ChunkGenContext ctx, int x, int y)
	{
		if (!IsInChunkX(ctx, x)) return;
		WorldGen.MudWallRunner(x, y);
	}

	/// <summary>Chunk-aware WorldGen.KillTile.</summary>
	public static void KillTile(ChunkGenContext ctx, int x, int y, bool fail = false, bool effectOnly = false, bool noItem = false)
	{
		if (!IsInChunkX(ctx, x)) return;
		WorldGen.KillTile(x, y, fail, effectOnly, noItem);
	}

	/// <summary>Chunk-aware WorldGen.PlaceTile.</summary>
	public static bool PlaceTile(ChunkGenContext ctx, int x, int y, int type, bool mute = false,
		bool forced = false, int style = -1, int alternate = 0)
	{
		if (!IsInChunkX(ctx, x)) return false;
		return WorldGen.PlaceTile(x, y, type, mute, forced, style, alternate);
	}

	/// <summary>Chunk-aware WorldGen.GrowPalmTree.</summary>
	public static bool GrowPalmTree(ChunkGenContext ctx, int x, int y)
	{
		if (!IsInChunkX(ctx, x)) return false;
		return WorldGen.GrowPalmTree(x, y);
	}

	/// <summary>Chunk-aware WorldGen.PlantCactus.</summary>
	public static void PlantCactus(ChunkGenContext ctx, int x, int y)
	{
		if (!IsInChunkX(ctx, x)) return;
		WorldGen.PlantCactus(x, y);
	}

	/// <summary>Chunk-aware WorldGen.PlantSeaOat.</summary>
	public static bool PlantSeaOat(ChunkGenContext ctx, int x, int y)
	{
		if (!IsInChunkX(ctx, x)) return false;
		return WorldGen.PlantSeaOat(x, y);
	}

	/// <summary>Chunk-aware WorldGen.GrowSeaOat.</summary>
	public static void GrowSeaOat(ChunkGenContext ctx, int x, int y)
	{
		if (!IsInChunkX(ctx, x)) return;
		WorldGen.GrowSeaOat(x, y);
	}

	/// <summary>Chunk-aware WorldGen.PlaceOasisPlant.</summary>
	public static void PlaceOasisPlant(ChunkGenContext ctx, int x, int y, ushort type = 530)
	{
		if (!IsInChunkX(ctx, x)) return;
		WorldGen.PlaceOasisPlant(x, y, type);
	}

	/// <summary>Chunk-aware WorldGen.PlaceBamboo.</summary>
	public static bool PlaceBamboo(ChunkGenContext ctx, int x, int y)
	{
		if (!IsInChunkX(ctx, x)) return false;
		return WorldGen.PlaceBamboo(x, y);
	}

	/// <summary>Chunk-aware WorldGen.placeTNTBarrel.</summary>
	public static void PlaceTNTBarrel(ChunkGenContext ctx, int x, int y)
	{
		if (!IsInChunkX(ctx, x)) return;
		WorldGen.placeTNTBarrel(x, y);
	}

	/// <summary>Chunk-aware WorldGen.ScanTileColumnAndRemoveClumps.</summary>
	public static void ScanTileColumnAndRemoveClumps(ChunkGenContext ctx, int x)
	{
		if (!IsInChunkX(ctx, x)) return;
		WorldGen.ScanTileColumnAndRemoveClumps(x);
	}

	/// <summary>Chunk-aware WorldGen.GetAdjustedFloorPosition.</summary>
	public static Point GetAdjustedFloorPosition(ChunkGenContext ctx, int x, int y)
	{
		if (!IsInChunkX(ctx, x)) return new Point(x, y);
		return WorldGen.GetAdjustedFloorPosition(x, y);
	}

	// ============================================================
	// Deterministic random replacements
	// ============================================================

	/// <summary>
	/// Deterministic replacement for WorldGen.RollRandomSeaShellStyle().
	/// Original uses genRand — this uses ctx.HashRange for reproducibility.
	/// Vanilla source: SRC/1.4.4.9/Terraria/WorldGen.cs:37841
	/// </summary>
	public static int RollRandomSeaShellStyle(ChunkGenContext ctx, long salt)
	{
		int result = ctx.HashRange(salt, 9901, 0, 2);
		if (ctx.HashRange(salt, 9902, 0, 10) == 0)
			result = 2;
		if (ctx.HashRange(salt, 9903, 0, 10) == 0)
			result = 3;
		if (ctx.HashRange(salt, 9904, 0, 50) == 0)
			result = 4;
		return result;
	}

	// ============================================================
	// TuneOceanDepth — deterministic replacement
	// ============================================================

	/// <summary>
	/// Deterministic replacement for WorldGen.TuneOceanDepth.
	/// Original uses genRand.Next(10, 20) — this uses ctx.HashRange.
	/// Vanilla source: SRC/1.4.4.9/Terraria/WorldGen.cs:19435
	/// </summary>
	public static double TuneOceanDepth(ChunkGenContext ctx, long salt, int count, double depth, bool floridaStyle = false)
	{
		double increment = ctx.HashRange(salt, 9902, 10, 20);
		if (!floridaStyle)
		{
			if (count < 3) depth += increment * 0.2;
			else if (count < 6) depth += increment * 0.15;
			else if (count < 9) depth += increment * 0.1;
			else if (count < 15) depth += increment * 0.07;
			else if (count < 50) depth += increment * 0.05;
			else if (count < 75) depth += increment * 0.04;
			else if (count < 100) depth += increment * 0.03;
			else if (count < 125) depth += increment * 0.02;
			else if (count < 150) depth += increment * 0.01;
			else if (count < 175) depth += increment * 0.005;
			else if (count < 200) depth += increment * 0.001;
			else if (count < 230) depth += increment * 0.01;
			else if (count < 235) depth += increment * 0.05;
			else if (count < 240) depth += increment * 0.1;
			else if (count < 245) depth += increment * 0.05;
			else if (count < 255) depth += increment * 0.01;
		}
		else
		{
			if (count < 3) depth += increment * 0.001;
			else if (count < 6) depth += increment * 0.002;
			else if (count < 9) depth += increment * 0.004;
			else if (count < 15) depth += increment * 0.007;
			else if (count < 50) depth += increment * 0.01;
			else if (count < 75) depth += increment * 0.014;
			else if (count < 100) depth += increment * 0.019;
			else if (count < 125) depth += increment * 0.027;
			else if (count < 150) depth += increment * 0.038;
			else if (count < 175) depth += increment * 0.052;
			else if (count < 200) depth += increment * 0.08;
			else if (count < 230) depth += increment * 0.12;
			else if (count < 235) depth += increment * 0.16;
			else if (count < 240) depth += increment * 0.27;
			else if (count < 245) depth += increment * 0.43;
			else if (count < 255) depth += increment * 0.6;
		}
		return depth;
	}

	// ============================================================
	// Chunk-scoped traversal methods
	// These replace vanilla methods that traverse the entire world.
	// They restrict traversal to the current chunk's X range and use
	// ctx.HashRange/ctx.HashDouble instead of genRand (matching
	// DeterministicTerrainGenerator's approach).
	// ============================================================

	/// <summary>
	/// Chunk-scoped replacement for WorldGen.MatureTheHerbPlants().
	/// Original traverses [10, Main.maxTilesX-10) x [10, Main.maxTilesY-10).
	/// This version only traverses the current chunk's X range.
	/// Uses ctx.HashDouble instead of genRand for deterministic results.
	/// Vanilla source: SRC/1.4.4.9/Terraria/WorldGen.cs:38313
	/// </summary>
	public static void MatureTheHerbPlants(ChunkGenContext ctx)
	{
		int startX = Math.Max(10, (int)ctx.ChunkStartX);
		int endX = Math.Min(Main.maxTilesX - 10, (int)(ctx.ChunkStartX + ctx.Geometry.Width));
		for (int i = startX; i < endX; i++)
		{
			for (int j = 10; j < Main.maxTilesY - 10; j++)
			{
				long cellKey = (long)i * Main.maxTilesY + j;
				if ((double)j > Main.rockLayer
					&& (Main.tile[i, j + 1].TileType == TileID.Mud || Main.tile[i, j + 1].TileType == TileID.Dirt)
					&& WorldGen.SolidTile(i, j + 1)
					&& !Main.tile[i, j].HasTile
					&& Main.tile[i, j].LiquidAmount == 0
					&& ctx.HashDouble(cellKey, 9903) < 1.0 / 25.0)
				{
					Tile t = Main.tile[i, j];
					t.HasTile = true;
					t.TileType = TileID.ImmatureHerbs;
					t.TileFrameX = 36;
					t.TileFrameY = 0;
				}
				if (Main.tile[i, j].TileType == TileID.ImmatureHerbs && ctx.HashDouble(cellKey, 9904) < 1.0 / 3.0)
				{
					Main.tile[i, j].TileType = TileID.MatureHerbs;
					if (Main.tile[i, j].TileFrameX == 36 && ctx.HashDouble(cellKey, 9905) < 0.5)
					{
						Main.tile[i, j].TileType = TileID.BloomingHerbs;
					}
				}
			}
		}
	}

	/// <summary>
	/// Chunk-scoped replacement for WorldGen.GrowGlowTulips().
	/// Original picks random positions across the entire world using genRand.
	/// This version picks random positions within the chunk using ctx.HashRange.
	/// TryGrowingGlowTulip internally uses genRand — we pass DeterministicRandom
	/// via the UnifiedRandom parameter pattern (same as DeterministicTerrainGenerator
	/// does for RandomizeBackgrounds/RandomizeMoonState).
	/// Vanilla source: SRC/1.4.4.9/Terraria/WorldGen.cs:38282
	/// </summary>
	public static void GrowGlowTulips(ChunkGenContext ctx)
	{
		int worldScale = Main.maxTilesX switch
		{
			> 6400 => 2,
			> 4200 => 1,
			_ => 0
		};
		int tulipCount = worldScale switch
		{
			1 => 4,
			2 => 6,
			_ => 2
		};

		int nearEdge = 100;
		int farEdge = 300;
		int placed = 0;
		int attempts = 10000;
		int attemptThreshold = (int)(attempts * 0.75);

		while (placed < tulipCount)
		{
			attempts--;
			if (attempts <= 0) break;

			int i, j;
			if (placed >= tulipCount / 2 && (attempts <= attemptThreshold || ctx.HashRange(attempts, 9907, 0, 2) != 0))
			{
				i = ctx.HashRange(attempts, 9908,
					(int)(ctx.ChunkStartX + ctx.Geometry.Width) - farEdge,
					(int)(ctx.ChunkStartX + ctx.Geometry.Width) - nearEdge);
			}
			else
			{
				i = ctx.HashRange(attempts, 9909,
					(int)ctx.ChunkStartX + nearEdge,
					(int)ctx.ChunkStartX + farEdge);
			}

			j = !remixWorldGen
				? ctx.HashRange(attempts, 9910, (int)Main.worldSurface, Main.maxTilesY - 200)
				: ctx.HashRange(attempts, 9911, (int)Main.worldSurface, Main.maxTilesY - 350);

			if (TryGrowingGlowTulip(i, j))
			{
				placed++;
			}
		}
	}

	/// <summary>
	/// Chunk-scoped replacement for WorldGen.ShimmerCleanUp().
	/// Original operates around GenVars.shimmerPosition with a fixed radius.
	/// This version only executes if the shimmer position is within or near the chunk.
	/// All genRand.NextDouble() calls replaced with ctx.HashDouble().
	/// Vanilla source: SRC/1.4.4.9/Terraria/WorldGen.cs:27450
	/// </summary>
	public static void ShimmerCleanUp(ChunkGenContext ctx)
	{
		if (GenVars.shimmerPosition == Vector2D.Zero) return;

		int radius = 120;
		int shimmerX = (int)GenVars.shimmerPosition.X;
		int shimmerY = (int)GenVars.shimmerPosition.Y;

		// Skip if shimmer area doesn't overlap with the chunk at all
		if (shimmerX + radius < ctx.ChunkStartX || shimmerX - radius >= ctx.ChunkStartX + ctx.Geometry.Width)
			return;

		int xMin = Math.Max(shimmerX - radius, (int)ctx.ChunkStartX);
		int xMax = Math.Min(shimmerX + radius, (int)(ctx.ChunkStartX + ctx.Geometry.Width) - 1);
		int yMin = shimmerY - radius;
		int yMax = shimmerY + radius;

		ShimmerRemoveWater();

		int smallRadius = 90;
		for (int i = yMin; i <= yMax; i++)
		{
			for (int j = xMin; j <= xMax; j++)
			{
				if (j < 0 || j >= Main.maxTilesX || i < 0 || i >= Main.maxTilesY) continue;

				double dist = Math.Sqrt(
					Math.Pow(Math.Abs(j - GenVars.shimmerPosition.X), 2.0) +
					Math.Pow(Math.Abs(i - GenVars.shimmerPosition.Y), 2.0));

				if (dist < radius)
				{
					Tile st = Main.tile[j, i];
					if (st.TileType == TileID.Demonite || st.TileType == TileID.Crimtane)
						st.TileType = TileID.Stone;
					if (st.TileType == TileID.Cobweb || st.TileType == TileID.Obsidian ||
						st.TileType == TileID.HoneyBlock || st.TileType == TileID.CrispyHoneyBlock ||
						st.TileType == TileID.ShimmerBlock)
						st.HasTile = false;
					if (TileID.Sets.Conversion.Moss[st.TileType])
						st.TileType = TileID.Stone;
					if (st.TileType == TileID.LongMoss)
						st.HasTile = false;
				}

				// Original: genRand.NextDouble() * 0.02 — replaced with ctx.HashDouble
				long cellKey = (long)j * 1000 + i;
				double jitterX = ctx.HashDouble(cellKey, 9913) * 0.02;
				double jitterY = ctx.HashDouble(cellKey, 9914) * 0.02;
				double distStretched = i <= GenVars.shimmerPosition.Y
					? Math.Sqrt(
						Math.Pow(Math.Abs(j - GenVars.shimmerPosition.X) * (1.0 + jitterX), 2.0) +
						Math.Pow(Math.Abs(i - GenVars.shimmerPosition.Y) * 1.4 * (1.0 + jitterY), 2.0))
					: Math.Sqrt(
						Math.Pow(Math.Abs(j - GenVars.shimmerPosition.X) * (1.0 + jitterX), 2.0) +
						Math.Pow(Math.Abs(i - GenVars.shimmerPosition.Y) * 1.2 * (1.0 + jitterY), 2.0));

				if (distStretched < smallRadius)
				{
					WorldGen.Convert(j, i, 0, 3, true, true);
				}
			}
		}
	}

	// ============================================================
	// NotTheBees — chunk-scoped version
	// All genRand calls replaced with ctx.HashRange/ctx.HashDouble,
	// matching DeterministicTerrainGenerator's approach.
	// ============================================================

	/// <summary>
	/// Chunk-scoped NotTheBees. Only processes tiles within the current chunk's X range.
	/// All genRand.Next() calls replaced with ctx.HashRange() for determinism.
	/// </summary>
	public static void NotTheBees(ChunkGenContext ctx)
	{
		if (!notTheBees) return;

		int num = Main.maxTilesX / 7;
		int startX = Math.Max(0, (int)ctx.ChunkStartX);
		int endX = Math.Min(Main.maxTilesX, (int)(ctx.ChunkStartX + ctx.Geometry.Width));

		for (int i = startX; i < endX; i++)
		{
			for (int j = 0; j < Main.maxTilesY - 180; j++)
			{
				long cellKey = (long)i * Main.maxTilesY + j;
				// Original: genRand.Next(3) — replaced with ctx.HashRange
				if (remixWorldGen && (i < num + ctx.HashRange(cellKey, 9921, 0, 3) || i >= Main.maxTilesX - num - ctx.HashRange(cellKey, 9922, 0, 3) || ((double)j > (Main.worldSurface * 2.0 + Main.rockLayer) / 3.0 + (double)ctx.HashRange(cellKey, 9923, 0, 3) && j < Main.maxTilesY - 350 - ctx.HashRange(cellKey, 9924, 0, 3))))
					continue;

				if (Main.tile[i, j].TileType == TileID.Vines)
					Main.tile[i, j].TileType = TileID.JungleVines;

				if ((WorldGen.SolidOrSlopedTile(i, j) || TileID.Sets.CrackedBricks[Main.tile[i, j].TileType]) && !TileID.Sets.Ore[Main.tile[i, j].TileType] && Main.tile[i, j].TileType != TileID.Silt && Main.tile[i, j].TileType != TileID.ClayBlock)
				{
					if (Main.tile[i, j].TileType == TileID.LivingWood || Main.tile[i, j].TileType == TileID.LivingMahogany)
					{
						if (!remixWorldGen) Main.tile[i, j].TileType = TileID.LivingMahogany;
					}
					else if (Main.tile[i, j].TileType == TileID.LeafBlock || Main.tile[i, j].TileType == TileID.LivingMahoganyLeaves)
					{
						if (!remixWorldGen) Main.tile[i, j].TileType = TileID.LivingMahoganyLeaves;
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
								// Original: genRand.Next(3) — replaced with ctx.HashRange
								if (i < beachDistance + ctx.HashRange(cellKey, 9925, 0, 3) || i > Main.maxTilesX - beachDistance - ctx.HashRange(cellKey, 9926, 0, 3))
									Main.tile[i, j].TileType = TileID.HoneyBlock;
							}
							else if ((i <= beachDistance - ctx.HashRange(cellKey, 9927, 0, 3) || i >= Main.maxTilesX - beachDistance + ctx.HashRange(cellKey, 9928, 0, 3) || (Main.tile[i, j].TileType != TileID.HardenedSand && Main.tile[i, j].TileType != TileID.Sandstone)) && Main.tile[i, j].TileType != TileID.ClosedDoor && Main.tile[i, j].TileType != TileID.Crimstone && Main.tile[i, j].TileType != TileID.Ebonstone && Main.tile[i, j].TileType != TileID.Traps && Main.tile[i, j].TileType != TileID.Boulder && Main.tile[i, j].TileType != TileID.Explosives)
							{
								Tile t0 = Main.tile[i, j];
								if (Main.tileDungeon[t0.TileType] || TileID.Sets.CrackedBricks[t0.TileType])
									t0.TileColor = PaintID.DeepOrangePaint;
								else if (t0.TileType == TileID.LihzahrdBrick)
									t0.TileColor = PaintID.DeepYellowPaint;
								else if (Main.tile[i, j].TileType != TileID.Sunplate && Main.tile[i, j].TileType != TileID.MushroomGrass && Main.tile[i, j].TileType != TileID.Spikes && Main.tile[i, j].TileType != TileID.WoodenSpikes)
								{
									if (TileID.Sets.Conversion.Grass[Main.tile[i, j].TileType] || Main.tile[i, j].TileType == TileID.JungleGrass || Main.tile[i, j].TileType == TileID.MushroomGrass)
									{
										// Original: genRand.Next(-2, 3) — replaced with ctx.HashRange
										Main.tile[i, j].TileType = j > GenVars.lavaLine + ctx.HashRange(cellKey, 9929, -2, 3) + 2 ? TileID.MushroomGrass : TileID.JungleGrass;
									}
									else if (Main.tile[i, j].TileType == TileID.Dirt || Main.tile[i, j].TileType == TileID.Mud)
									{
										Main.tile[i, j].TileType = TileID.Mud;
									}
									else if (Main.tile[i, j].TileType != TileID.AshGrass)
									{
										if (j > GenVars.lavaLine + ctx.HashRange(cellKey, 9930, -2, 3) + 2)
											Main.tile[i, j].TileType = TileID.CrispyHoneyBlock;
										else if (!remixWorldGen || (double)j > Main.worldSurface + (double)ctx.HashRange(cellKey, 9931, -1, 2))
											Main.tile[i, j].TileType = TileID.Hive;
									}
								}
							}
						}
					}
				}

				// Wall conversion
				if (Main.tile[i, j].WallType != WallID.MudUnsafe && Main.tile[i, j].WallType != WallID.JungleUnsafe && Main.tile[i, j].WallType != WallID.JungleUnsafe1 && Main.tile[i, j].WallType != WallID.JungleUnsafe2 && Main.tile[i, j].WallType != WallID.JungleUnsafe3 && Main.tile[i, j].WallType != WallID.JungleUnsafe4 && Main.tile[i, j].WallType != WallID.IridescentBrick && Main.tile[i, j].WallType != WallID.MudstoneBrick && Main.tile[i, j].WallType != WallID.RichMaogany && Main.tile[i, j].WallType != WallID.GoldBrick && Main.tile[i, j].WallType != WallID.Glass && Main.tile[i, j].WallType != WallID.DiscWall && Main.tile[i, j].WallType != WallID.Sandstone && Main.tile[i, j].WallType != WallID.HardenedSand && Main.tile[i, j].WallType != WallID.SandstoneBrick && Main.tile[i, j].WallType != WallID.LivingWoodUnsafe)
				{
					Tile t1 = Main.tile[i, j];
					if (t1.WallType == WallID.LihzahrdBrickUnsafe)
						t1.WallColor = PaintID.DeepYellowPaint;
					else if (Main.wallDungeon[t1.WallType])
						t1.WallColor = PaintID.DeepOrangePaint;
					else if (t1.WallType == WallID.GrassUnsafe)
						Main.tile[i, j].WallType = WallID.JungleUnsafe;
					else if (t1.WallType != WallID.EbonstoneUnsafe && t1.WallType != WallID.CrimstoneUnsafe && t1.WallType != WallID.Cloud && t1.WallType != WallID.SpiderUnsafe && t1.WallType != WallID.HellstoneBrickUnsafe && t1.WallType != WallID.ObsidianBrickUnsafe && t1.WallType > WallID.None && (!remixWorldGen || (double)j > Main.worldSurface + (double)ctx.HashRange(cellKey, 9932, -1, 2)))
						Main.tile[i, j].WallType = WallID.HiveUnsafe;
				}

				// Liquid conversion
				if (Main.tile[i, j].LiquidAmount > 0 && j <= GenVars.lavaLine + 2)
				{
					if ((double)j > Main.rockLayer && (i < beachDistance + 200 || i > Main.maxTilesX - beachDistance - 200))
						SetIsLiquidType(Main.tile[i, j], 2, false);
					else if (Main.wallDungeon[Main.tile[i, j].WallType])
						SetIsLiquidType(Main.tile[i, j], 2, false);
					else
						SetIsLiquidType(Main.tile[i, j], 2, true);
				}
			}
		}
	}



	/// <summary>
	/// Chunk-scoped replacement for WorldGen.FinishNotTheBees().
	/// Original traverses [25, maxTilesX-25) x [25, maxTilesY-25) using genRand.
	/// This version restricts X traversal to the current chunk and replaces
	/// all genRand calls with ctx.HashRange for deterministic chunk generation.
	/// Vanilla source: SRC/1.4.4.9/Terraria/WorldGen.cs
	/// </summary>
	public static void FinishNotTheBees(ChunkGenContext ctx)
	{
		if (!notTheBees) return;
		int num = 0;
		int cloudStartX = Math.Max(20, (int)ctx.ChunkStartX);
		int cloudEndX = Math.Min(Main.maxTilesX - 20, (int)(ctx.ChunkStartX + ctx.Geometry.Width));
		for (int i = 20; (double)i < Main.worldSurface; i++)
		{
			for (int j = cloudStartX; j < cloudEndX; j++)
			{
				if (Main.tile[j, i].HasTile && TileID.Sets.Clouds[Main.tile[j, i].TileType])
				{ num = i; break; }
			}
		}
		int startX = Math.Max(25, (int)ctx.ChunkStartX);
		int endX = Math.Min(Main.maxTilesX - 25, (int)(ctx.ChunkStartX + ctx.Geometry.Width));
		for (int k = startX; k < endX; k++)
		{
			for (int l = 25; l < Main.maxTilesY - 25; l++)
			{
				long cellKey = (long)k * Main.maxTilesY + l;
				if (Main.tile[k, l].TileType == TileID.Bamboo) TileFrame(ctx, k, l);
				int num2 = remixWorldGen ? 10 : 20;
				if (Main.tile[k, l].TileType == TileID.Ebonstone || (remixWorldGen && Main.tile[k, l].TileType == TileID.CorruptGrass && (double)l < Main.worldSurface))
				{
					for (int m = k - num2; m <= k + num2; m++) { for (int n = l - num2; n <= l + num2; n++) { if (Main.tile[m, n].TileType == TileID.JungleGrass) { if (Main.tile[m, n + 1].TileType == TileID.BeeHive) KillTile(ctx, m, n + 1); Main.tile[m, n].TileType = TileID.CorruptJungleGrass; if (Main.tile[m, n - 1].TileType == TileID.JunglePlants || Main.tile[m, n - 1].TileType == TileID.JunglePlants2) { Tile t2 = Main.tile[m, n - 1]; t2.HasTile = false; PlaceTile(ctx, m, n - 1, 24); } } else if (Main.tile[m, n - 1].TileType == TileID.PlantDetritus || Main.tile[m, n - 1].TileType == TileID.ImmatureHerbs) KillTile(ctx, m, n - 1); } }
				}
				else if (Main.tile[k, l].TileType == TileID.Crimstone || (remixWorldGen && Main.tile[k, l].TileType == TileID.CrimsonGrass && (double)l < Main.worldSurface))
				{
					for (int num3 = k - num2; num3 <= k + num2; num3++) { for (int num4 = l - num2; num4 <= l + num2; num4++) { if (Main.tile[num3, num4].TileType == TileID.JungleGrass) { if (Main.tile[num3, num4 + 1].TileType == TileID.BeeHive) KillTile(ctx, num3, num4 + 1); Main.tile[num3, num4].TileType = TileID.CrimsonJungleGrass; if (Main.tile[num3, num4 - 1].TileType == TileID.JunglePlants || Main.tile[num3, num4 - 1].TileType == TileID.JunglePlants2) { Tile t3 = Main.tile[num3, num4 - 1]; t3.HasTile = false; PlaceTile(ctx, num3, num4 - 1, 201); } else if (Main.tile[num3, num4 - 1].TileType == TileID.PlantDetritus || Main.tile[num3, num4 - 1].TileType == TileID.ImmatureHerbs) KillTile(ctx, num3, num4 - 1); } } }
				}
				if (Main.tile[k, l].TileType == TileID.VineFlowers || Main.tile[k, l].TileType == TileID.Vines) Main.tile[k, l].TileType = TileID.JungleVines;
				if (l > GenVars.lavaLine + ctx.HashRange(cellKey, 9940, -2, 3) + 2) { if (!remixWorldGen) SpreadGrass(ctx, k, l, 59, 70); }
				else SpreadGrass(ctx, k, l, 59, 60);
				if ((double)l > Main.rockLayer + 20.0 + (double)ctx.HashRange(cellKey, 9941, -2, 3) && l <= GenVars.lavaLine + 2 - 20 - ctx.HashRange(cellKey, 9942, -2, 3) && (k < beachDistance + 200 - 20 - ctx.HashRange(cellKey, 9943, -2, 3) || k > Main.maxTilesX - beachDistance - 200 + 20 + ctx.HashRange(cellKey, 9944, -2, 3)))
				{
					if (Main.tile[k, l].LiquidAmount > 0) { SetIsLiquidType(Main.tile[k, l], 2, false); SetIsLiquidType(Main.tile[k, l], 1, false); }
					if (Main.tile[k, l].TileType == TileID.Mud) { bool flag = false; for (int num5 = k - 1; num5 <= k + 1; num5++) { for (int num6 = l - 1; num6 <= l + 1; num6++) { if (Main.tile[num5, num6].TileType == TileID.JungleGrass) flag = true; } } if (!flag) { if ((double)l < (Main.rockLayer + (double)GenVars.lavaLine) / 2.0) Main.tile[k, l].TileType = TileID.IceBlock; else Main.tile[k, l].TileType = TileID.SnowBlock; } }
				}
				if (!remixWorldGen) { if ((Main.tile[k, l].TileType == TileID.Copper || Main.tile[k, l].TileType == TileID.Tin || Main.tile[k, l].TileType == TileID.Iron || Main.tile[k, l].TileType == TileID.Lead) && (double)l > ((double)GenVars.lavaLine + Main.rockLayer * 2.0) / 3.0 + (double)ctx.HashRange(cellKey, 9945, -2, 3) + 2.0) Main.tile[k, l].TileType = TileID.Dirt; }
				else if (!remixWorldGen && (Main.tile[k, l].TileType == TileID.Silt || Main.tile[k, l].TileType == TileID.ClayBlock) && (double)l > ((double)GenVars.lavaLine + Main.rockLayer) / 2.0 + (double)ctx.HashRange(cellKey, 9946, -2, 3) + 2.0) Main.tile[k, l].TileType = TileID.Stone;
				if (l <= num || (Main.tile[k, l].LiquidAmount != 0 && (Main.tile[k, l].LiquidType == LiquidID.Lava || Main.tile[k, l].LiquidType == LiquidID.Shimmer))) continue;
				if (getGoodWorldGen) { if (ctx.HashRange(cellKey, 9947, 0, 150) == 0) PlaceTile(ctx, k, l, 231, mute: true); }
				else if (ctx.HashRange(cellKey, 9948, 0, 25) == 0) PlaceTile(ctx, k, l, 231, mute: true);
			}
		}
		int surfStartX = Math.Max(20, (int)ctx.ChunkStartX);
		int surfEndX = Math.Min(Main.maxTilesX - 20, (int)(ctx.ChunkStartX + ctx.Geometry.Width));
		for (int num7 = 20; num7 < num; num7++)
		{
			for (int num8 = surfStartX; num8 < surfEndX; num8++)
			{
				SetIsLiquidType(Main.tile[num8, num7], 2, false);
				if (Main.tile[num8, num7].TileType == TileID.HoneyDrip) Main.tile[num8, num7].TileType = TileID.WaterDrip;
				if (!remixWorldGen)
				{
					long surfKey = (long)num8 * Main.maxTilesY + num7;
					if (Main.tile[num8, num7].TileType == TileID.JungleGrass) { Main.tile[num8, num7].TileType = TileID.Grass; if (ctx.HashRange(surfKey, 9949, 0, 2) == 0) GrowTreeWithSettings(num8, num7, GrowTreeSettings.Profiles.VanityTree_Willow); else GrowTreeWithSettings(num8, num7, GrowTreeSettings.Profiles.VanityTree_Sakura); if (!Main.tile[num8, num7 - 1].HasTile) PlaceTile(ctx, num8, num7 - 1, 3); }
					if (Main.tile[num8, num7].TileType == TileID.Mud) Main.tile[num8, num7].TileType = TileID.Dirt;
				}
				else GrowTree(ctx, num8, num7);
			}
		}
	}

	// ============================================================
	// Read-only chunk-aware wrappers
	// These check chunk bounds and delegate to the original WorldGen method.
	// For read-only methods, out-of-bounds X returns false (matching vanilla
	// behavior when accessing tiles outside the world).
	// ============================================================

	/// <summary>Chunk-aware WorldGen.SolidTile. Returns false if x is outside chunk.</summary>
	public static bool SolidTile(ChunkGenContext ctx, int x, int y)
	{
		if (!IsInChunkX(ctx, x)) return false;
		return WorldGen.SolidTile(x, y);
	}

	/// <summary>Chunk-aware WorldGen.SolidOrSlopedTile. Returns false if x is outside chunk.</summary>
	public static bool SolidOrSlopedTile(ChunkGenContext ctx, int x, int y)
	{
		if (!IsInChunkX(ctx, x)) return false;
		return WorldGen.SolidOrSlopedTile(x, y);
	}

	// ============================================================
	// Write-operation chunk-aware wrappers
	// These skip the operation if the target X is outside the chunk.
	// ============================================================

	/// <summary>Chunk-aware WorldGen.SpreadGrass.</summary>
	public static void SpreadGrass(ChunkGenContext ctx, int x, int y, int soil, int grass, bool repeat = true)
	{
		if (!IsInChunkX(ctx, x)) return;
		WorldGen.SpreadGrass(x, y, soil, grass, repeat);
	}

	/// <summary>Chunk-aware WorldGen.SpreadGrass (2-arg overload).</summary>
	public static void SpreadGrass(ChunkGenContext ctx, int x, int y)
	{
		if (!IsInChunkX(ctx, x)) return;
		WorldGen.SpreadGrass(x, y);
	}

	/// <summary>Chunk-aware WorldGen.PlaceSmallPile.</summary>
	public static bool PlaceSmallPile(ChunkGenContext ctx, int x, int y, int width, int style, ushort type)
	{
		if (!IsInChunkX(ctx, x)) return false;
		return WorldGen.PlaceSmallPile(x, y, width, style, type);
	}

	/// <summary>Chunk-aware WorldGen.GrowTree.</summary>
	public static bool GrowTree(ChunkGenContext ctx, int x, int y)
	{
		if (!IsInChunkX(ctx, x)) return false;
		return WorldGen.GrowTree(x, y);
	}

	/// <summary>Chunk-aware WorldGen.TileFrame.</summary>
	public static void TileFrame(ChunkGenContext ctx, int x, int y, bool resetFrame = true, bool noBreak = false)
	{
		if (!IsInChunkX(ctx, x)) return;
		WorldGen.TileFrame(x, y, resetFrame, noBreak);
	}

	/// <summary>Chunk-aware WorldGen.PlacePot.</summary>
	public static bool PlacePot(ChunkGenContext ctx, int x, int y, ushort type, int style)
	{
		if (!IsInChunkX(ctx, x)) return false;
		return WorldGen.PlacePot(x, y, type, style);
	}

	/// <summary>Chunk-aware WorldGen.placeTrap.</summary>
	public static bool PlaceTrap(ChunkGenContext ctx, int x, int y)
	{
		if (!IsInChunkX(ctx, x)) return false;
		return WorldGen.placeTrap(x, y);
	}

	/// <summary>Chunk-aware WorldGen.Place3x2.</summary>
	public static void Place3x2(ChunkGenContext ctx, int x, int y, ushort type, int style = 0)
	{
		if (!IsInChunkX(ctx, x)) return;
		WorldGen.Place3x2(x, y, type, style);
	}

	/// <summary>Chunk-aware WorldGen.Place2xX.</summary>
	public static void Place2xX(ChunkGenContext ctx, int x, int y, ushort type, int style = 0)
	{
		if (!IsInChunkX(ctx, x) || !IsInChunkX(ctx, x + 1)) return;

		int frameX = style * 36;
		int frameY = 0;
		int height = 3;
		if (type == 105 && style == 34)
		{
			type = 349;
			style = 0;
			frameX = 0;
		}
		if (type == 105)
		{
			int frameRowGroup = style / 55;
			frameX -= 1980 * frameRowGroup;
			frameY += 54 * frameRowGroup;
		}
		if (type == 104)
		{
			height = 5;
		}
		if (type == 207)
		{
			height = 4;
		}

		int topY = y - height + 1;
		if (topY < ctx.ChunkStartY || y + 1 >= ctx.ChunkStartY + ctx.Geometry.Height)
		{
			return;
		}

		int localX = ctx.WorldToLocalXUnchecked(x);
		int localX2 = ctx.WorldToLocalXUnchecked(x + 1);
		bool canPlace = true;
		for (int worldY = topY; worldY <= y; worldY++)
		{
			int localY = worldY - ctx.ChunkStartY;
			if (ctx.Chunk[localX, localY].HasTile || ctx.Chunk[localX2, localY].HasTile)
			{
				canPlace = false;
				break;
			}
		}
		if (!canPlace)
		{
			return;
		}

		TileSnapshot belowLeft = ctx.Chunk[localX, y + 1 - ctx.ChunkStartY];
		TileSnapshot belowRight = ctx.Chunk[localX2, y + 1 - ctx.ChunkStartY];
		if (!belowLeft.HasTile || !belowRight.HasTile
			|| !Main.tileSolid[belowLeft.TileType] || Main.tileSolidTop[belowLeft.TileType] || belowLeft.Slope != 0 || belowLeft.HalfBlock || belowLeft.Inactive
			|| !Main.tileSolid[belowRight.TileType] || Main.tileSolidTop[belowRight.TileType] || belowRight.Slope != 0 || belowRight.HalfBlock || belowRight.Inactive)
		{
			return;
		}

		for (int row = 0; row < height; row++)
		{
			int localY = topY - ctx.ChunkStartY + row;

			TileSnapshot left = ctx.Chunk[localX, localY];
			left.HasTile = true;
			left.TileType = type;
			left.FrameX = (short)frameX;
			left.FrameY = (short)(frameY + row * 18);
			left.Slope = 0;
			left.HalfBlock = false;
			left.Inactive = false;
			ctx.Chunk[localX, localY] = left;

			TileSnapshot right = ctx.Chunk[localX2, localY];
			right.HasTile = true;
			right.TileType = type;
			right.FrameX = (short)(frameX + 18);
			right.FrameY = (short)(frameY + row * 18);
			right.Slope = 0;
			right.HalfBlock = false;
			right.Inactive = false;
			ctx.Chunk[localX2, localY] = right;
		}
	}

	/// <summary>Chunk-aware WorldGen.PlaceStatueTrap.</summary>
	public static void PlaceStatueTrap(ChunkGenContext ctx, int x, int y)
	{
		for (int i = -10; i <= 10; i++)
		{
			for (int j = -10; j <= 10; j++)
			{
				int trapX = x + i;
				int trapY = y + j;
				if (!InWorld(ctx, trapX, trapY) || !InWorld(ctx, trapX, trapY + 1))
				{
					continue;
				}

				int localX = ctx.WorldToLocalXUnchecked(trapX);
				int localY = trapY - ctx.ChunkStartY;
				TileSnapshot testTile = ctx.Chunk[localX, localY + 1];
				TileSnapshot tile = ctx.Chunk[localX, localY];
				if (!tile.HasTile
					&& testTile.HasTile
					&& Main.tileSolid[testTile.TileType]
					&& testTile.Slope == 0
					&& !testTile.HalfBlock
					&& !testTile.Inactive
					&& testTile.TileType != 162)
				{
					tile.HasTile = true;
					tile.TileType = 135;
					tile.FrameX = 0;
					tile.FrameY = 0;
					tile.Slope = 0;
					tile.HalfBlock = false;
					tile.Inactive = false;
					ctx.Chunk[localX, localY] = tile;
					if (ctx.Chunk[localX, localY].HasTile && ctx.Chunk[localX, localY].TileType == 135)
					{
						int lineStartX = x;
						int lineEndX = trapX;
						int lineStartY = y;
						int lineEndY = trapY;
						if (lineEndX < lineStartX)
						{
							Utils.Swap(ref lineEndX, ref lineStartX);
						}
						if (lineEndY < lineStartY)
						{
							Utils.Swap(ref lineEndY, ref lineStartY);
						}
						for (int wireX = lineStartX; wireX <= lineEndX; wireX++)
						{
							if (!InWorld(ctx, wireX, y))
							{
								continue;
							}

							int wireLocalX = ctx.WorldToLocalXUnchecked(wireX);
							int wireLocalY = y - ctx.ChunkStartY;
							TileSnapshot wireTile = ctx.Chunk[wireLocalX, wireLocalY];
							wireTile.WireRed = true;
							ctx.Chunk[wireLocalX, wireLocalY] = wireTile;
						}
						for (int wireY = lineStartY; wireY <= lineEndY; wireY++)
						{
							if (!InWorld(ctx, trapX, wireY))
							{
								continue;
							}

							int wireLocalX = ctx.WorldToLocalXUnchecked(trapX);
							int wireLocalY = wireY - ctx.ChunkStartY;
							TileSnapshot wireTile = ctx.Chunk[wireLocalX, wireLocalY];
							wireTile.WireRed = true;
							ctx.Chunk[wireLocalX, wireLocalY] = wireTile;
						}
						return;
					}
				}
			}
		}
	}

	/// <summary>Chunk-aware WorldGen.ShroomPatch.</summary>
	public static void ShroomPatch(ChunkGenContext ctx, int x, int y)
	{
		if (!IsInChunkX(ctx, x)) return;
		WorldGen.ShroomPatch(x, y);
	}

	/// <summary>
	/// 确保坐标不在 Ocean/Beach 区域。如果当前坐标在 Ocean/Beach，
	/// 向两侧搜索最近的非 Ocean 群系区域，将 x 修正到该区域内。
	/// 替代原版 while(oceanDepths) 拒绝采样——HashRange 是确定性函数，拒绝采样可能无限循环。
	/// </summary>
	public static void EnsureNonOcean(ChunkGenContext ctx, ref int x, int y)
	{
		BiomeType biome = ctx.GetBiome(x);
		if (biome != BiomeType.Ocean && biome != BiomeType.Beach)
			return;

		// 向两侧搜索最近的非 Ocean/Beach 群系区域
		// 每步偏移约一个群系区域宽度（3-7 段 × 段宽度），最多搜索 50 步
		for (int offset = 1; offset <= 50; offset++)
		{
			int step = offset * 200; // 每步约 200 tiles（一个群系区域的近似宽度）
			int rightX = x + step;
			int leftX = x - step;
			if (leftX < 0) leftX = 0;
			if (rightX >= Main.maxTilesX) rightX = Main.maxTilesX - 1;

			BiomeType rightBiome = ctx.GetBiome(rightX);
			if (rightBiome != BiomeType.Ocean && rightBiome != BiomeType.Beach)
			{
				x = rightX;
				return;
			}
			if (leftX > 0)
			{
				BiomeType leftBiome = ctx.GetBiome(leftX);
				if (leftBiome != BiomeType.Ocean && leftBiome != BiomeType.Beach)
				{
					x = leftX;
					return;
				}
			}
		}
		// 兜底：使用世界中心（不应到达此处，Forest 是主导群系）
		x = Main.maxTilesX / 2;
	}

	/// <summary>Chunk-aware WorldGen.oceanDepths. Uses GetBiome for infinite world ocean detection.</summary>
	public static bool OceanDepths(ChunkGenContext ctx, int x, int y)
	{
		// 无限世界改造：用群系区域判断替代原版固定坐标范围
		BiomeType biome = ctx.GetBiome(x);
		return biome == BiomeType.Ocean || biome == BiomeType.Beach;
	}

	/// <summary>
	/// 为 Water Chests pass 查找当前 chunk 内可用的液体坐标。
	/// 替代原版 while(不是水) 拒绝采样，避免在确定性 HashRange 下反复命中无效点。
	/// 保留原有“首次采样”和“后续重采样”使用不同 salt 的语义。
	/// </summary>
	public static bool TryFindWaterChestLocation(ChunkGenContext ctx, long salt, int initialXSalt, int initialYSalt, int retryXSalt, int retryYSalt, int minY, int maxY, bool allowRemixWater, out int x, out int y, ref int attempt, int maxAttempts = 10000)
	{
		x = 0;
		y = 0;
		while (attempt <= maxAttempts)
		{
			int candidateX;
			int candidateY;
			if (attempt == 0)
			{
				candidateX = ctx.HashRange(salt * 100 + attempt, initialXSalt, 50, Main.maxTilesX - 50);
				candidateY = ctx.HashRange(salt * 100 + attempt, initialYSalt, minY, maxY);
			}
			else
			{
				candidateX = ctx.HashRange(salt * 100 + attempt, retryXSalt, 50, Main.maxTilesX - 50);
				candidateY = ctx.HashRange(salt * 100 + attempt, retryYSalt, minY, maxY);
			}

			if (!IsInChunkX(ctx, candidateX))
			{
				attempt++;
				continue;
			}

			Tile tile = Main.tile[candidateX, candidateY];
			if (tile.LiquidAmount < 250)
			{
				attempt++;
				continue;
			}

			if (tile.LiquidType != LiquidID.Water && !notTheBees && !allowRemixWater)
			{
				attempt++;
				continue;
			}

			x = candidateX;
			y = candidateY;
			return true;
		}

		return false;
	}

	/// <summary>Chunk-aware WorldGen.Convert (4-arg overload).</summary>
	public static void Convert(ChunkGenContext ctx, int i, int j, int conversionType, int size)
	{
		if (!IsInChunkX(ctx, i)) return;
		WorldGen.Convert(i, j, conversionType, size);
	}

	/// <summary>Chunk-aware WorldGen.Convert (6-arg overload).</summary>
	public static void Convert(ChunkGenContext ctx, int i, int j, int conversionType, int size, bool tiles, bool walls)
	{
		if (!IsInChunkX(ctx, i)) return;
		WorldGen.Convert(i, j, conversionType, size, tiles, walls);
	}

	/// <summary>Chunk-aware WorldGen.AddBuriedChest (7-arg overload).</summary>
	public static bool AddBuriedChest(ChunkGenContext ctx, int i, int j, int contain, bool notNearOtherChests, int style, bool trySlope, ushort chestTileType)
	{
		if (!IsInChunkX(ctx, i))
		{
			return false;
		}

		if (chestTileType == 0)
		{
			chestTileType = 21;
		}

		int chunkWorldXStart = (int)ctx.ChunkStartX;
		int chunkWorldXEnd = chunkWorldXStart + ctx.Geometry.Width;
		int chunkWorldYStart = ctx.ChunkStartY;
		int chunkWorldYEnd = chunkWorldYStart + ctx.Geometry.Height;
		if (j < chunkWorldYStart)
		{
			j = chunkWorldYStart;
		}
		if (j >= chunkWorldYEnd || j >= Main.maxTilesY - 10)
		{
			return false;
		}

		static bool SolidTile(TileSnapshot tile)
			=> tile.HasTile
				&& Main.tileSolid[tile.TileType]
				&& !Main.tileSolidTop[tile.TileType]
				&& !tile.HalfBlock
				&& tile.Slope == 0
				&& !tile.Inactive;

		static StoredItem[] CaptureItems(Item[] items)
		{
			StoredItem[] storedItems = new StoredItem[Chest.maxItems];
			for (int idx = 0; idx < storedItems.Length; idx++)
			{
				Item item = idx < items.Length ? items[idx] : null;
				if (item == null || item.IsAir)
				{
					storedItems[idx] = new StoredItem();
					continue;
				}

				using MemoryStream stream = new();
				TagIO.ToStream(ItemIO.Save(item), stream, compress: false);
				storedItems[idx] = new StoredItem
				{
					Data = stream.ToArray()
				};
			}

			return storedItems;
		}

		int localX = ctx.WorldToLocalXUnchecked(i);
		int solidY = -1;
		for (int worldY = j; worldY < chunkWorldYEnd && worldY < Main.maxTilesY - 10; worldY++)
		{
			TileSnapshot tile = ctx.Chunk[localX, worldY - chunkWorldYStart];
			if (tile.LiquidAmount > 0 && tile.LiquidKind == LiquidKind.Shimmer)
			{
				return false;
			}

			if (SolidTile(tile))
			{
				solidY = worldY;
				break;
			}
		}

		if (solidY == -1)
		{
			return false;
		}

		int xMin = Math.Max(0, i - 31);
		int xMax = Math.Min(Main.maxTilesX - 1, i + 31);
		int yMin = Math.Max(0, solidY - 31);
		int yMax = Math.Min(Main.maxTilesY - 1, solidY + 31);
		int regionWidth = xMax - xMin + 1;
		int regionHeight = yMax - yMin + 1;
		TileSnapshot[] tileBackup = new TileSnapshot[regionWidth * regionHeight];
		for (int worldX = xMin; worldX <= xMax; worldX++)
		{
			for (int worldY = yMin; worldY <= yMax; worldY++)
			{
				int index = (worldX - xMin) * regionHeight + (worldY - yMin);
				tileBackup[index] = TileSnapshotAdapter.Capture(Main.tile[worldX, worldY]);
			}
		}

		Dictionary<int, Chest> chestBackup = new();
		for (int chestIndex = 0; chestIndex < Main.chest.Length; chestIndex++)
		{
			Chest chest = Main.chest[chestIndex];
			if (chest == null)
			{
				continue;
			}

			if (chest.x >= xMin - 1 && chest.x <= xMax && chest.y >= yMin - 1 && chest.y <= yMax)
			{
				chestBackup[chestIndex] = chest;
			}
		}

		UnifiedRandom previousGenRand = WorldGen._genRand;
		int previousGenRandSeed = WorldGen._genRandSeed;
		try
		{
			for (int worldX = xMin; worldX <= xMax; worldX++)
			{
				for (int worldY = yMin; worldY <= yMax; worldY++)
				{
					Tile tile = Main.tile[worldX, worldY];
					if (worldX >= chunkWorldXStart && worldX < chunkWorldXEnd && worldY >= chunkWorldYStart && worldY < chunkWorldYEnd)
					{
						TileSnapshotAdapter.Apply(tile, ctx.Chunk[worldX - chunkWorldXStart, worldY - chunkWorldYStart]);
					}
					else
					{
						tile.ClearEverything();
					}
				}
			}

			int randomSeed = ctx.Hash(((long)i << 32) ^ (uint)solidY, 9910 + style + chestTileType);
			WorldGen._genRand = new UnifiedRandom(randomSeed);
			WorldGen._genRandSeed = WorldGen._lastSeed;

			bool placed = WorldGen.AddBuriedChest(i, solidY, contain, notNearOtherChests, style, trySlope, chestTileType);
			int placedChestIndex = Chest.FindChest(i - 1, solidY - 1);
			if (!placed || placedChestIndex == -1 || Main.chest[placedChestIndex] == null)
			{
				return false;
			}

			int captureXStart = Math.Max(xMin, chunkWorldXStart);
			int captureXEnd = Math.Min(xMax, chunkWorldXEnd - 1);
			int captureYStart = Math.Max(yMin, chunkWorldYStart);
			int captureYEnd = Math.Min(yMax, chunkWorldYEnd - 1);
			for (int worldX = captureXStart; worldX <= captureXEnd; worldX++)
			{
				for (int worldY = captureYStart; worldY <= captureYEnd; worldY++)
				{
					ctx.Chunk[worldX - chunkWorldXStart, worldY - chunkWorldYStart] = TileSnapshotAdapter.Capture(Main.tile[worldX, worldY]);
				}
			}

			Chest placedChest = Main.chest[placedChestIndex];
			for (int chestIdx = ctx.Chunk.Chests.Count - 1; chestIdx >= 0; chestIdx--)
			{
				StoredChest existingChest = ctx.Chunk.Chests[chestIdx];
				if (existingChest.GlobalX == placedChest.x && existingChest.Y == placedChest.y)
				{
					ctx.Chunk.Chests.RemoveAt(chestIdx);
				}
			}

			ctx.Chunk.Chests.Add(new StoredChest
			{
				GlobalX = placedChest.x,
				Y = placedChest.y,
				Name = placedChest.name ?? string.Empty,
				Items = CaptureItems(placedChest.item)
			});
			return true;
		}
		finally
		{
			for (int worldX = xMin; worldX <= xMax; worldX++)
			{
				for (int worldY = yMin; worldY <= yMax; worldY++)
				{
					int index = (worldX - xMin) * regionHeight + (worldY - yMin);
					TileSnapshotAdapter.Apply(Main.tile[worldX, worldY], tileBackup[index]);
				}
			}

			for (int chestIndex = 0; chestIndex < Main.chest.Length; chestIndex++)
			{
				if (chestBackup.TryGetValue(chestIndex, out Chest chest))
				{
					Main.chest[chestIndex] = chest;
				}
				else if (Main.chest[chestIndex] != null && Main.chest[chestIndex].x >= xMin - 1 && Main.chest[chestIndex].x <= xMax && Main.chest[chestIndex].y >= yMin - 1 && Main.chest[chestIndex].y <= yMax)
				{
					Main.chest[chestIndex] = null;
				}
			}

			WorldGen._genRand = previousGenRand;
			WorldGen._genRandSeed = previousGenRandSeed;
		}
	}

	/// <summary>
	/// Replaces the internal Tile.SetIsLiquidType method.
	/// When value is true, sets LiquidType to liquidId; when false and current LiquidType matches, resets to 0.
	/// </summary>
	private static void SetIsLiquidType(Tile tile, int liquidId, bool value)
	{
		if (value) tile.LiquidType = liquidId;
		else if (tile.LiquidType == liquidId) tile.LiquidType = LiquidID.Water;
	}

	// ============================================================
	// Chunk-scoped QuickWater (replaces Liquid.QuickWater for infinite worlds)
	// ============================================================

	/// <summary>
	/// Chunk-scoped equivalent of <c>Liquid.QuickWater</c>.
	/// Only scans for liquids within the current chunk's X range (for performance),
	/// but settles them using the full Main.tile boundaries (for correctness).
	/// The algorithm is otherwise identical to vanilla.
	/// </summary>
	public static void QuickWater(ChunkGenContext ctx, int verbose = 0, int minY = -1, int maxY = -1)
	{
		if (gen)
		{
			ShimmerRemoveWater();
			if (noTrapsWorldGen)
			{
				Main.tileSolid[138] = false;
			}
		}
		Main.tileSolid[379] = true;
		Liquid.tilesIgnoreWater(ignoreSolids: true);
		if (minY == -1)
		{
			minY = 3;
		}
		if (maxY == -1)
		{
			maxY = Main.maxTilesY - 3;
		}
		int startX = Math.Max(4, (int)ctx.ChunkStartX);
		int endX = Math.Min(Main.maxTilesX - 4, (int)(ctx.ChunkStartX + ctx.Geometry.Width));
		for (int num = maxY; num >= minY; num--)
		{
			for (int i = startX; i < endX; i++)
			{
				if (Main.tile[i, num].LiquidAmount != 0)
				{
					SettleWaterAtChunk(ctx, i, num);
				}
			}
		}
		Liquid.tilesIgnoreWater(ignoreSolids: false);
		if (gen)
		{
			ShimmerRemoveWater();
			if (noTrapsWorldGen)
			{
				Main.tileSolid[138] = true;
			}
		}
	}

	/// <summary>
	/// Chunk-scoped equivalent of <c>Liquid.SettleWaterAt</c>.
	/// Identical to vanilla — uses Main.tile boundaries (5, Main.maxTilesX-5) for horizontal spread,
	/// not chunk boundaries. Chunk-scoping only applies to the scan range in QuickWater above.
	/// </summary>
	private static void SettleWaterAtChunk(ChunkGenContext ctx, int originX, int originY)
	{
		Tile tile = Main.tile[originX, originY];
		Liquid.tilesIgnoreWater(ignoreSolids: true);
		if (tile.LiquidAmount == 0)
		{
			return;
		}
		int num = originX;
		int num2 = originY;
		bool tileAtXYHasLava = tile.lava();
		bool flag = tile.honey();
		bool flag2 = tile.shimmer();
		int num3 = tile.LiquidAmount;
		byte b = tile.liquidType();
		tile.LiquidAmount = 0;
		bool flag3 = true;
		while (true)
		{
			Tile tile2 = Main.tile[num, num2 + 1];
			bool flag4 = false;
			while (num2 < Main.maxTilesY - 5 && tile2.LiquidAmount == 0 && (!tile2.nactive() || !Main.tileSolid[tile2.type] || Main.tileSolidTop[tile2.type]))
			{
				num2++;
				flag4 = true;
				flag3 = false;
				tile2 = Main.tile[num, num2 + 1];
			}
			if (gen && flag4 && !flag && !flag2)
			{
				if (remixWorldGen)
				{
					b = ((num2 > GenVars.lavaLine && ((double)num2 < Main.rockLayer - 80.0 || num2 > Main.maxTilesY - 350) && !oceanDepths(num, num2)) ? ((byte)1) : ((byte)0));
				}
				else if (num2 > GenVars.waterLine)
				{
					b = 1;
				}
			}
			int num4 = -1;
			int num5 = 0;
			int num6 = -1;
			int num7 = 0;
			bool flag5 = false;
			bool flag6 = false;
			bool flag7 = false;
			while (true)
			{
				int probeX = num + num5 * num4;
				if (Main.tile[probeX, num2].LiquidAmount == 0)
				{
					num6 = num4;
					num7 = num5;
				}
				if (num4 == -1 && probeX < 5)
				{
					flag6 = true;
				}
				else if (num4 == 1 && probeX > Main.maxTilesX - 5)
				{
					flag5 = true;
				}
				tile2 = Main.tile[probeX, num2 + 1];
				if (tile2.LiquidAmount != 0 && tile2.LiquidAmount != byte.MaxValue && tile2.liquidType() == b)
				{
					int num8 = 255 - tile2.LiquidAmount;
					if (num8 > num3)
					{
						num8 = num3;
					}
					tile2.LiquidAmount += (byte)num8;
					num3 -= num8;
					if (num3 == 0)
					{
						break;
					}
				}
				if (num2 < Main.maxTilesY - 5 && tile2.LiquidAmount == 0 && (!tile2.nactive() || !Main.tileSolid[tile2.type] || Main.tileSolidTop[tile2.type]))
				{
					flag7 = true;
					break;
				}
				Tile tile3 = Main.tile[num + (num5 + 1) * num4, num2];
				if ((tile3.LiquidAmount != 0 && (!flag3 || num4 != 1)) || (tile3.nactive() && Main.tileSolid[tile3.type] && !Main.tileSolidTop[tile3.type]))
				{
					if (num4 == 1)
					{
						flag5 = true;
					}
					else
					{
						flag6 = true;
					}
				}
				if (flag6 && flag5)
				{
					break;
				}
				if (flag5)
				{
					num4 = -1;
					num5++;
				}
				else if (flag6)
				{
					if (num4 == 1)
					{
						num5++;
					}
					num4 = 1;
				}
				else
				{
					if (num4 == 1)
					{
						num5++;
					}
					num4 = -num4;
				}
			}
			num += num7 * num6;
			if (num3 == 0 || !flag7)
			{
				break;
			}
			num2++;
		}
		Main.tile[num, num2].LiquidAmount = (byte)num3;
		Main.tile[num, num2].liquidType(b);
		if (Main.tile[num, num2].LiquidAmount > 0)
		{
			Liquid.AttemptToMoveLava(num, num2, tileAtXYHasLava);
			Liquid.AttemptToMoveHoney(num, num2, flag);
			Liquid.AttemptToMoveShimmer(num, num2, flag2);
		}
		Liquid.tilesIgnoreWater(ignoreSolids: false);
	}

	// ============================================================
	// Corruption chasm generation (adapted from WorldGen.ChasmRunnerSideways / ChasmRunner)
	// All genRand calls replaced with ctx.HashRange for deterministic chunk generation.
	// Salt base 5505+ to avoid collisions with existing DeterministicTerrainGenerator salts.
	// ============================================================

	/// <summary>
	/// Chunk-aware equivalent of <c>WorldGen.ChasmRunnerSideways</c>.
	/// Runs a chasm horizontally from (i, j) in the given direction for <paramref name="steps"/> steps.
	/// </summary>
	public static void ChasmRunnerSideways(ChunkGenContext ctx, int startX, int startY, int direction, int steps)
	{
		double remainingSteps = steps;
		Vector2D pos = new Vector2D
		{
			X = startX,
			Y = startY
		};
		Vector2D vel = new Vector2D
		{
			X = (double)ctx.HashRange(startX * 1000 + startY, 5505, 10, 21) * 0.1 * (double)direction,
			Y = (double)ctx.HashRange(startX * 1000 + startY, 5506, -10, 10) * 0.01
		};
		double radius = ctx.HashRange(startX * 1000 + startY, 5507, 0, 5) + 7;
		int stepIdx = 0;
		while (radius > 0.0)
		{
			stepIdx++;
			if (remainingSteps > 0.0)
			{
				radius += ctx.HashRange(stepIdx, 5508, 0, 3);
				radius -= ctx.HashRange(stepIdx, 5509, 0, 3);
				radius = Math.Clamp(radius, 7.0, 20.0);
				if (remainingSteps == 1.0 && radius < 10.0)
				{
					radius = 10.0;
				}
			}
			else
			{
				radius -= (double)ctx.HashRange(stepIdx, 5510, 0, 4);
			}
			if (pos.Y > Main.rockLayer && remainingSteps > 0.0)
			{
				remainingSteps = 0.0;
			}
			remainingSteps -= 1.0;

			// Hollow out the chasm interior
			int xMin = Math.Max(0, (int)(pos.X - radius * 0.5));
			int xMax = Math.Min(Main.maxTilesX - 1, (int)(pos.X + radius * 0.5));
			int yMin = Math.Max(0, (int)(pos.Y - radius * 0.5));
			int yMax = Math.Min(Main.maxTilesY, (int)(pos.Y + radius * 0.5));
			for (int tx = xMin; tx < xMax; tx++)
			{
				for (int ty = yMin; ty < yMax; ty++)
				{
					double dist = Math.Abs((double)tx - pos.X) + Math.Abs((double)ty - pos.Y);
					double threshold = radius * 0.5 * (1.0 + (double)ctx.HashRange(tx * 100 + ty, 5511, -10, 11) * 0.015);
					if (dist < threshold
						&& Main.tile[tx, ty].TileType != TileID.ShadowOrbs && Main.tile[tx, ty].TileType != TileID.Mud)
					{
						Tile t = Main.tile[tx, ty];
						t.HasTile = false;
						Main.tile[tx, ty] = t;
					}
				}
			}

			// Advance position and update velocity
			pos += vel;
			vel.Y += (double)ctx.HashRange(stepIdx, 5512, -10, 10) * 0.1;
			if (pos.Y < (double)(startY - 20))
			{
				vel.Y += (double)ctx.HashRange(stepIdx, 5513, 0, 20) * 0.01;
			}
			if (pos.Y > (double)(startY + 20))
			{
				vel.Y -= (double)ctx.HashRange(stepIdx, 5514, 0, 20) * 0.01;
			}
			vel.Y = Math.Clamp(vel.Y, -0.5, 0.5);
			vel.X += (double)ctx.HashRange(stepIdx, 5515, -10, 11) * 0.01;
			switch (direction)
			{
			case -1:
				vel.X = Math.Clamp(vel.X, -2.0, -0.5);
				break;
			case 1:
				vel.X = Math.Clamp(vel.X, 0.5, 2.0);
				break;
			}

			// Fill ebonstone around the chasm
			xMin = Math.Max(1, (int)(pos.X - radius * 1.1));
			xMax = Math.Min(Main.maxTilesX - 1, (int)(pos.X + radius * 1.1));
			yMin = Math.Max(0, (int)(pos.Y - radius * 1.1));
			yMax = Math.Min(Main.maxTilesY, (int)(pos.Y + radius * 1.1));
			for (int tx = xMin; tx < xMax; tx++)
			{
				for (int ty = yMin; ty < yMax; ty++)
				{
					double dist = Math.Abs((double)tx - pos.X) + Math.Abs((double)ty - pos.Y);
					double threshold = radius * 1.1 * (1.0 + (double)ctx.HashRange(tx * 100 + ty, 5516, -10, 11) * 0.015);
					if (dist < threshold
						&& Main.tile[tx, ty].WallType != WallID.EbonstoneUnsafe)
					{
						var tile = Main.tile[tx, ty];
						// Vanilla: first conditionally sets active (for non-ebonstone above depth),
						// then unconditionally sets active — matching decompiled behavior
						if (tile.TileType != TileID.Ebonstone && ty > startY + ctx.HashRange(tx * 100 + ty, 5517, 3, 20))
						{
							tile.HasTile = true;
						}
						tile.HasTile = true;
						if (tile.TileType != TileID.ShadowOrbs && tile.TileType != TileID.Mud)
						{
							tile.TileType = TileID.Ebonstone;
						}
						if (tile.WallType == WallID.DirtUnsafe)
						{
							tile.WallType = WallID.None;
						}
					}
				}
			}

			// Place ebonstone walls
			for (int tx = xMin; tx < xMax; tx++)
			{
				for (int ty = yMin; ty < yMax; ty++)
				{
					double dist = Math.Abs((double)tx - pos.X) + Math.Abs((double)ty - pos.Y);
					double threshold = radius * 1.1 * (1.0 + (double)ctx.HashRange(tx * 100 + ty, 5518, -10, 11) * 0.015);
					if (dist < threshold
						&& Main.tile[tx, ty].WallType != WallID.EbonstoneUnsafe)
					{
						var tile = Main.tile[tx, ty];
						if (tile.TileType != TileID.ShadowOrbs && tile.TileType != TileID.Mud)
						{
							tile.TileType = TileID.Ebonstone;
						}
						tile.HasTile = true;
						PlaceWall(tx, ty, WallID.EbonstoneUnsafe, mute: true);
					}
				}
			}
		}
		// Chance to place a demonite vein at the chasm terminus
		if (ctx.HashRange(startX * 100 + startY + stepIdx, 5519, 0, 3) == 0)
		{
			int demoniteX = (int)pos.X;
			int demoniteY = (int)pos.Y;
			// Scan downward to find the first solid tile for demonite placement
			while (demoniteY < Main.maxTilesY - 1 && !Main.tile[demoniteX, demoniteY].HasTile)
			{
				demoniteY++;
			}
			if (demoniteY < Main.maxTilesY - 1)
			{
				TileRunner(ctx, demoniteX, demoniteY, ctx.HashRange(demoniteX * 100 + demoniteY, 5520, 2, 6), ctx.HashRange(demoniteX * 100 + demoniteY, 5521, 3, 7), TileID.Demonite);
			}
		}
	}

	/// <summary>
	/// Chunk-aware equivalent of <c>WorldGen.ChasmRunner</c>.
	/// Runs a chasm vertically downward from (i, j) for <paramref name="steps"/> steps.
	/// When <paramref name="makeOrb"/> is true, places a Shadow Orb at the end; otherwise places a Demon Altar.
	/// </summary>
	public static void ChasmRunner(ChunkGenContext ctx, int i, int j, int steps, bool makeOrb = false)
	{
		bool flag = false;
		bool flag2 = false;
		bool flag3 = false;
		if (!makeOrb)
		{
			flag2 = true;
		}
		double num = steps;
		Vector2D val = new Vector2D
		{
			X = i,
			Y = j
		};
		Vector2D val2 = new Vector2D
		{
			X = (double)ctx.HashRange(i * 1000 + j, 5525, -10, 11) * 0.1,
			Y = (double)ctx.HashRange(i * 1000 + j, 5526, 0, 11) * 0.2 + 0.5
		};
		int num2 = 5;
		double num3 = ctx.HashRange(i * 1000 + j, 5527, 0, 5) + 7;
		int stepIdx = 0;
		while (num3 > 0.0)
		{
			stepIdx++;
			if (num > 0.0)
			{
				num3 += (double)ctx.HashRange(stepIdx, 5528, 0, 3);
				num3 -= (double)ctx.HashRange(stepIdx, 5529, 0, 3);
				if (num3 < 7.0) num3 = 7.0;
				if (num3 > 20.0) num3 = 20.0;
				if (num == 1.0 && num3 < 10.0) num3 = 10.0;
			}
			else if (val.Y > Main.worldSurface + 45.0)
			{
				num3 -= (double)ctx.HashRange(stepIdx, 5530, 0, 4);
			}
			if (val.Y > Main.rockLayer && num > 0.0)
			{
				num = 0.0;
			}
			num -= 1.0;
			if (!flag && val.Y > Main.worldSurface + 20.0)
			{
				flag = true;
				ChasmRunnerSideways(ctx, (int)val.X, (int)val.Y, -1, ctx.HashRange(stepIdx, 5531, 20, 40));
				ChasmRunnerSideways(ctx, (int)val.X, (int)val.Y, 1, ctx.HashRange(stepIdx, 5532, 20, 40));
			}
			int num4;
			int num5;
			int num6;
			int num7;
			if (num > (double)num2)
			{
				num4 = (int)(val.X - num3 * 0.5);
				num5 = (int)(val.X + num3 * 0.5);
				num6 = (int)(val.Y - num3 * 0.5);
				num7 = (int)(val.Y + num3 * 0.5);
				if (num4 < 0) num4 = 0;
				if (num5 > Main.maxTilesX - 1) num5 = Main.maxTilesX - 1;
				if (num6 < 0) num6 = 0;
				if (num7 > Main.maxTilesY) num7 = Main.maxTilesY;
				for (int k = num4; k < num5; k++)
				{
					for (int l = num6; l < num7; l++)
					{
						if (Math.Abs((double)k - val.X) + Math.Abs((double)l - val.Y) < num3 * 0.5 * (1.0 + (double)ctx.HashRange(k * 100 + l, 5533, -10, 11) * 0.015)
							&& Main.tile[k, l].TileType != TileID.ShadowOrbs && Main.tile[k, l].TileType != TileID.Mud)
						{
							var t = Main.tile[k, l];
						t.HasTile = false;
						}
					}
				}
			}
			if (num <= 2.0 && val.Y < Main.worldSurface + 45.0)
			{
				num = 2.0;
			}
			if (num <= 0.0)
			{
				if (!flag2)
				{
					flag2 = true;
					AddShadowOrb((int)val.X, (int)val.Y);
				}
				else if (!flag3)
				{
					flag3 = false;
					bool flag4 = false;
					int num8 = 0;
					while (!flag4)
					{
						num8++;
						int num9 = ctx.HashRange(num8, 5534, (int)val.X - 25, (int)val.X + 25);
						int num10 = ctx.HashRange(num8, 5535, (int)val.Y - 50, (int)val.Y);
						if (num9 < 5) num9 = 5;
						if (num9 > Main.maxTilesX - 5) num9 = Main.maxTilesX - 5;
						if (num10 < 5) num10 = 5;
						if (num10 > Main.maxTilesY - 5) num10 = Main.maxTilesY - 5;
						if ((double)num10 > Main.worldSurface)
						{
							if (!IsTileNearby(num9, num10, 26, 3))
							{
								Place3x2(ctx, num9, num10, TileID.DemonAltar, 1);
							}
							if (Main.tile[num9, num10].TileType == TileID.DemonAltar)
							{
								flag4 = true;
								continue;
							}
							if (num8 >= 10000)
							{
								flag4 = true;
							}
						}
						else
						{
							flag4 = true;
						}
					}
				}
			}
			val += val2;
			val2.X += (double)ctx.HashRange(stepIdx, 5536, -10, 11) * 0.01;
			if (val2.X > 0.3) val2.X = 0.3;
			if (val2.X < -0.3) val2.X = -0.3;
			num4 = (int)(val.X - num3 * 1.1);
			num5 = (int)(val.X + num3 * 1.1);
			num6 = (int)(val.Y - num3 * 1.1);
			num7 = (int)(val.Y + num3 * 1.1);
			if (num4 < 1) num4 = 1;
			if (num5 > Main.maxTilesX - 1) num5 = Main.maxTilesX - 1;
			if (num6 < 0) num6 = 0;
			if (num7 > Main.maxTilesY) num7 = Main.maxTilesY;
			for (int m = num4; m < num5; m++)
			{
				for (int n = num6; n < num7; n++)
				{
					if (Math.Abs((double)m - val.X) + Math.Abs((double)n - val.Y) < num3 * 1.1 * (1.0 + (double)ctx.HashRange(m * 100 + n, 5537, -10, 11) * 0.015))
					{
						var t = Main.tile[m, n];
						if (t.TileType != TileID.Ebonstone && n > j + ctx.HashRange(m * 100 + n, 5538, 3, 20))
						{
							t.HasTile = true;
						}
						if (steps <= num2)
						{
							t.HasTile = true;
						}
						if (t.TileType != TileID.ShadowOrbs)
						{
							t.TileType = TileID.Ebonstone;
						}
					}
				}
			}
			for (int num11 = num4; num11 < num5; num11++)
			{
				for (int num12 = num6; num12 < num7; num12++)
				{
					if (Math.Abs((double)num11 - val.X) + Math.Abs((double)num12 - val.Y) < num3 * 1.1 * (1.0 + (double)ctx.HashRange(num11 * 100 + num12, 5539, -10, 11) * 0.015))
					{
						var t = Main.tile[num11, num12];
						if (t.TileType != TileID.ShadowOrbs)
						{
							t.TileType = TileID.Ebonstone;
						}
						if (steps <= num2)
						{
							t.HasTile = true;
						}
						if (num12 > j + ctx.HashRange(num11 * 100 + num12, 5540, 3, 20))
						{
							t.WallType = WallID.EbonstoneUnsafe;
						}
					}
				}
			}
		}
	}

	/// <summary>
	/// Infinite-world version of GraniteBiome.Place.
	/// Replicates vanilla granite cave generation with bounds checking for the finite active window.
	/// </summary>
	public static bool PlaceGraniteBiome(ChunkGenContext ctx, Point origin)
	{
		// 原版 GraniteBiome.Place 的无限世界改造版本
		// 原版使用 200x200 岩浆模拟 + ±50 lava 检查，需要 150 格边距
		const int MagmaSize = 200;
		const int Margin = 150;
		if (origin.X < Margin || origin.X >= Main.maxTilesX - Margin ||
			origin.Y < Margin || origin.Y >= Main.maxTilesY - Margin)
		{
			return false;
		}
		if (Main.tile[origin.X, origin.Y].HasTile)
		{
			return false;
		}

		// BuildMagmaMap
		double[,] pressureMap = new double[MagmaSize, MagmaSize];
		double[,] resistanceMap = new double[MagmaSize, MagmaSize];
		bool[,] activeMap = new bool[MagmaSize, MagmaSize];
		double[,] targetPressure = new double[MagmaSize, MagmaSize];
		double[,] targetResistance = new double[MagmaSize, MagmaSize];
		bool[,] targetActive = new bool[MagmaSize, MagmaSize];

		Point tileOrigin = new Point(origin.X - MagmaSize / 2, origin.Y - MagmaSize / 2);

		for (int i = 0; i < MagmaSize; i++)
		{
			for (int j = 0; j < MagmaSize; j++)
			{
				int tx = i + tileOrigin.X;
				int ty = j + tileOrigin.Y;
				bool solid = WorldGen.SolidTile(tx, ty);
				resistanceMap[i, j] = solid ? 4.0 : 1.0;
				activeMap[i, j] = false;
				targetPressure[i, j] = 0.0;
				targetResistance[i, j] = resistanceMap[i, j];
				targetActive[i, j] = false;
			}
		}

		// SimulatePressure
		int num = MagmaSize / 2;
		int num2 = MagmaSize / 2;
		int num3 = num;
		int num4 = num3;
		int num5 = num2;
		int num6 = num5;

		Vector2D[] normalisedVectors = new Vector2D[9];
		normalisedVectors[0] = Vector2D.Normalize(new Vector2D(-1f, -1f));
		normalisedVectors[1] = Vector2D.Normalize(new Vector2D(-1f, 0f));
		normalisedVectors[2] = Vector2D.Normalize(new Vector2D(-1f, 1f));
		normalisedVectors[3] = Vector2D.Normalize(new Vector2D(0f, -1f));
		normalisedVectors[4] = new Vector2D(0f, 0f);
		normalisedVectors[5] = Vector2D.Normalize(new Vector2D(0f, 1f));
		normalisedVectors[6] = Vector2D.Normalize(new Vector2D(1f, -1f));
		normalisedVectors[7] = Vector2D.Normalize(new Vector2D(1f, 0f));
		normalisedVectors[8] = Vector2D.Normalize(new Vector2D(1f, 1f));

		for (int iter = 0; iter < 300; iter++)
		{
			for (int j = num3; j <= num4; j++)
			{
				for (int k = num5; k <= num6; k++)
				{
					if (!activeMap[j, k]) continue;
					double pressure = pressureMap[j, k];
					double resist = resistanceMap[j, k];
					double num7 = 0.0;
					Vector2D val = Vector2D.Zero;
					for (int l = -1; l <= 1; l++)
					{
						for (int m = -1; m <= 1; m++)
						{
							if (l == 0 && m == 0) continue;
							Vector2D val2 = normalisedVectors[(l + 1) * 3 + (m + 1)];
							double pressure2 = pressureMap[j + l, k + m];
							bool isActive2 = activeMap[j + l, k + m];
							if (pressure > 0.01 && !isActive2)
							{
								if (l == -1) num3 = Utils.Clamp(j + l, 1, num3);
								else num4 = Utils.Clamp(j + l, num4, MagmaSize - 2);
								if (m == -1) num5 = Utils.Clamp(k + m, 1, num5);
								else num6 = Utils.Clamp(k + m, num6, MagmaSize - 2);
								targetActive[j + l, k + m] = true;
							}
							num7 += pressure2;
							val += pressure2 * val2;
						}
					}
					num7 /= 8.0;
					if (num7 > resist)
					{
						double num8 = val.Length() / 8.0;
						double val3 = Math.Max(num7 - num8 - pressure, 0.0) + num8 + pressure * 0.875 - resist;
						val3 = Math.Max(0.0, val3);
						targetPressure[j, k] = val3;
						targetResistance[j, k] = Math.Max(0.0, resist - val3 * 0.02);
						targetActive[j, k] = true;
					}
				}
			}
			if (iter < 2)
			{
				targetPressure[num, num2] = 25.0;
				targetActive[num, num2] = true;
			}
			// Swap
			var tmpP = pressureMap; pressureMap = targetPressure; targetPressure = tmpP;
			var tmpR = resistanceMap; resistanceMap = targetResistance; targetResistance = tmpR;
			var tmpA = activeMap; activeMap = targetActive; targetActive = tmpA;
			// Copy active state to target for next iteration
			for (int j2 = 0; j2 < MagmaSize; j2++)
				for (int k2 = 0; k2 < MagmaSize; k2++)
				{
					targetPressure[j2, k2] = pressureMap[j2, k2];
					targetResistance[j2, k2] = resistanceMap[j2, k2];
					targetActive[j2, k2] = activeMap[j2, k2];
				}
		}

		// ShouldUseLava
		bool useLava = true;
		if (tileOrigin.Y + num2 <= GenVars.lavaLine - 30)
		{
			useLava = false;
		}
		else
		{
			for (int i = -50; i < 50; i++)
			{
				for (int j = -50; j < 50; j++)
				{
					int cx = tileOrigin.X + num + i;
					int cy = tileOrigin.Y + num2 + j;
					if (cx < 0 || cx >= Main.maxTilesX || cy < 0 || cy >= Main.maxTilesY) continue;
					Tile t = Main.tile[cx, cy];
					if (t.HasTile)
					{
						ushort type = t.TileType;
						if (type == 147 || (uint)(type - 161) <= 2u || type == 200)
						{
							useLava = false;
							break;
						}
					}
				}
				if (!useLava) break;
			}
		}

		// PlaceGranite
		ushort graniteType = 368;
		ushort graniteWall = 180;
		if (drunkWorldGen)
		{
			graniteType = 367;
			graniteWall = 178;
		}

		for (int i = num3; i <= num4; i++)
		{
			for (int j = num5; j <= num6; j++)
			{
				if (!activeMap[i, j]) continue;
				int tx = tileOrigin.X + i;
				int ty = tileOrigin.Y + j;
				if (tx < 0 || tx >= Main.maxTilesX || ty < 0 || ty >= Main.maxTilesY) continue;

				Tile tile = Main.tile[tx, ty];
				double num2v = Math.Sin((double)ty * 0.4) * 0.7 + 1.2;
				double num3v = 0.2 + 0.5 / Math.Sqrt(Math.Max(0.0, pressureMap[i, j] - resistanceMap[i, j]));
				if (Math.Max(1.0 - Math.Max(0.0, num2v * num3v), pressureMap[i, j] / 15.0) > 0.35 + (WorldGen.SolidTile(tx, ty) ? 0.0 : 0.5))
				{
					if (TileID.Sets.Ore[tile.TileType])
					{
						tile.ResetToType(tile.TileType);
					}
					else
					{
						tile.ResetToType(graniteType);
					}
					tile.WallType = graniteWall;
				}
				else if (resistanceMap[i, j] < 0.01)
				{
					WorldGen.KillTile(tx, ty);
					tile.WallType = graniteWall;
				}
				if (tile.LiquidAmount > 0 && useLava)
				{
					tile.LiquidType = 1;
				}
			}
		}

		// CleanupTiles
		List<Point16> cleanupList = new List<Point16>();
		for (int i = num3; i <= num4; i++)
		{
			for (int j = num5; j <= num6; j++)
			{
				if (!activeMap[i, j]) continue;
				int tx = tileOrigin.X + i;
				int ty = tileOrigin.Y + j;
				if (tx < 1 || tx >= Main.maxTilesX - 1 || ty < 1 || ty >= Main.maxTilesY - 1) continue;
				if (!WorldGen.SolidTile(tx, ty)) continue;
				int solidCount = 0;
				for (int k = -1; k <= 1; k++)
				{
					for (int l = -1; l <= 1; l++)
					{
						if (WorldGen.SolidTile(tx + k, ty + l))
							solidCount++;
					}
				}
				if (solidCount < 3)
					cleanupList.Add(new Point16(tx, ty));
			}
		}
		foreach (Point16 item in cleanupList)
		{
			WorldGen.KillTile(item.X, item.Y);
			Main.tile[item.X, item.Y].WallType = graniteWall;
		}

		// PlaceDecorations
		FastRandom fastRandom = new FastRandom(Main.ActiveWorldFileData.Seed).WithModifier(65440uL);
		for (int i = num3; i <= num4; i++)
		{
			for (int j = num5; j <= num6; j++)
			{
				if (!activeMap[i, j]) continue;
				int tx = tileOrigin.X + i;
				int ty = tileOrigin.Y + j;
				if (tx < 1 || tx >= Main.maxTilesX - 1 || ty < 1 || ty >= Main.maxTilesY - 1) continue;

				WorldGen.TileFrame(tx, ty);
				WorldGen.SquareWallFrame(tx, ty);
				FastRandom fastRandom2 = fastRandom.WithModifier(tx, ty);
				if (fastRandom2.Next(8) == 0 && Main.tile[tx, ty].HasTile)
				{
					if (!Main.tile[tx, ty + 1].HasTile)
						WorldGen.PlaceUncheckedStalactite(tx, ty + 1, fastRandom2.Next(2) == 0, fastRandom2.Next(3), false);
					if (!Main.tile[tx, ty - 1].HasTile)
						WorldGen.PlaceUncheckedStalactite(tx, ty - 1, fastRandom2.Next(2) == 0, fastRandom2.Next(3), false);
				}
				if (fastRandom2.Next(2) == 0)
				{
					Tile.SmoothSlope(tx, ty);
				}
			}
		}

		return true;
	}

	/// <summary>
	/// Infinite-world version of GraniteBiome.CanPlace.
	/// </summary>
	public static bool GraniteCanPlace(Point origin)
	{
		if (WorldGen.BiomeTileCheck(origin.X, origin.Y))
			return false;
		return !Main.tile[origin.X, origin.Y].HasTile;
	}

	/// <summary>
	/// Infinite-world version of MarbleBiome.Place.
	/// Replicates vanilla marble cave generation with bounds checking for the finite active window.
	/// </summary>
	public static bool PlaceMarbleBiome(ChunkGenContext ctx, Point origin)
	{
		// 原版 MarbleBiome.Place 的无限世界改造版本
		// Marble biome 最大约 150x60 tiles (50 slabs * 3 scale), 需要 80 格边距
		const int Margin = 80;
		if (origin.X < Margin || origin.X >= Main.maxTilesX - Margin ||
			origin.Y < Margin || origin.Y >= Main.maxTilesY - Margin)
		{
			return false;
		}
		if (WorldGen.BiomeTileCheck(origin.X, origin.Y))
		{
			return false;
		}

		// 原版 MarbleBiome 内部使用 Slab 结构和 genRand，这里用 HashRange 替代随机
		// Slab 尺寸：num (80-150)/3 x num2 (40-60)/3
		int num = ctx.HashRange(origin.X * 100 + origin.Y, 5550, 80 / 3, 150 / 3);
		int num2 = ctx.HashRange(origin.X * 100 + origin.Y, 5551, 40 / 3, 60 / 3);
		int num3 = (num2 * 3 - ctx.HashRange(origin.X * 100 + origin.Y, 5552, 20, 30)) / 3;

		origin.X -= num * 3 / 2;
		origin.Y -= num2 * 3 / 2;

		// 再次检查偏移后的边界
		if (origin.X < 1 || origin.X + num * 3 + 2 >= Main.maxTilesX - 1 ||
			origin.Y < 1 || origin.Y + num2 * 3 + 2 >= Main.maxTilesY - 1)
		{
			return false;
		}

		// Slab states
		bool[,] slabSolid = new bool[num + 2, num2 + 2];
		bool[,] slabWall = new bool[num + 2, num2 + 2];

		for (int i = -1; i < num + 1; i++)
		{
			double num4 = (double)(i - num / 2) / (double)num + 0.5;
			int num5 = (int)((0.5 - Math.Abs(num4 - 0.5)) * 5.0) - 2;
			for (int j = -1; j < num2 + 1; j++)
			{
				bool hasWall = true;
				bool flag = false;
				bool flag2 = IsGroupSolid(i * 3 + origin.X, j * 3 + origin.Y, 3);
				int num6 = Math.Abs(j - num2 / 2) - num3 / 4 + num5;
				if (num6 > 3)
				{
					flag = flag2;
					hasWall = false;
				}
				else if (num6 > 0)
				{
					flag = j - num2 / 2 > 0 || flag2;
					hasWall = j - num2 / 2 < 0 || num6 <= 2;
				}
				else if (num6 == 0)
				{
					flag = ctx.HashRange(origin.X * 100 + i * 10 + j, 5553, 0, 1) == 0 && (j - num2 / 2 > 0 || flag2);
				}
				if (Math.Abs(num4 - 0.5) > 0.35 + ctx.HashRange(origin.X * 100 + i * 10 + j, 5554, 0, 1000) / 10000.0 && !flag2)
				{
					hasWall = false;
					flag = false;
				}
				slabSolid[i + 1, j + 1] = flag;
				slabWall[i + 1, j + 1] = hasWall;
			}
		}

		// SmoothSlope
		for (int k = 0; k < num; k++)
		{
			for (int l = 0; l < num2; l++)
			{
				int si = k + 1;
				int sj = l + 1;
				if (!slabSolid[si, sj]) continue;
				bool top = slabSolid[si, sj - 1];
				bool bottom = slabSolid[si, sj + 1];
				bool left = slabSolid[si - 1, sj];
				bool right = slabSolid[si + 1, sj];
				// 简化：保留 solid 状态，不做斜面细分（原版斜面在 PlaceSlab 中处理）
			}
		}

		// Place slabs
		ushort marbleType = 367;
		ushort marbleWall = 178;
		if (drunkWorldGen)
		{
			marbleType = 368;
			marbleWall = 180;
		}

		int num7 = num / 2;
		int num8 = num2 / 2;
		int num9 = (num8 + 1) * (num8 + 1);
		double num11 = 0.0;
		double value = ctx.HashRange(origin.X * 100, 5555, 0, 10000) / 5000.0 - 1.0;
		double num10 = ctx.HashRange(origin.X * 100, 5556, 0, 10000) / 5000.0 - 1.0;
		double value2 = ctx.HashRange(origin.X * 100, 5557, 0, 10000) / 5000.0 - 1.0;

		for (int m = 0; m <= num; m++)
		{
			double num12 = (double)num8 / (double)num7 * (double)(m - num7);
			int num13 = Math.Min(num8, (int)Math.Sqrt(Math.Max(0.0, (double)num9 - num12 * num12)));
			num11 = ((m >= num / 2) ? (num11 + Utils.Lerp(num10, value2, (double)m / (double)(num / 2) - 1.0)) : (num11 + Utils.Lerp(value, num10, (double)m / (double)(num / 2))));

			for (int n = num8 - num13; n <= num8 + num13; n++)
			{
				bool solid = slabSolid[m + 1, n + 1];
				bool hasWall = slabWall[m + 1, n + 1];
				int slabOriginX = m * 3 + origin.X;
				int slabOriginY = n * 3 + origin.Y + (int)num11;

				// PlaceSlab 简化版：3x3 区域
				for (int sx = 0; sx < 3; sx++)
				{
					for (int sy = 0; sy < 3; sy++)
					{
						int tx = slabOriginX + sx;
						int ty = slabOriginY + sy;
						if (tx < 0 || tx >= Main.maxTilesX || ty < 0 || ty >= Main.maxTilesY) continue;

						Tile tile = Main.tile[tx, ty];
						if (solid)
						{
							if (TileID.Sets.Ore[tile.TileType])
								tile.ResetToType(tile.TileType);
							else
								tile.ResetToType(marbleType);
						}
						else
						{
							tile.HasTile = false;
						}
						if (hasWall)
						{
							tile.WallType = marbleWall;
						}
						WorldGen.TileFrame(tx, ty);
						WorldGen.SquareWallFrame(tx, ty);
						Tile.SmoothSlope(tx, ty);
					}
				}
			}
		}

		return true;
	}

	/// <summary>
	/// Infinite-world version of MarbleBiome.IsGroupSolid.
	/// </summary>
	private static bool IsGroupSolid(int x, int y, int scale)
	{
		int num = 0;
		for (int i = 0; i < scale; i++)
		{
			for (int j = 0; j < scale; j++)
			{
				if (x + i >= 0 && x + i < Main.maxTilesX && y + j >= 0 && y + j < Main.maxTilesY)
				{
					if (WorldGen.SolidOrSlopedTile(x + i, y + j))
						num++;
				}
			}
		}
		return num > scale / 4 * 3;
	}
}
