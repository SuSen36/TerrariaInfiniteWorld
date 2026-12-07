using System;
using System.Collections.Generic;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Carvers;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Features;
using TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;

namespace TerrariaInfiniteWorld.Core.Chunks;

/// <summary>
/// 区块生成管线。管理所有 ChunkGenPass 的注册、插入、替换和执行。
///
/// 阶段顺序由 ChunkGenerationStages 的 parent 链表声明式定义，
/// 对应 Minecraft ChunkStatus 的 parent 链设计。
/// 其他 Mod 可通过 InsertBefore/InsertAfter 在中间插入自定义 Pass。
/// </summary>
public class ChunkGenPipeline
{
	private readonly List<ChunkGenPass> _passes = new();

	public IReadOnlyList<ChunkGenPass> Passes => _passes;
	internal Action<string>? InitialPassStarting { get; set; }

	public void AddPass(ChunkGenPass pass)
	{
		if (pass == null) throw new ArgumentNullException(nameof(pass));
		_passes.Add(pass);
	}

	public void InsertBefore(string targetName, ChunkGenPass pass)
	{
		int index = FindPassIndex(targetName);
		if (pass.Category == _passes[index].Category) pass.ExecutionStage = _passes[index].ExecutionStage;
		_passes.Insert(index, pass);
	}

	public void InsertAfter(string targetName, ChunkGenPass pass)
	{
		int index = FindPassIndex(targetName);
		if (pass.Category == _passes[index].Category) pass.ExecutionStage = _passes[index].ExecutionStage;
		_passes.Insert(index + 1, pass);
	}

	public void ReplacePass(string targetName, ChunkGenPass pass)
	{
		int index = FindPassIndex(targetName);
		if (pass.Category == _passes[index].Category) pass.ExecutionStage = _passes[index].ExecutionStage;
		_passes[index] = pass;
	}

	public ChunkGenPass? GetPass(string name)
	{
		return _passes.Find(p => p.Name == name);
	}

	public void Execute(ChunkGenContext ctx)
	{
		foreach (var pass in _passes)
		{
			pass.Apply(ctx);
			if (pass is JungleTreesPass && GetPass("Floating Islands") is FloatingIslandsPass islands) islands.CompleteHouses(ctx);
		}
	}

	/// <summary>
	/// 执行从 fromStage（不含）到 toStage（含）之间的所有 Pass。
	/// 使用 ChunkGenerationStages 的 parent 链表声明式阶段顺序，
	/// 对应 MC ChunkStatus 的 parent 链 + getStatusList() 设计。
	/// 在关键阶段边界自动刷新高度图。
	/// </summary>
	public void ExecuteUpToCategory(ChunkGenContext ctx,
		ChunkGenerationStage fromStage, ChunkGenerationStage toStage)
	{
		if (ChunkGenerationStages.IsOrAfter(fromStage, toStage))
			return;

		foreach (var stage in ChunkGenerationStages.GetStagesBetween(fromStage, toStage))
		{
			// 对应 MC applyBiomeDecoration: 在 StructureAndMacro 阶段开始前，
			// 从全局注册表查询跨 Chunk 结构并回放放置
			if (stage == ChunkGenerationStage.StructureAndMacro)
			{
				InjectCrossChunkStructures(ctx);
			}

			bool stageHadPasses = false;

			foreach (var pass in _passes)
			{
				if (pass.ExecutionStage == stage)
				{
					InitialPassStarting?.Invoke(pass.Name);
					pass.Apply(ctx);
					if (pass is JungleTreesPass && GetPass("Floating Islands") is FloatingIslandsPass islands) islands.CompleteHouses(ctx);
					stageHadPasses = true;
				}
			}

			if (stageHadPasses && ChunkGenerationStages.ShouldRefreshHeightmapAfter(stage))
			{
				ctx.Chunk.RefreshHeightmap(ctx.ChunkStartY);
			}
		}
	}

	/// <summary>
	/// 从全局注册表注入跨 Chunk 结构。对应 MC StructureManager.startsForStructure() + StructureStart.placeInChunk()。
	/// 遍历相邻 Chunk 中注册的结构起源，若与当前 Chunk 相交则回放构建。
	/// </summary>
	private void InjectCrossChunkStructures(ChunkGenContext ctx)
	{
		int searchRadius = 3; // 搜索半径 3 个 Chunk（覆盖 600 格宽结构）
		foreach (var origin in ctx.OriginRegistry.FindIntersecting(ctx.ChunkStartX, ctx.Geometry.Width, searchRadius))
		{
			// 已按区域候选投影的结构只使用注册表登记起点。
			if (origin.Type == StructureType.FloatingIsland ||
				origin.Type == StructureType.JungleTemple && ctx.Chunk.GeneratorVersion >= ChunkGenerator.RegionalJungleTempleVersion ||
				origin.Type == StructureType.Hive && ctx.Chunk.GeneratorVersion >= ChunkGenerator.RegionalHivesVersion ||
				origin.Type == StructureType.Dungeon && ctx.Chunk.GeneratorVersion >= ChunkGenerator.RegionalDungeonVersion ||
				origin.Type == StructureType.Pyramid && GetPass("Pyramids") is PyramidsPass { UsesRegionalTerrain: true } ||
				origin.Type == StructureType.LivingTree && GetPass("LivingTrees") is LivingTreesPass { UsesRegionalTerrain: true })
				continue;

			// 跳过已在当前 Chunk 作为起源的结构（避免重复放置）
			if (origin.OriginX >= ctx.ChunkStartX && origin.OriginX < ctx.ChunkStartX + ctx.Geometry.Width)
				continue;

			long chunkMinX = ctx.ChunkStartX;
			long chunkMaxX = ctx.ChunkStartX + ctx.Geometry.Width;

			StructureUtils.TryReplayBuild(origin.Type, ctx, origin.OriginX, origin.OriginY, origin.SeedHash, chunkMinX, chunkMaxX);
			StructurePlacer.RecordReference(ctx.Chunk, origin);
		}
	}

	internal void ScheduleRegionalStructures(string lastRegionalPass)
	{
		// 区块专属补充步骤不属于母本前缀，在已迁移的结构之后执行。
		List<ChunkGenPass> supplements = _passes.FindAll(pass => pass is BiomeSurfacePass or NoiseCavesPass);
		foreach (ChunkGenPass supplement in supplements) _passes.Remove(supplement);
		int first = FindPassIndex("Dungeon");
		int last = FindPassIndex(lastRegionalPass);
		int grassWall = FindPassIndex("Grass Wall");
		int spawn = FindPassIndex("Spawn Point");
		_passes.InsertRange(last + 1, supplements);
		for (int index = first; index < _passes.Count; index++)
		{
			ChunkGenPass pass = _passes[index];
			if (last >= grassWall && index == grassWall)
				pass.ExecutionStage = ChunkGenerationStage.ResourceAndObject;
			else if (last >= spawn && index > spawn)
			{
				if (index <= last || ChunkGenerationStages.IsBefore(pass.ExecutionStage, ChunkGenerationStage.SurfaceDecoration))
					pass.ExecutionStage = ChunkGenerationStage.SurfaceDecoration;
			}
			else if (index <= last || ChunkGenerationStages.IsBefore(pass.ExecutionStage, ChunkGenerationStage.StructureAndMacro))
				pass.ExecutionStage = ChunkGenerationStage.StructureAndMacro;
		}
	}

	private int FindPassIndex(string name)
	{
		int index = _passes.FindIndex(p => p.Name == name);
		if (index < 0)
			throw new KeyNotFoundException($"Pass '{name}' not found in pipeline.");
		return index;
	}
}