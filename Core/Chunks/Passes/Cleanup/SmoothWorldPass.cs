namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Cleanup;

/// <summary>
/// 旧生成路径保留的标记。第55项母本两轮就地改形读取前面已改写的邻格，其输出还包括削块和补块。独立观察母本边界时应保留这些变化。
/// </summary>
public sealed class SmoothWorldPass : ChunkGenPass
{
    private readonly int _regionalVersion;

    public SmoothWorldPass() : this(0)
    {
    }

    public SmoothWorldPass(int regionalVersion)
        : base("Smooth World", 1.0f,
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
    }
}
