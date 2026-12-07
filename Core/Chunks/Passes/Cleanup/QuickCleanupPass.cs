namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Cleanup;

/// <summary>
/// 原版 "Quick Cleanup"（AddGenPasses 第 72 项，WorldGen.cs:13724）。
///
/// 原版对全图做一次快速清理：把被埋住的草/植物删掉、把孤立墙清成 0、
/// 修正少数斜坡与半砖。它是「全图一遍」的收尾操作，依赖整张地图的邻接关系。
///
/// 区块版不做：本项目的各放置 Pass 在落格前已经检查了上方是否为空、
/// chunk 加载时由运行时 SectionTileFrame 处理斜坡与半砖的合法性。
/// 若将来需要，应该把这条规则前移到具体 Pass 的放置条件里，而不是新增全局扫描。
/// </summary>
public sealed class QuickCleanupPass : ChunkGenPass
{
    private readonly int _regionalVersion;

    public QuickCleanupPass() : this(0)
    {
    }

    internal QuickCleanupPass(int regionalVersion)
        : base("Quick Cleanup", 0.3f,
            category: PassCategory.CleanupAndFraming,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: regionalVersion > 0 ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
    {
        _regionalVersion = regionalVersion;
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (_regionalVersion > 0) ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyBatch(ctx, _regionalVersion);
        else ApplyLegacy(ctx);
    }

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        // 故意为空：全图清理归具体 Pass 的放置条件与运行时 framing，理由见类型注释。
    }
}
