using System;
using Microsoft.Xna.Framework;
using ReLogic.Utilities;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.Utilities;
using Terraria.WorldBuilding;
using TerrariaInfiniteWorld.Core.Chunks;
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

	// ============================================================
	// Original full-world NotTheBees/FinishNotTheBees (kept for non-chunk usage)
	// ============================================================

	public static void NotTheBees()
	{
		int num = Main.maxTilesX / 7;
		if (!notTheBees) return;
		for (int i = 0; i < Main.maxTilesX; i++)
		{
			for (int j = 0; j < Main.maxTilesY - 180; j++)
			{
				if (remixWorldGen && (i < num + genRand.Next(3) || i >= Main.maxTilesX - num - genRand.Next(3) || ((double)j > (Main.worldSurface * 2.0 + Main.rockLayer) / 3.0 + (double)genRand.Next(3) && j < Main.maxTilesY - 350 - genRand.Next(3))))
					continue;
				if (Main.tile[i, j].TileType == TileID.Vines)
					Main.tile[i, j].TileType = TileID.JungleVines;
				if ((WorldGen.SolidOrSlopedTile(i, j) || TileID.Sets.CrackedBricks[Main.tile[i, j].TileType]) && !TileID.Sets.Ore[Main.tile[i, j].TileType] && Main.tile[i, j].TileType != TileID.Silt && Main.tile[i, j].TileType != TileID.ClayBlock)
				{
					if (Main.tile[i, j].TileType == TileID.LivingWood || Main.tile[i, j].TileType == TileID.LivingMahogany)
					{ if (!remixWorldGen) Main.tile[i, j].TileType = TileID.LivingMahogany; }
					else if (Main.tile[i, j].TileType == TileID.LeafBlock || Main.tile[i, j].TileType == TileID.LivingMahoganyLeaves)
					{ if (!remixWorldGen) Main.tile[i, j].TileType = TileID.LivingMahoganyLeaves; }
					else if (Main.tile[i, j].TileType != TileID.SandstoneBrick && Main.tile[i, j].TileType != TileID.CrimsonJungleGrass && Main.tile[i, j].TileType != TileID.CorruptJungleGrass && Main.tile[i, j].TileType != TileID.Cloud && Main.tile[i, j].TileType != TileID.RainCloud && Main.tile[i, j].TileType != TileID.Mudstone && Main.tile[i, j].TileType != TileID.RichMahogany && Main.tile[i, j].TileType != TileID.TinBrick && Main.tile[i, j].TileType != TileID.GoldBrick && Main.tile[i, j].TileType != TileID.IridescentBrick)
					{
						if (Main.tile[i, j].TileType >= TileID.Sapphire && Main.tile[i, j].TileType <= TileID.Diamond)
							Main.tile[i, j].TileType = TileID.CrispyHoneyBlock;
						else if (Main.tile[i, j].TileType != TileID.Ash && Main.tile[i, j].TileType != TileID.HellstoneBrick && Main.tile[i, j].TileType != TileID.ObsidianBrick && Main.tile[i, j].TileType != TileID.HoneyBlock && Main.tile[i, j].TileType != TileID.CrispyHoneyBlock && Main.tile[i, j].TileType != TileID.FossilOre && Main.tile[i, j].TileType != TileID.DesertFossil)
						{
							if (Main.tile[i, j].TileType == TileID.Slush) Main.tile[i, j].TileType = TileID.HoneyBlock;
							else if (Main.tile[i, j].TileType == TileID.Sand) { if (i < beachDistance + genRand.Next(3) || i > Main.maxTilesX - beachDistance - genRand.Next(3)) Main.tile[i, j].TileType = TileID.HoneyBlock; }
							else if ((i <= beachDistance - genRand.Next(3) || i >= Main.maxTilesX - beachDistance + genRand.Next(3) || (Main.tile[i, j].TileType != TileID.HardenedSand && Main.tile[i, j].TileType != TileID.Sandstone)) && Main.tile[i, j].TileType != TileID.ClosedDoor && Main.tile[i, j].TileType != TileID.Crimstone && Main.tile[i, j].TileType != TileID.Ebonstone && Main.tile[i, j].TileType != TileID.Traps && Main.tile[i, j].TileType != TileID.Boulder && Main.tile[i, j].TileType != TileID.Explosives)
							{
								Tile t0 = Main.tile[i, j];
								if (Main.tileDungeon[t0.TileType] || TileID.Sets.CrackedBricks[t0.TileType]) t0.TileColor = PaintID.DeepOrangePaint;
								else if (t0.TileType == TileID.LihzahrdBrick) t0.TileColor = PaintID.DeepYellowPaint;
								else if (Main.tile[i, j].TileType != TileID.Sunplate && Main.tile[i, j].TileType != TileID.MushroomGrass && Main.tile[i, j].TileType != TileID.Spikes && Main.tile[i, j].TileType != TileID.WoodenSpikes)
								{
									if (TileID.Sets.Conversion.Grass[Main.tile[i, j].TileType] || Main.tile[i, j].TileType == TileID.JungleGrass || Main.tile[i, j].TileType == TileID.MushroomGrass)
										Main.tile[i, j].TileType = j > GenVars.lavaLine + genRand.Next(-2, 3) + 2 ? TileID.MushroomGrass : TileID.JungleGrass;
									else if (Main.tile[i, j].TileType == TileID.Dirt || Main.tile[i, j].TileType == TileID.Mud) Main.tile[i, j].TileType = TileID.Mud;
									else if (Main.tile[i, j].TileType != TileID.AshGrass)
									{ if (j > GenVars.lavaLine + genRand.Next(-2, 3) + 2) Main.tile[i, j].TileType = TileID.CrispyHoneyBlock; else if (!remixWorldGen || (double)j > Main.worldSurface + (double)genRand.Next(-1, 2)) Main.tile[i, j].TileType = TileID.Hive; }
								}
							}
						}
					}
				}
				if (Main.tile[i, j].WallType != WallID.MudUnsafe && Main.tile[i, j].WallType != WallID.JungleUnsafe && Main.tile[i, j].WallType != WallID.JungleUnsafe1 && Main.tile[i, j].WallType != WallID.JungleUnsafe2 && Main.tile[i, j].WallType != WallID.JungleUnsafe3 && Main.tile[i, j].WallType != WallID.JungleUnsafe4 && Main.tile[i, j].WallType != WallID.IridescentBrick && Main.tile[i, j].WallType != WallID.MudstoneBrick && Main.tile[i, j].WallType != WallID.RichMaogany && Main.tile[i, j].WallType != WallID.GoldBrick && Main.tile[i, j].WallType != WallID.Glass && Main.tile[i, j].WallType != WallID.DiscWall && Main.tile[i, j].WallType != WallID.Sandstone && Main.tile[i, j].WallType != WallID.HardenedSand && Main.tile[i, j].WallType != WallID.SandstoneBrick && Main.tile[i, j].WallType != WallID.LivingWoodUnsafe)
				{
					Tile t1 = Main.tile[i, j];
					if (t1.WallType == WallID.LihzahrdBrickUnsafe) t1.WallColor = PaintID.DeepYellowPaint;
					else if (Main.wallDungeon[t1.WallType]) t1.WallColor = PaintID.DeepOrangePaint;
					else if (t1.WallType == WallID.GrassUnsafe) Main.tile[i, j].WallType = WallID.JungleUnsafe;
					else if (t1.WallType != WallID.EbonstoneUnsafe && t1.WallType != WallID.CrimstoneUnsafe && t1.WallType != WallID.Cloud && t1.WallType != WallID.SpiderUnsafe && t1.WallType != WallID.HellstoneBrickUnsafe && t1.WallType != WallID.ObsidianBrickUnsafe && t1.WallType > WallID.None && (!remixWorldGen || (double)j > Main.worldSurface + (double)genRand.Next(-1, 2)))
						Main.tile[i, j].WallType = WallID.HiveUnsafe;
				}
				if (Main.tile[i, j].LiquidAmount > 0 && j <= GenVars.lavaLine + 2)
				{
					if ((double)j > Main.rockLayer && (i < beachDistance + 200 || i > Main.maxTilesX - beachDistance - 200)) SetIsLiquidType(Main.tile[i, j], 2, false);
					else if (Main.wallDungeon[Main.tile[i, j].WallType]) SetIsLiquidType(Main.tile[i, j], 2, false);
					else SetIsLiquidType(Main.tile[i, j], 2, true);
				}
			}
		}
	}

	public static void FinishNotTheBees()
	{
		if (!notTheBees) return;
		int num = 0;
		for (int i = 20; (double)i < Main.worldSurface; i++)
		{
			for (int j = 20; j < Main.maxTilesX - 20; j++)
			{
				if (Main.tile[j, i].HasTile && TileID.Sets.Clouds[Main.tile[j, i].TileType])
				{ num = i; break; }
			}
		}
		for (int k = 25; k < Main.maxTilesX - 25; k++)
		{
			for (int l = 25; l < Main.maxTilesY - 25; l++)
			{
				if (Main.tile[k, l].TileType == TileID.Bamboo) WorldGen.TileFrame(k, l);
				int num2 = remixWorldGen ? 10 : 20;
				if (Main.tile[k, l].TileType == TileID.Ebonstone || (remixWorldGen && Main.tile[k, l].TileType == TileID.CorruptGrass && (double)l < Main.worldSurface))
				{
					for (int m = k - num2; m <= k + num2; m++) { for (int n = l - num2; n <= l + num2; n++) { if (Main.tile[m, n].TileType == TileID.JungleGrass) { if (Main.tile[m, n + 1].TileType == TileID.BeeHive) WorldGen.KillTile(m, n + 1); Main.tile[m, n].TileType = TileID.CorruptJungleGrass; if (Main.tile[m, n - 1].TileType == TileID.JunglePlants || Main.tile[m, n - 1].TileType == TileID.JunglePlants2) { Tile t2 = Main.tile[m, n - 1]; t2.HasTile = false; WorldGen.PlaceTile(m, n - 1, 24); } } else if (Main.tile[m, n - 1].TileType == TileID.PlantDetritus || Main.tile[m, n - 1].TileType == TileID.ImmatureHerbs) WorldGen.KillTile(m, n - 1); } }
				}
				else if (Main.tile[k, l].TileType == TileID.Crimstone || (remixWorldGen && Main.tile[k, l].TileType == TileID.CrimsonGrass && (double)l < Main.worldSurface))
				{
					for (int num3 = k - num2; num3 <= k + num2; num3++) { for (int num4 = l - num2; num4 <= l + num2; num4++) { if (Main.tile[num3, num4].TileType == TileID.JungleGrass) { if (Main.tile[num3, num4 + 1].TileType == TileID.BeeHive) WorldGen.KillTile(num3, num4 + 1); Main.tile[num3, num4].TileType = TileID.CrimsonJungleGrass; if (Main.tile[num3, num4 - 1].TileType == TileID.JunglePlants || Main.tile[num3, num4 - 1].TileType == TileID.JunglePlants2) { Tile t3 = Main.tile[num3, num4 - 1]; t3.HasTile = false; WorldGen.PlaceTile(num3, num4 - 1, 201); } else if (Main.tile[num3, num4 - 1].TileType == TileID.PlantDetritus || Main.tile[num3, num4 - 1].TileType == TileID.ImmatureHerbs) WorldGen.KillTile(num3, num4 - 1); } } }
				}
				if (Main.tile[k, l].TileType == TileID.VineFlowers || Main.tile[k, l].TileType == TileID.Vines) Main.tile[k, l].TileType = TileID.JungleVines;
				if (l > GenVars.lavaLine + genRand.Next(-2, 3) + 2) { if (!remixWorldGen) WorldGen.SpreadGrass(k, l, 59, 70); }
				else WorldGen.SpreadGrass(k, l, 59, 60);
				if ((double)l > Main.rockLayer + 20.0 + (double)genRand.Next(-2, 3) && l <= GenVars.lavaLine + 2 - 20 - genRand.Next(-2, 3) && (k < beachDistance + 200 - 20 - genRand.Next(-2, 3) || k > Main.maxTilesX - beachDistance - 200 + 20 + genRand.Next(-2, 3)))
				{
					if (Main.tile[k, l].LiquidAmount > 0) { SetIsLiquidType(Main.tile[k, l], 2, false); SetIsLiquidType(Main.tile[k, l], 1, false); }
					if (Main.tile[k, l].TileType == TileID.Mud) { bool flag = false; for (int num5 = k - 1; num5 <= k + 1; num5++) { for (int num6 = l - 1; num6 <= l + 1; num6++) { if (Main.tile[num5, num6].TileType == TileID.JungleGrass) flag = true; } } if (!flag) { if ((double)l < (Main.rockLayer + (double)GenVars.lavaLine) / 2.0) Main.tile[k, l].TileType = TileID.IceBlock; else Main.tile[k, l].TileType = TileID.SnowBlock; } }
				}
				if (!remixWorldGen) { if ((Main.tile[k, l].TileType == TileID.Copper || Main.tile[k, l].TileType == TileID.Tin || Main.tile[k, l].TileType == TileID.Iron || Main.tile[k, l].TileType == TileID.Lead) && (double)l > ((double)GenVars.lavaLine + Main.rockLayer * 2.0) / 3.0 + (double)genRand.Next(-2, 3) + 2.0) Main.tile[k, l].TileType = TileID.Dirt; }
				else if (!remixWorldGen && (Main.tile[k, l].TileType == TileID.Silt || Main.tile[k, l].TileType == TileID.ClayBlock) && (double)l > ((double)GenVars.lavaLine + Main.rockLayer) / 2.0 + (double)genRand.Next(-2, 3) + 2.0) Main.tile[k, l].TileType = TileID.Stone;
				if (l <= num || (Main.tile[k, l].LiquidAmount != 0 && (Main.tile[k, l].LiquidType == LiquidID.Lava || Main.tile[k, l].LiquidType == LiquidID.Shimmer))) continue;
				if (getGoodWorldGen) { if (genRand.Next(150) == 0) WorldGen.PlaceTile(k, l, 231, mute: true); }
				else if (genRand.Next(25) == 0) WorldGen.PlaceTile(k, l, 231, mute: true);
			}
		}
		for (int num7 = 20; num7 < num; num7++)
		{
			for (int num8 = 20; num8 <= Main.maxTilesX - 20; num8++)
			{
				SetIsLiquidType(Main.tile[num8, num7], 2, false);
				if (Main.tile[num8, num7].TileType == TileID.HoneyDrip) Main.tile[num8, num7].TileType = TileID.WaterDrip;
				if (!remixWorldGen)
				{
					if (Main.tile[num8, num7].TileType == TileID.JungleGrass) { Main.tile[num8, num7].TileType = TileID.Grass; if (genRand.Next(2) == 0) GrowTreeWithSettings(num8, num7, GrowTreeSettings.Profiles.VanityTree_Willow); else GrowTreeWithSettings(num8, num7, GrowTreeSettings.Profiles.VanityTree_Sakura); if (!Main.tile[num8, num7 - 1].HasTile) WorldGen.PlaceTile(num8, num7 - 1, 3); }
					if (Main.tile[num8, num7].TileType == TileID.Mud) Main.tile[num8, num7].TileType = TileID.Dirt;
				}
				else WorldGen.GrowTree(num8, num7);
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

	/// <summary>Chunk-aware WorldGen.ShroomPatch.</summary>
	public static void ShroomPatch(ChunkGenContext ctx, int x, int y)
	{
		if (!IsInChunkX(ctx, x)) return;
		WorldGen.ShroomPatch(x, y);
	}

	/// <summary>Chunk-aware WorldGen.oceanDepths. Returns true if x is outside chunk (treat as ocean).</summary>
	public static bool OceanDepths(ChunkGenContext ctx, int x, int y)
	{
		if (!IsInChunkX(ctx, x)) return true;
		return WorldGen.oceanDepths(x, y);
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
		if (!IsInChunkX(ctx, i)) return false;
		return WorldGen.AddBuriedChest(i, j, contain, notNearOtherChests, style, trySlope, chestTileType);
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
	/// Only scans and settles liquids within the current chunk's X range instead of the entire world width.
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
					SettleWaterAtChunk(ctx, i, num, startX, endX);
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
	/// Identical to vanilla except horizontal spread is clamped to [startX, endX).
	/// </summary>
	private static void SettleWaterAtChunk(ChunkGenContext ctx, int originX, int originY, int startX, int endX)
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
				if (num4 == -1 && probeX < startX)
				{
					flag6 = true;
				}
				else if (num4 == 1 && probeX >= endX)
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
}