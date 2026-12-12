namespace TerrariaInfiniteWorld.Core.Chunks;

/// <summary>
/// 液体种类枚举。语义对应原版液体，但数值不与原版 LiquidID 相同：
/// None(0) 是干燥格哨兵，使 Water=1（原版 Water=0），其余依次 +1。
/// 与原版 ID 的双向映射见 TileSnapshotAdapter；序列化布局见 ChunkSerializer。
/// </summary>
public enum LiquidKind : byte
{
    None = 0,
    Water = 1,
    Lava = 2,
    Honey = 3,
    Shimmer = 4
}