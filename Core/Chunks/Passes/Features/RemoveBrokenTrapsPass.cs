using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 原版 "Remove Broken Traps"（AddGenPasses 第 98 项，WorldGen.cs:17388）。
///
/// 原版逐格扫描整张地图，遇到带电线的格就调用 `ClearBrokenTraps`：
/// 沿电线做连通遍历，把「连不到压力板/机关」的孤立线路整段删掉。
/// 这是全局图遍历，天然跨 chunk，且结果取决于整张地图的线路拓扑。
///
/// 区块版由 RegionalRemoveBrokenTrapsVersion 的区域批次实现：按最终 pass 索引的导线位图做连通遍历，
/// 删除连不到压力板/机关的孤立线路（见 RegionalTerrain.RemoveBrokenTraps）。
/// 遍历受 chunk 边界约束，跨 chunk 的线路在各自批次内判定；低于该版本的旧存档走 ApplyLegacy 空实现。
/// </summary>
public sealed partial class RemoveBrokenTrapsPass : ChunkGenPass
{
    private readonly int _regionalVersion;

    public RemoveBrokenTrapsPass() : this(0)
    {
    }

    internal RemoveBrokenTrapsPass(int regionalVersion)
        : base("Remove Broken Traps", 0.3f,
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
                RemoveBrokenTraps(layer);
                layer.Publish();
            }
        }
        layer.Project(ctx);
    }

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        // 故意为空：跨 chunk 的线路连通性检查归运行时一次性修复，理由见类型注释。
    }
}
