using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework;
using Terraria;

namespace TerrariaInfiniteWorld.Core.Chunks;

/// <summary>
/// Provides zero-overhead access to private/internal Terraria members via UnsafeAccessorAttribute.
/// All UnsafeAccessor declarations are centralized here so that WorldGenHelper and other classes
/// can access these members through typed properties/methods without reflection overhead.
/// </summary>
public static unsafe class TerrariaAccess
{
	// ---- WorldGen private static fields ----

	[UnsafeAccessor(UnsafeAccessorKind.StaticField, Name = "growGrassUnderground")]
	private static extern ref bool GetGrowGrassUnderground();

	/// <summary>WorldGen.growGrassUnderground — controls whether SpreadGrass allows underground grass.</summary>
	public static bool GrowGrassUnderground
	{
		get => GetGrowGrassUnderground();
		set => GetGrowGrassUnderground() = value;
	}

	[UnsafeAccessor(UnsafeAccessorKind.StaticField, Name = "heartCount")]
	private static extern ref int GetHeartCount();

	/// <summary>WorldGen.heartCount — tracks the number of placed life crystals during world gen.</summary>
	public static int HeartCount
	{
		get => GetHeartCount();
		set => GetHeartCount() = value;
	}

	[UnsafeAccessor(UnsafeAccessorKind.StaticField, Name = "skipFramingDuringGen")]
	private static extern ref bool GetSkipFramingDuringGen();

	/// <summary>WorldGen.skipFramingDuringGen — skips tile framing during world generation.</summary>
	public static bool SkipFramingDuringGen
	{
		get => GetSkipFramingDuringGen();
		set => GetSkipFramingDuringGen() = value;
	}

	// ---- WorldGen private static methods ----

	[UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "ResetGenerator")]
	public static extern void ResetGenerator();

	[UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "ScanTileColumnAndRemoveClumps")]
	public static extern void ScanTileColumnAndRemoveClumps(int x);

	[UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "TuneOceanDepth")]
	public static extern double TuneOceanDepth(int count, double depth, bool floridaStyle = false);

	[UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "placeTNTBarrel")]
	public static extern bool PlaceTNTBarrel(int x, int y);

	[UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "GetAdjustedFloorPosition")]
	public static extern Point GetAdjustedFloorPosition(int x, int y);

	[UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "MatureTheHerbPlants")]
	public static extern void MatureTheHerbPlants();

	[UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "GrowGlowTulips")]
	public static extern void GrowGlowTulips();

	[UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "FinishNoTraps")]
	public static extern void FinishNoTraps();

	[UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "FinishTenthAnniversaryWorld")]
	public static extern void FinishTenthAnniversaryWorld();

	[UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "FinishDrunkGen")]
	public static extern void FinishDrunkGen();

	[UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "FinishGetGoodWorld")]
	public static extern void FinishGetGoodWorld();

	[UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "FinishRemixWorld")]
	public static extern void FinishRemixWorld();

	[UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "ShimmerCleanUp")]
	public static extern void ShimmerCleanUp();

	[UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "PlaceBamboo")]
	public static extern bool PlaceBamboo(int x, int y);

	[UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "PlantSeaOat")]
	public static extern bool PlantSeaOat(int x, int y);

	[UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "GrowSeaOat")]
	public static extern bool GrowSeaOat(int x, int y);

	[UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "RollRandomSeaShellStyle")]
	public static extern int RollRandomSeaShellStyle();
}