namespace TerrariaInfiniteWorld.Core.Biomes;

/// <summary>
/// 群系类型枚举。对齐原版 Terraria + TerraCraft 的群系分类。
/// 分为三大类：地表群系、地下群系、地狱群系。
/// </summary>
public enum BiomeType
{
	// --- 地表群系 ---
	Forest,
	Snow,
	Jungle,
	Desert,
	Beach,
	Ocean,
	Corruption,
	Crimson,
	Mushroom,
	Dungeon,

	// --- 地下群系 ---
	Granite,
	Marble,

	// --- 地狱群系 ---
	Underworld,

	// --- 硬模式群系（生成时不使用，运行时转换）---
	Hallow,
}