namespace TerrariaInfiniteWorld.Core.Persistence;

/// <summary>NPC（城镇 NPC 等）的持久化 DTO，以原始字节存储序列化数据。</summary>
public sealed class StoredNpc
{
    /// <summary>NPC 的序列化二进制数据。</summary>
    public byte[] Data { get; set; } = System.Array.Empty<byte>();
}
