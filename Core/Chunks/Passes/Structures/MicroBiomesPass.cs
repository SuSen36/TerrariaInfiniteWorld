using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;

/// <summary>
/// 原版 "Micro Biomes"（AddGenPasses 第 99 项之前，WorldGen.cs:16995）。
///
/// 原版维护一个全局的微型群系表（苔藓洞、蜂巢、蜘蛛洞、花岗岩/大理石小团等），
/// 先按世界尺寸算出配额，再在整张地图上找满足条件的空腔并登记，
/// 最后统一把空腔边缘刷成对应材质。整套流程依赖「整张地图的空腔清单」这一全局状态。
///
/// 区块版由 RegionalMicroBiomesVersion 的区域批次实现（见 RegionalTerrain.MicroBiomes）：
/// 按配额放置死亡宝箱、薄冰斑块、剑冢等微型群系，并避开已由 Hives/Shimmer/宝箱批次占用的结构。
/// 苔藓、蜘蛛洞、花岗岩/大理石团仍由各自独立 Pass 承担；低于该版本的旧存档走 ApplyLegacy 空实现。
/// </summary>
public sealed partial class MicroBiomesPass : StructurePass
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
        region.ProjectStructures(ctx, version);
    }

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        // 故意为空：微型群系已由各自的独立 Pass 实现，理由见类型注释。
    }
}
