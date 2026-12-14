using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Cleanup;

/// <summary>
/// 原版 "Final Cleanup"（AddGenPasses 第 99 项，WorldGen.cs:17411）。
///
/// 原版在生成流程最后做一整轮全图检查：移除悬空的图格支撑、把不符合连接的墙清成 0、
/// 修正斜坡与半砖、重新计算世界表面的高度缓存。这些都是「看全局才能判断」的收尾操作，
/// 而且会反复修改同一格，跨 chunk 时无法保证确定性。
///
/// 区块版由 RegionalFinalCleanupVersion 的区域批次实现收尾：填墙洞、清理悬空支撑与斜坡、
/// 重新计算表面高度缓存（见 RegionalTerrain.FinalCleanup）；纯 chunk 局部操作，不做全图扫描。
/// 低于该版本的旧存档走 ApplyLegacy 空实现，收尾归运行时 framing。
/// </summary>
public sealed partial class FinalCleanupPass : ChunkGenPass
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
        RegionalTerrain region = ctx.Region;
        int version = _regionalVersion;
        BatchField layer;
        lock (region.GenerationLock)
        {
            layer = region.GenerationInput(ctx, version);
            if (!layer.Published)
            {
                GenerateFinalCleanup(layer);
                layer.Publish();
            }
        }
        layer.Project(ctx);
        region.ProjectStructures(ctx, version);
    }

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        // 故意为空：全图收尾归运行时 framing，理由见类型注释。
    }
}
