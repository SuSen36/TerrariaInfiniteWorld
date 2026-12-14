using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Cleanup;

/// <summary>
/// 原版 "Quick Cleanup"（AddGenPasses 第 72 项，WorldGen.cs:13724）。
///
/// 原版对全图做一次快速清理：把被埋住的草/植物删掉、把孤立墙清成 0、
/// 修正少数斜坡与半砖。它是「全图一遍」的收尾操作，依赖整张地图的邻接关系。
///
/// 区块版由 RegionalQuickCleanupVersion 的区域批次实现：重算实心标志时排除草顶（避免草被埋），
/// 并把结果交给装饰候选观察器；斜坡与半砖仍由运行时 SectionTileFrame 处理。
/// 低于该版本的旧存档走 ApplyLegacy 空实现。
/// </summary>
public sealed partial class QuickCleanupPass : ChunkGenPass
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

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        // 故意为空：全图清理归具体 Pass 的放置条件与运行时 framing，理由见类型注释。
    }
}
