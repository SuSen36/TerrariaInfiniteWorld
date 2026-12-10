namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;

/// <summary>
/// 蜂巢内的幼虫。对应原版 "Larva"（AddGenPasses 第 90 项，WorldGen.cs:16267）。
///
/// 原版遍历 GenVars.numLarva 个记录点（由 Hives pass 在生成蜂巢时登记）：
///   以记录点为中心挖空 3×4 区域，最底下一行放 225（蜂巢块），最后在该点放 231（幼虫）。
///
/// 区块版由 RegionalLarvaVersion 的区域批次实现：Hives 阶段登记的幼虫坐标经
/// RegionAt(...).ApplyBatch 分发到 GenerateLarva，按原版规则写 225/231。
/// 低于该版本的旧存档走 ApplyLegacy 空实现，避免在没有来源数据时乱撒幼虫。
/// </summary>
public sealed class LarvaPass : StructurePass
{
    private readonly int _regionalVersion;

    public LarvaPass() : this(0)
    {
    }

    internal LarvaPass(int regionalVersion)
        : base("Larva", StructureType.Custom, priority: 60, weight: 0.3,
            category: PassCategory.ResourceAndObject,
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
