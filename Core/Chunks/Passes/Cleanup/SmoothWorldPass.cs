using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Cleanup;

/// <summary>
/// 旧生成路径保留的标记。第55项母本两轮就地改形读取前面已改写的邻格，其输出还包括削块和补块。独立观察母本边界时应保留这些变化。
/// </summary>
public sealed partial class SmoothWorldPass : ChunkGenPass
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
        RegionalTerrain region = ctx.Region;
        int version = _regionalVersion;
        BatchField layer;
        lock (region.GenerationLock)
        {
            layer = region.GenerationInput(ctx, version);
            if (!layer.Published)
            {
                Generate(layer);
                layer.Publish();
            }
        }
        layer.Project(ctx);
    }
}
