namespace TerrariaInfiniteWorld.Core.Chunks.Passes.WorldInitialization;

/// <summary>
/// 原版 "Spawn Point"（AddGenPasses 第 73 项，WorldGen.cs:15093）。
///
/// 原版在世界中线上找一块平地作为出生点，写入 `Main.spawnTileX/Y`，
/// 并据此决定初始 NPC 的落点与玩家出生位置。
///
/// 无限世界没有「世界中线」：出生点由 `InfiniteWorldSystem` 的窗口初始化决定
/// （`TryCaptureWorldSpawnTruthFromMain` / `WorldSpawnGlobalXKey`），
/// 而且必须与活动窗口的全局坐标绑定，无法在单 chunk 生成期确定。
/// 本 Pass 在区域版本中只确定出生点候选列与尝试次数（`SpawnCandidate` / `SpawnAttempts`），
/// 最终出生点由 `WorldInitialization` 消费这些值后确定。以下 geometry 说明描述的是旧存档路径。
/// </summary>
public sealed class SpawnPointPass : ChunkGenPass
{
    public SpawnPointPass()
        : base("Spawn Point", 0.2f,
            category: PassCategory.WorldInitialization,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.DeterministicHashApproximation)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (ctx.Chunk.GeneratorVersion >= ChunkGenerator.RegionalSpawnPointVersion && ctx.ChunkStartX >= 0 && ctx.ChunkStartX < ctx.TerrainProfile.Regions!.Width)
            ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyBatch(ctx, ChunkGenerator.RegionalSpawnPointVersion);
    }
}
