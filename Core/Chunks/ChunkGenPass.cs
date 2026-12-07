using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

/// <summary>
/// Pass 主要职责分类。仅用于审计生成职责、规划恢复批次，不用于排序或合并 Pass。
/// 参考 Minecraft 1.20.1 架构文档第 11 节。
/// </summary>
public enum PassCategory
{
	Foundation,
	TerrainShape,
	BiomeMaterial,
	CaveAndCarving,
	StructureAndMacro,
	ResourceAndObject,
	LiquidAndPhysics,
	SurfaceDecoration,
	CleanupAndFraming,
	WorldInitialization
}

/// <summary>
/// Pass 读取范围。标识是否需要邻域 / sidecar / 全局逻辑数据。
/// 仅用于描述，不用于自动准备邻域任务。
/// </summary>
public enum PassReadScope
{
	TargetChunkOnly,
	TargetPlusLocalNeighbor,
	GlobalLogicalWorld,
	GeneratedSidecarData,
	VanillaWorldState
}

/// <summary>
/// Pass 写入范围。标识流式生成的越界写入风险。
/// 仅用于描述，不用于自动允许跨 Chunk 写入。
/// </summary>
public enum PassWriteScope
{
	TargetChunkOnly,
	ClippedFromSourceEvents,
	CrossChunkDirectWrite,
	GlobalWorldWrite
}

/// <summary>
/// Pass 随机性来源。标识与原版随机流的关系。
/// 仅用于描述，不用于强行把所有 Pass 改为坐标随机。
/// </summary>
public enum PassRandomMode
{
	VanillaSequential,
	CoordinateSeeded,
	SourceEventSeeded,
	DeterministicHashApproximation
}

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
	public PassCategory Category { get; }
	public ChunkGenerationStage ExecutionStage { get; internal set; }
	public PassReadScope ReadScope { get; }
	public PassWriteScope WriteScope { get; }
	public PassRandomMode RandomMode { get; }

	protected ChunkGenPass(
		string name,
		double weight = 1.0,
		PassCategory category = PassCategory.Foundation,
		PassReadScope readScope = PassReadScope.TargetChunkOnly,
		PassWriteScope writeScope = PassWriteScope.TargetChunkOnly,
		PassRandomMode randomMode = PassRandomMode.DeterministicHashApproximation)
	{
		Name = name;
		Weight = weight;
		Category = category;
		ExecutionStage = ChunkGenerationStages.CategoryToStage(category);
		ReadScope = readScope;
		WriteScope = writeScope;
		RandomMode = randomMode;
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
/// 参考原版 WorldGen.cs 中的群系相关 AddGenerationPass：
///   "Generate Ice Biome", "Grass", "JunglePass", "Full Desert",
///   "Mushroom Patches", "Marble", "Granite", "Corruption" 等
/// </summary>
public abstract class BiomePass : ChunkGenPass
{
	/// <summary>此 Pass 处理的群系类型。</summary>
	public BiomeType BiomeType { get; }

	protected BiomePass(
		string name,
		BiomeType biomeType,
		double weight = 1.0,
		PassCategory category = PassCategory.BiomeMaterial,
		PassReadScope readScope = PassReadScope.TargetChunkOnly,
		PassWriteScope writeScope = PassWriteScope.TargetChunkOnly,
		PassRandomMode randomMode = PassRandomMode.DeterministicHashApproximation)
		: base(name, weight, category, readScope, writeScope, randomMode)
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
/// 参考原版 WorldGen.cs 中的结构相关 AddGenerationPass：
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

	/// <summary>
	/// 以当前 Chunk 为起源，放置结构并记录 StructureOrigin。
	/// 对应 MC StructureStart 的创建 + placeInChunk。
	///
	/// 使用方式：在 StructurePass.Apply() 中，确定结构位置后调用此方法。
	///   PlaceAsOrigin(ctx, originX, originY, width, height, seedHash, (ctx, origin, minX, maxX) => {
	///       // 只放置 [minX, maxX) 范围内的 tile
	///   });
	/// </summary>
	protected void PlaceAsOrigin(
		ChunkGenContext ctx,
		long originX, int originY, int width, int height, int seedHash,
		StructurePlacer.PlaceStructureDelegate placer)
	{
		var origin = new StructureOrigin(StructureType, originX, originY, width, height, seedHash);
		ctx.Chunk.StructureOrigins.Add(origin);
		// 注册到全局注册表，使相邻 Chunk 也能发现此结构（对应 MC StructureManager）
		ctx.OriginRegistry.Register(origin);
		StructurePlacer.PlaceIntoChunk(ctx, origin, placer);
	}

	/// <summary>
	/// PlaceAsOrigin 重载：额外指定空岛/空湖与空岛风格参数。
	/// 对应原版 GenVars.skyLake[] / floatingIslandStyle[]。
	/// </summary>
	protected void PlaceAsOrigin(
		ChunkGenContext ctx,
		long originX, int originY, int width, int height, int seedHash,
		bool isSkyLake, int islandStyle,
		StructurePlacer.PlaceStructureDelegate placer)
	{
		var origin = new StructureOrigin(StructureType, originX, originY, width, height, seedHash,
			isSkyLake, islandStyle);
		ctx.Chunk.StructureOrigins.Add(origin);
		ctx.OriginRegistry.Register(origin);
		StructurePlacer.PlaceIntoChunk(ctx, origin, placer);
	}

	/// <summary>
	/// 从起源 Chunk 的结构放置到当前 Chunk。
	/// 对应 MC 的"遍历相邻 Chunk 的 StructureStart，相交则放置"。
	///
	/// 使用方式：在 StructurePass.Apply() 中，遍历 ctx.Chunk.StructureReferences，
	///   找到对应的 StructureOrigin，调用此方法放置。
	/// </summary>
	protected static void PlaceFromOrigin(
		ChunkGenContext ctx,
		StructureOrigin origin,
		StructurePlacer.PlaceStructureDelegate placer)
	{
		StructurePlacer.PlaceIntoChunk(ctx, origin, placer);
		StructurePlacer.RecordReference(ctx.Chunk, origin);
	}

	protected StructurePass(
		string name,
		StructureType structureType,
		int priority,
		double weight = 1.0,
		PassCategory category = PassCategory.StructureAndMacro,
		PassReadScope readScope = PassReadScope.GlobalLogicalWorld,
		PassWriteScope writeScope = PassWriteScope.CrossChunkDirectWrite,
		PassRandomMode randomMode = PassRandomMode.CoordinateSeeded)
		: base(name, weight, category, readScope, writeScope, randomMode)
	{
		StructureType = structureType;
		Priority = priority;
	}
}