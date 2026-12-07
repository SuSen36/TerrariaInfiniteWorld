namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Cleanup;

/// <summary>
/// 第99项从第98项出口的液体索引重建活动和缓冲队列，按区域时序结算后由各块发布。
/// </summary>
public sealed class SettleLiquidsAgainPass : ChunkGenPass
{
    private readonly int _regionalVersion;

    public SettleLiquidsAgainPass() : this(0)
    {
    }

    internal SettleLiquidsAgainPass(int regionalVersion)
        : base("Settle Liquids Again", 0.3f,
            category: PassCategory.CleanupAndFraming,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: regionalVersion > 0 ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
    {
        _regionalVersion = regionalVersion;
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (_regionalVersion > 0) ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplySettleLiquids(ctx, _regionalVersion);
        else ApplyLegacy(ctx);
    }

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        // 早期生成版本沿用运行时液体更新。
    }
}
