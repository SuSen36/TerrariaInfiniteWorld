namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Cleanup;

/// <summary>
/// 原版 "Final Cleanup"（AddGenPasses 第 99 项，WorldGen.cs:17411）。
///
/// 原版在生成流程最后做一整轮全图检查：移除悬空的图格支撑、把不符合连接的墙清成 0、
/// 修正斜坡与半砖、重新计算世界表面的高度缓存。这些都是「看全局才能判断」的收尾操作，
/// 而且会反复修改同一格，跨 chunk 时无法保证确定性。
///
/// 区块版不做：悬空支撑由各 Pass 在放置时自己检查底块；
/// 墙与斜坡的合法性由运行时 SectionTileFrame 在 chunk 加载时统一修正；
/// 高度缓存由 TerrainPass 与 ChunkData.RefreshHeightmap 维护。
/// </summary>
public sealed class FinalCleanupPass : ChunkGenPass
{
    private readonly int _regionalVersion;

    public FinalCleanupPass() : this(0)
    {
    }

    internal FinalCleanupPass(int regionalVersion)
        : base("Final Cleanup", 0.2f,
            category: PassCategory.CleanupAndFraming,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: regionalVersion > 0 ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
    {
        _regionalVersion = regionalVersion;
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (_regionalVersion > 0) ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyStructureBatch(ctx, _regionalVersion);
        else ApplyLegacy(ctx);
    }

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        // 故意为空：全图收尾归运行时 framing，理由见类型注释。
    }
}
