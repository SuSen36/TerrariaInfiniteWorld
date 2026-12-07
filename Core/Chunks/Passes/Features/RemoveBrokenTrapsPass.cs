using System;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 原版 "Remove Broken Traps"（AddGenPasses 第 98 项，WorldGen.cs:17388）。
///
/// 原版逐格扫描整张地图，遇到带电线的格就调用 `ClearBrokenTraps`：
/// 沿电线做连通遍历，把「连不到压力板/机关」的孤立线路整段删掉。
/// 这是全局图遍历，天然跨 chunk，且结果取决于整张地图的线路拓扑。
///
/// 区块版不做：陷阱在生成时由 Traps pass 直接成组放置，
/// 不会产生跨 chunk 的残缺线路；运行时的 WorldGen/ClearBrokenTraps 也不会作用于已生成世界。
/// 若将来出现残缺线路，应在运行时用一次性的世界级修复处理，而不是塞进 chunk 生成。
/// </summary>
public sealed class RemoveBrokenTrapsPass : ChunkGenPass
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
        if (_regionalVersion > 0) ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyBatch(ctx, _regionalVersion);
        else ApplyLegacy(ctx);
    }

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        // 故意为空：跨 chunk 的线路连通性检查归运行时一次性修复，理由见类型注释。
    }
}
