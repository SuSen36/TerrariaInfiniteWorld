namespace TerrariaInfiniteWorld.Core.Chunks;

/// <summary>
/// 液体类型枚举，与 Terraria 原版液体 ID 对应。
/// 序列化时以 byte 存储。
/// </summary>
public enum LiquidKind : byte
{
    None = 0,
    Water = 1,
    Lava = 2,
    Honey = 3,
    Shimmer = 4
}
