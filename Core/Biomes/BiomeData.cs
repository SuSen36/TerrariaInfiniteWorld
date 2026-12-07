using System.Collections.Generic;

namespace TerrariaInfiniteWorld.Core.Biomes;

/// <summary>
/// 群系数据定义。参考 TerraCraft BiomeData + surfaces/*.json。
/// 定义群系的所有可配置属性，全部用 C# 代码定义（不使用 JSON）。
/// 结算时遍历 chunk 中每个 Tile，按群系查表替换。
/// </summary>
public class BiomeData
{
	public BiomeType Type { get; }
	public string Name { get; }

	/// <summary>群系分类：Surface / Underground / Underworld。参考 TerraCraft biomeType。</summary>
	public BiomeCategory Category { get; set; } = BiomeCategory.Surface;

	public double Temperature { get; set; }
	public double Humidity { get; set; }
	public double Continentalness { get; set; }
	public double BaseHeightOffset { get; set; }
	public double TerrainAmplitude { get; set; }
	public double RockLayerDepthOffset { get; set; }
	public int PlateauWeight { get; set; }
	public int HillWeight { get; set; }

	/// <summary>地形类型权重：山谷的相对概率。</summary>
	public int DaleWeight { get; set; } = 20;

	/// <summary>地形类型权重：高山的相对概率。</summary>
	public int MountainWeight { get; set; } = 15;

	/// <summary>地形类型权重：峡谷的相对概率。</summary>
	public int ValleyWeight { get; set; } = 20;

	// --- 图格替换表（对应 Minecraft SurfaceRules，2D 版本）---
	// 从上到下分层：ON_FLOOR → 泥土层 → 岩层顶部（sub-surface）→ 岩层深处
	// 每层有 tile 和 wall 两种替换

	/// <summary>地表最顶层方块替换（ON_FLOOR）。</summary>
	public Dictionary<ushort, ushort> SurfaceTileReplacements { get; } = new();

	/// <summary>水下表地表方块替换（water check + ON_FLOOR）。为空则回退到 SurfaceTileReplacements。</summary>
	public Dictionary<ushort, ushort> UnderwaterSurfaceTileReplacements { get; } = new();

	/// <summary>泥土层方块替换（地表以下、岩层以上）。</summary>
	public Dictionary<ushort, ushort> DirtLayerTileReplacements { get; } = new();

	/// <summary>岩层顶部过渡层厚度（石头深度）。对应 Minecraft stone_depth 阈值。</summary>
	public int SubSurfaceDepth { get; set; } = 5;

	/// <summary>岩层顶部过渡层方块替换（stone_depth &lt; SubSurfaceDepth）。</summary>
	public Dictionary<ushort, ushort> SubSurfaceTileReplacements { get; } = new();

	/// <summary>岩层深处方块替换（stone_depth &gt;= SubSurfaceDepth）。</summary>
	public Dictionary<ushort, ushort> RockLayerTileReplacements { get; } = new();

	/// <summary>
	/// 深层渐变起始深度（从岩层顶部往下多少格开始渐变）。
	/// 对应 Minecraft verticalGradient 的"下层"锚点，2D 版本。
	/// </summary>
	public int DeepGradientStartDepth { get; set; } = 40;

	/// <summary>
	/// 深层渐变结束深度（从岩层顶部往下多少格完成渐变）。
	/// 对应 Minecraft verticalGradient 的"上层"锚点，2D 版本。
	/// </summary>
	public int DeepGradientEndDepth { get; set; } = 80;

	/// <summary>
	/// 深层方块替换（在渐变带内按概率替换，越深概率越高）。
	/// 对应 Minecraft deepslate 垂直渐变思想，2D 版本。
	/// </summary>
	public Dictionary<ushort, ushort> DeepLayerTileReplacements { get; } = new();

	// --- 墙壁替换表 ---
	public Dictionary<ushort, ushort> DirtLayerWallReplacements { get; } = new();
	public Dictionary<ushort, ushort> SubSurfaceWallReplacements { get; } = new();
	public Dictionary<ushort, ushort> RockLayerWallReplacements { get; } = new();

	// --- 地形参数（参考 TerraCraft terrains）---
	public List<BiomeTerrainInfo> Terrains { get; } = new();

	// --- 树木信息（参考 TerraCraft treeInfo: styles + density）---
	public BiomeTreeInfo TreeInfo { get; set; } = new();

	// --- 蘑菇信息（参考 TerraCraft mushroomInfo: styles + density）---
	public BiomeMushroomInfo MushroomInfo { get; set; } = new();

	// --- 建筑信息（参考 TerraCraft buildingInfo: buildingId + density）---
	public List<BiomeBuildingInfo> Buildings { get; } = new();

	// --- 矿物组名（参考 TerraCraft oreGroupName）---
	public string OreGroupName { get; set; } = "default";

	// --- 子群系（参考 TerraCraft subBiomes）---
	public List<BiomeSubBiomeInfo> SubBiomes { get; } = new();

	// --- 液体信息（参考 TerraCraft liquidInfo）---
	public BiomeLiquidInfo LiquidInfo { get; set; } = new();

	// --- 装饰密度（兼容旧字段）---
	public double GrassDensity { get; set; }
	public double FlowerDensity { get; set; }
	public double VineDensity { get; set; }

	// --- 过渡参数 ---
	public BiomeTransitionType TransitionType { get; set; } = BiomeTransitionType.Linear;

	// --- 草地覆盖（参考 TerraCraft grass: 0/1）---
	public bool HasGrassCover { get; set; } = true;

	public BiomeData(BiomeType type, string name)
	{
		Type = type;
		Name = name;
	}
}

/// <summary>群系分类。参考 TerraCraft biomeType 字段。</summary>
public enum BiomeCategory
{
	Surface,
	Underground,
	Underworld,
}

/// <summary>过渡类型枚举。参考 TerraCraft TransitionProxies。</summary>
public enum BiomeTransitionType
{
	Linear,
	Parabola,
	Discrete,
}

/// <summary>
/// 地形修改信息。参考 TerraCraft BiomeTerrain。
/// </summary>
public class BiomeTerrainInfo
{
	public string Name { get; set; } = "FlatTerrain";
	public double Times { get; set; }
	public int Size { get; set; }
	public int Height { get; set; }
}

/// <summary>
/// 树木信息。参考 TerraCraft BiomeTreeInfo (styles + density)。
/// styles: 树干方块 ID 列表（如 oak, birch, jungle 等）。
/// density: 生成密度 [0, 1]。
/// </summary>
public class BiomeTreeInfo
{
	public List<ushort> Styles { get; } = new();
	public double Density { get; set; }
}

/// <summary>
/// 蘑菇信息。参考 TerraCraft BiomeMushroomInfo (styles + density)。
/// capStyles: 蘑菇帽方块 ID 列表。
/// stemStyle: 蘑菇柄方块 ID。
/// density: 生成密度 [0, 1]。
/// </summary>
public class BiomeMushroomInfo
{
	public List<ushort> CapStyles { get; } = new();
	public ushort StemStyle { get; set; }
	public double Density { get; set; }
}

/// <summary>
/// 建筑信息。参考 TerraCraft buildingInfo。
/// 每个 BiomeBuildingInfo 描述一种建筑及其在该群系中的生成参数。
/// </summary>
public class BiomeBuildingInfo
{
	/// <summary>建筑类型标识（对应 StructureType 枚举）。</summary>
	public StructureType StructureType { get; set; }

	/// <summary>生成密度（参考 TerraCraft density）。</summary>
	public double Density { get; set; }

	/// <summary>是否修正到地表线（参考 TerraCraft fixSurfaceLine）。</summary>
	public bool FixSurfaceLine { get; set; } = true;

	/// <summary>建筑在 chunk 内的 X 起始范围（局部坐标）。</summary>
	public int GenBeginX { get; set; }

	/// <summary>建筑在 chunk 内的 X 结束范围（局部坐标）。</summary>
	public int GenEndX { get; set; } = 200;
}

/// <summary>
/// 子群系信息。参考 TerraCraft subBiomes。
/// 在主群系内嵌入子群系区域（如丛林内的沙漠、雪地内的冰窟等）。
/// </summary>
public class BiomeSubBiomeInfo
{
	/// <summary>子群系类型。</summary>
	public BiomeType BiomeType { get; set; }

	/// <summary>最小宽度。</summary>
	public int MinSize { get; set; } = 100;

	/// <summary>最大宽度。</summary>
	public int MaxSize { get; set; } = 300;

	/// <summary>子群系 X 起始范围（局部坐标）。</summary>
	public int MinX { get; set; }

	/// <summary>子群系 X 结束范围（局部坐标）。</summary>
	public int MaxX { get; set; } = 200;

	/// <summary>最大深度（从地表向下）。</summary>
	public int Depth { get; set; } = 150;
}

/// <summary>
/// 液体信息。参考 TerraCraft liquidInfo。
/// </summary>
public class BiomeLiquidInfo
{
	/// <summary>液体类型：0=无, 1=水, 2=岩浆, 3=蜂蜜。</summary>
	public int LiquidType { get; set; }

	/// <summary>液体池最大深度。</summary>
	public int MaxDepth { get; set; } = 500;
}

/// <summary>
/// 自然结构类型枚举。对应原版 Terraria 的各类自然生成结构。
/// 参考 TerraCraft buildings/ 目录下的 20 个建筑模板。
/// </summary>
public enum StructureType
{
	// --- 地表结构 ---
	MiniHouse,
	Pyramid,
	LivingTree,
	FloatingIsland,
	FloatingIslandHouse,
	AuroraPalace,
	MonumentOcean,

	// --- 地下结构 ---
	Dungeon,
	JungleTemple,
	Hives,
	Mineshaft,
	SpiderCave,
	GemCave,
	HeartCrystal,
	Fossils,
	CabinOak,
	CabinDarkOak,
	CabinJungle,
	CabinSpruce,
	CabinStone,
	CabinTainted,
	CabinDesert,

	// --- 地狱结构 ---
	NetherFortress,
	Hellforge,

	// --- 微型结构 ---
	TrapDart,
	TrapBoulder,
	Statue,
	AltarDemon,
	AltarCrimson,
	ChestBuried,
	ChestSurface,
	ChestWater,
	ChestJungle,
}