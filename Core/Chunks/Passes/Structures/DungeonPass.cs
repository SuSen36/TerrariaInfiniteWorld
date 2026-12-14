using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;

/// <summary>
/// 地牢放置器。负责"在哪里放"（概率、群系、地表检查），
/// 结构本身由 DungeonStructure 构建。
/// 对应原版: WorldGen.AddGenerationPass("Dungeon") Line 10662
/// </summary>
public sealed partial class DungeonPass : StructurePass
{
	private static readonly DungeonStructure _structure = new();

	private readonly bool _regional;

	public DungeonPass() : this(false)
	{
	}

	public DungeonPass(bool regional) : base("Dungeon", StructureType.Dungeon, priority: 100, 2.0,
		category: regional ? PassCategory.TerrainShape : PassCategory.StructureAndMacro,
		writeScope: regional ? PassWriteScope.TargetChunkOnly : PassWriteScope.CrossChunkDirectWrite)
	{
		_regional = regional;
		StructureUtils.RegisterBuilder(StructureType.Dungeon, _structure);
	}

	public override void Apply(ChunkGenContext ctx)
	{
		RegionalTerrain region = ctx.Region;
		const int version = ChunkGenerator.RegionalDungeonVersion;
		BatchField layer;
		lock (region.GenerationLock)
		{
			layer = region.GenerationInput(ctx, version);
			if (!layer.Published)
			{
				Generate(layer);
				layer.Publish();
				if (region.DungeonState is { } dungeon) ctx.TerrainProfile.DungeonEntrances?.Publish(dungeon.Entrance);
			}
		}
		layer.Project(ctx);
		region.ProjectStructures(ctx, version);
	}

	private void ApplyLegacy(ChunkGenContext ctx)
	{
		int w = ctx.Geometry.Width;
		long globalX = ctx.GlobalX(w / 2);

		// 放置逻辑：群系（海滩/海洋边缘）
		BiomeType biome = ctx.BiomeStream.GetBiome(globalX);
		if (biome != BiomeType.Beach && biome != BiomeType.Ocean)
			return;

		// 放置逻辑：概率
		if (ctx.Hash(ctx.ChunkStartX, 2400) % 16 != 0)
			return;

		// 放置逻辑：位置选择
		const int halfWidth = 18;
		int centerX = ctx.HashRange(ctx.ChunkStartX, 2401, halfWidth, w - halfWidth);
		long globalCenterX = ctx.GlobalX(centerX);

		// 入口位置：地表 + 10 格
		int entranceY = ctx.SurfaceYInt[centerX] + 10;

		// 放置：以当前 Chunk 为起源，构建结构
		PlaceAsOrigin(ctx, globalCenterX, entranceY, 80, 200, 2400,
			(ctx, origin, minX, maxX) => _structure.Build(ctx, origin.OriginX, origin.OriginY, 2400, minX, maxX));
	}
}
