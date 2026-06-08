using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

/// <summary>
/// 区块生成 Pass 基类。参考原版 WorldGen.AddGenPasses 设计。
/// 每个 Pass 接收 ChunkGenContext，独立执行一段生成逻辑。
///
/// 层级体系：
///   ChunkGenPass          — 顶层基类
///     BiomePass           — 群系类 Pass（标记/替换/修饰群系区域）
///     StructurePass       — 结构类 Pass（放置建筑/地牢/神庙等）
///     其他具体 Pass       — 地形/洞穴/矿石/液体/装饰等
/// </summary>
public abstract class ChunkGenPass
{
	public string Name { get; }
	public double Weight { get; }

	protected ChunkGenPass(string name, double weight = 1.0)
	{
		Name = name;
		Weight = weight;
	}

	public abstract void Apply(ChunkGenContext ctx);
}

/// <summary>
/// 群系类 Pass 基类。用于所有与群系标记、替换、修饰相关的 Pass。
/// 例如：IceBiomePass, JunglePass, DesertPass, CorruptionPass 等。
///
/// 群系 Pass 的职责：
///   - 标记群系区域（写入 BiomeMap）
///   - 替换群系内的图格/墙壁（查 BiomeData 替换表）
///   - 修改群系地形（通过 BiomeData.Terrains 修改 SurfaceY）
///   - 生成群系特有装饰（树/蘑菇/草等，由对应装饰 Pass 处理）
///
/// 参考 SRC/1.4.4.9/Terraria/WorldGen.cs 中的群系相关 AddGenerationPass：
///   "Generate Ice Biome", "Grass", "JunglePass", "Full Desert",
///   "Mushroom Patches", "Marble", "Granite", "Corruption" 等
/// </summary>
public abstract class BiomePass : ChunkGenPass
{
	/// <summary>此 Pass 处理的群系类型。</summary>
	public BiomeType BiomeType { get; }

	protected BiomePass(string name, BiomeType biomeType, double weight = 1.0)
		: base(name, weight)
	{
		BiomeType = biomeType;
	}
}

/// <summary>
/// 结构类 Pass 基类。用于所有自然结构/建筑的放置。
/// 例如：PyramidPass, DungeonPass, JungleTemplePass, HivesPass 等。
///
/// 结构 Pass 的职责：
///   - 确定结构位置（基于确定性哈希，参考 TerraCraft GetRandomAreas）
///   - 检查放置条件（空间/群系/深度）
///   - 放置结构图格（直接写入 ChunkData）
///   - 标记已占用区域（防止后续 Pass 覆盖）
///
/// 参考 SRC/1.4.4.9/Terraria/WorldGen.cs 中的结构相关 AddGenerationPass：
///   "Pyramids", "Dungeon", "Jungle Temple", "Hives",
///   "Floating Islands", "Living Trees", "Spider Caves",
///   "Gem Caves", "Statues", "Traps" 等
///
/// 参考 TerraCraft ChunkGenerator:generateBuildings：
///   - pendingBuildingList 按大小降序排列
///   - 大建筑优先放置
///   - CreateBuilding 放置后 ApplyBuildings 批量写入
/// </summary>
public abstract class StructurePass : ChunkGenPass
{
	/// <summary>此 Pass 处理的结构类型。</summary>
	public StructureType StructureType { get; }

	/// <summary>结构的优先级（越大越先放置，参考 TerraCraft sizeAsSortKey）。</summary>
	public int Priority { get; }

	protected StructurePass(string name, StructureType structureType, int priority, double weight = 1.0)
		: base(name, weight)
	{
		StructureType = structureType;
		Priority = priority;
	}
}