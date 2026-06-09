using Terraria.ModLoader.IO;

namespace TerrariaInfiniteWorld.Core.Persistence;

/// <summary>NPC（城镇 NPC 等）的持久化 DTO，直接保存 tModLoader Tag 数据。</summary>
public sealed class StoredNpc
{
    /// <summary>NPC 的序列化 Tag 数据。</summary>
    public TagCompound Tag { get; set; } = new();
}
