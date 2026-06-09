namespace TerrariaInfiniteWorld.Core.Persistence;

/// <summary>告示牌的持久化 DTO，含全局坐标和文本内容。</summary>
public sealed class StoredSign
{
	public long GlobalX { get; set; }

	public int Y { get; set; }

	public string Text { get; set; } = string.Empty;
}
