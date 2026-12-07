using System;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;

/// <summary>
/// 原版 "Micro Biomes"（AddGenPasses 第 99 项之前，WorldGen.cs:16995）。
///
/// 原版维护一个全局的微型群系表（苔藓洞、蜂巢、蜘蛛洞、花岗岩/大理石小团等），
/// 先按世界尺寸算出配额，再在整张地图上找满足条件的空腔并登记，
/// 最后统一把空腔边缘刷成对应材质。整套流程依赖「整张地图的空腔清单」这一全局状态。
///
/// 区块版不做：微型群系的每一种在原版里都已经有独立的区块实现
/// （MossPass 的苔藓斑块、HivesPass 的蜂巢、SpiderCavesPass 的蜘蛛洞、
/// GranitePass/MarblePass 的花岗岩与大理石团），
/// 再保留一个全局登记层只会与它们抢同一批格子并破坏确定性。
/// </summary>
public sealed class MicroBiomesPass : StructurePass
{
    private readonly int _regionalVersion;

    public MicroBiomesPass() : this(0)
    {
    }

    internal MicroBiomesPass(int regionalVersion)
        : base("Micro Biomes", StructureType.Custom, priority: 10, weight: 0.2,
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
        // 故意为空：微型群系已由各自的独立 Pass 实现，理由见类型注释。
    }
}
