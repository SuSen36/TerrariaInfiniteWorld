using System;
using System.Collections.Generic;

namespace TerrariaInfiniteWorld.Core.Chunks;

/// <summary>
/// 生成阶段工具类。对应 Minecraft ChunkStatus 的 parent 链表 + 工具方法。
///
/// 阶段依赖链（对应 MC ChunkStatus 的 parent 字段）：
///   Uninitialized (parent=self)
///     → Foundation
///       → TerrainShape
///         → BiomeMaterial
///           → CaveAndCarving
///             → StructureAndMacro
///               → ResourceAndObject
///                 → LiquidAndPhysics
///                   → SurfaceDecoration
///                     → CleanupAndFraming
///                       → WorldInitialization
///                         → Complete
///
/// 对应 MC: net.minecraft.world.level.chunk.status.ChunkStatus
/// </summary>
public static class ChunkGenerationStages
{
	/// <summary>获取阶段的父阶段。Uninitialized 的 parent 是自身。</summary>
	public static ChunkGenerationStage GetParent(ChunkGenerationStage stage)
	{
		return stage switch
		{
			ChunkGenerationStage.Uninitialized => ChunkGenerationStage.Uninitialized,
			ChunkGenerationStage.Foundation => ChunkGenerationStage.Uninitialized,
			ChunkGenerationStage.TerrainShape => ChunkGenerationStage.Foundation,
			ChunkGenerationStage.BiomeMaterial => ChunkGenerationStage.TerrainShape,
			ChunkGenerationStage.CaveAndCarving => ChunkGenerationStage.BiomeMaterial,
			ChunkGenerationStage.StructureAndMacro => ChunkGenerationStage.CaveAndCarving,
			ChunkGenerationStage.ResourceAndObject => ChunkGenerationStage.StructureAndMacro,
			ChunkGenerationStage.LiquidAndPhysics => ChunkGenerationStage.ResourceAndObject,
			ChunkGenerationStage.SurfaceDecoration => ChunkGenerationStage.LiquidAndPhysics,
			ChunkGenerationStage.CleanupAndFraming => ChunkGenerationStage.SurfaceDecoration,
			ChunkGenerationStage.WorldInitialization => ChunkGenerationStage.CleanupAndFraming,
			ChunkGenerationStage.Complete => ChunkGenerationStage.WorldInitialization,
			_ => ChunkGenerationStage.Uninitialized
		};
	}

	/// <summary>
	/// 获取从 Uninitialized 到 Complete 的完整阶段列表（正向顺序）。
	/// 对应 MC ChunkStatus.getStatusList()：从 Complete 反向遍历到根，再翻转。
	/// </summary>
	public static IReadOnlyList<ChunkGenerationStage> GetStageList()
	{
		var list = new List<ChunkGenerationStage>();
		ChunkGenerationStage current = ChunkGenerationStage.Complete;
		while (true)
		{
			list.Add(current);
			ChunkGenerationStage parent = GetParent(current);
			if (parent == current)
				break;
			current = parent;
		}
		list.Reverse();
		return list;
	}

	/// <summary>判断当前阶段是否已达到或超过目标阶段。对应 MC ChunkStatus.isOrAfter()。</summary>
	public static bool IsOrAfter(ChunkGenerationStage current, ChunkGenerationStage target)
		=> (int)current >= (int)target;

	/// <summary>判断当前阶段是否在目标阶段之前。对应 MC ChunkStatus.isBefore()。</summary>
	public static bool IsBefore(ChunkGenerationStage current, ChunkGenerationStage target)
		=> (int)current < (int)target;

	/// <summary>
	/// 获取从 fromStage（不含）到 toStage（含）之间需要执行的所有阶段。
	/// 对应 MC 的"获取两个 ChunkStatus 之间的所有状态"。
	/// </summary>
	public static IEnumerable<ChunkGenerationStage> GetStagesBetween(
		ChunkGenerationStage fromStage, ChunkGenerationStage toStage)
	{
		if (fromStage >= toStage)
			yield break;

		for (int i = (int)fromStage + 1; i <= (int)toStage; i++)
		{
			yield return (ChunkGenerationStage)i;
		}
	}

	/// <summary>将 PassCategory 映射到对应的 ChunkGenerationStage。</summary>
	public static ChunkGenerationStage CategoryToStage(PassCategory category)
	{
		return category switch
		{
			PassCategory.Foundation => ChunkGenerationStage.Foundation,
			PassCategory.TerrainShape => ChunkGenerationStage.TerrainShape,
			PassCategory.BiomeMaterial => ChunkGenerationStage.BiomeMaterial,
			PassCategory.CaveAndCarving => ChunkGenerationStage.CaveAndCarving,
			PassCategory.StructureAndMacro => ChunkGenerationStage.StructureAndMacro,
			PassCategory.ResourceAndObject => ChunkGenerationStage.ResourceAndObject,
			PassCategory.LiquidAndPhysics => ChunkGenerationStage.LiquidAndPhysics,
			PassCategory.SurfaceDecoration => ChunkGenerationStage.SurfaceDecoration,
			PassCategory.CleanupAndFraming => ChunkGenerationStage.CleanupAndFraming,
			PassCategory.WorldInitialization => ChunkGenerationStage.WorldInitialization,
			_ => ChunkGenerationStage.Complete
		};
	}

	/// <summary>判断是否需要在指定阶段之后刷新高度图。</summary>
	public static bool ShouldRefreshHeightmapAfter(ChunkGenerationStage stage)
	{
		return stage switch
		{
			ChunkGenerationStage.TerrainShape => true,
			ChunkGenerationStage.CaveAndCarving => true,
			ChunkGenerationStage.StructureAndMacro => true,
			ChunkGenerationStage.Complete => true,
			_ => false
		};
	}
}