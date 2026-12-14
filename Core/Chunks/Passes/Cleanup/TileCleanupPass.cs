using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Cleanup;

/// <summary>
/// 原版 "Tile Cleanup"（AddGenPasses 第 97 项，WorldGen.cs:16559）。
///
/// 原版做几件事：把不应出现的图格组合（悬空沙、孤立草、错位斜坡）整理成合法形态；
/// 把液体下没有支撑的沙落下；重新计算部分图格的 frame。
/// 这些都需要读取邻格甚至邻 chunk 的完整状态。
///
/// 区块版只保留「局部合法性」：放置 Pass 自己保证底块与斜坡，
/// 图格 frame 由运行时 SectionTileFrame 计算。因此这里不实现全局整理。
/// </summary>
public sealed partial class TileCleanupPass : ChunkGenPass
{
    private readonly int _regionalVersion;

    public TileCleanupPass() : this(0)
    {
    }

    internal TileCleanupPass(int regionalVersion)
        : base("Tile Cleanup", 0.3f,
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
                GenerateTileCleanup(layer);
                layer.Publish();
            }
        }
        layer.Project(ctx);
    }

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        // 故意为空：图格合法性由放置 Pass 与运行时 framing 保证，理由见类型注释。
    }
}
