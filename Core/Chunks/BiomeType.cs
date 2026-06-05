namespace TerrariaInfiniteWorld.Core.Chunks;

/// <summary>
/// chunk 群系类型枚举。用于 <see cref="ChunkGenContext.GetBiome"/> 返回值，
/// 以及模组自定义生成步骤中的群系判断。
/// </summary>
public enum BiomeType
{
	/// <summary>默认森林：Dirt+Grass</summary>
	Forest,
	/// <summary>雪地：Dirt→Snow, Stone→Ice</summary>
	Snow,
	/// <summary>丛林：Dirt→Mud, 表面→JungleGrass</summary>
	Jungle,
	/// <summary>沙漠：表面→Sand, 地下→Sandstone+HardenedSand</summary>
	Desert,
	/// <summary>海滩：完整沙滩，两侧渐变，地下深沙层，水面填充</summary>
	Beach,
	/// <summary>海洋：深水区域，与海滩成对出现</summary>
	Ocean,
	/// <summary>腐化：Grass→CorruptGrass, Stone→Ebonstone</summary>
	Corruption,
	/// <summary>猩红：Grass→CrimsonGrass, Stone→Crimstone</summary>
	Crimson,
	/// <summary>花岗岩：Stone→GraniteBlock（岩石层子群系）</summary>
	Granite,
	/// <summary>大理石：Stone→MarbleBlock（岩石层子群系）</summary>
	Marble
}
