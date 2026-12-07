namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Initialize;

/// <summary>
/// 原版 "Reset"（AddGenPasses 第 1 项，WorldGen.cs:8101）。
///
/// 原版在这里做一局一次的全局初始化：用 genRand 选矿石档位（铜/锡、铁/铅、银/钨、金/铂金）、
/// 决定邪恶类型（腐化/猩红）、随机树样式、背景样式、月球状态，并重置 GenVars。
///
/// 区块版不做：这些状态必须在「世界」这一层确定一次，而不是每个 chunk 重算。
/// 对应关系已经落到别处：
///   种子与邪恶类型 → `WorldGenSettings.Seed` / `WorldGenSettings.Crimson`；
///   矿石档位      → `ShiniesPass` 用 `ctx.Hash(0, salt)` 从种子派生，同一种子稳定；
///   树样式/背景    → 运行时由 `WorldGen` 的既有随机决定，不写进 chunk 数据。
///
/// 因此本 Pass 保留空 Apply，仅用于在管线里占位，保证与 AddGenPasses 的顺序对得上。
/// </summary>
public sealed class ResetPass : ChunkGenPass
{
    public ResetPass()
        : base("Reset", 1.0f,
            category: PassCategory.Foundation,
            readScope: PassReadScope.TargetChunkOnly,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.DeterministicHashApproximation)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        // 故意为空：全局初始化属于世界层，理由见类型注释。
    }
}
