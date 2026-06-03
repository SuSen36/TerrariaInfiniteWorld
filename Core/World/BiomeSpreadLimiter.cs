using Terraria.ID;

namespace TerrariaInfiniteWorld.Core.World;

/// <summary>
/// 生物群系蔓延限制器。在确定性生成模式下，蔓延不受限制。
/// 保留 IsSpreadingSourceTile 静态方法供 HardUpdateWorld detour 使用。
/// </summary>
public sealed class BiomeSpreadLimiter
{
	public static bool IsSpreadingSourceTile(int tileType)
	{
		return tileType is
			TileID.CorruptGrass or TileID.Ebonstone or TileID.CorruptThorns or TileID.Ebonsand or
			TileID.CorruptIce or TileID.CorruptHardenedSand or TileID.CorruptSandstone or
			TileID.CorruptJungleGrass or
			TileID.CrimsonGrass or TileID.FleshIce or TileID.CrimsonPlants or TileID.Crimstone or
			TileID.CrimsonVines or TileID.Crimsand or TileID.CrimsonThorns or
			TileID.CrimsonHardenedSand or TileID.CrimsonSandstone or TileID.CrimsonJungleGrass or
			TileID.HallowedGrass or TileID.HallowedPlants or TileID.HallowedPlants2 or
			TileID.HallowedVines or TileID.Pearlsand or TileID.Pearlstone or
			TileID.HallowedIce or TileID.HallowSandstone or TileID.HallowHardenedSand or
			TileID.GolfGrassHallowed;
	}
}
