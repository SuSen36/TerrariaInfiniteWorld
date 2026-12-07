namespace TerrariaInfiniteWorld.Core.Persistence;

/// <summary>液体更新队列条目的持久化 DTO。</summary>
public sealed class StoredLiquid
{
	public long GlobalX { get; set; }

	public int Y { get; set; }

	// 仅初始建图投影使用，队列入档仍沿用既有格式。
	public int? InitialWaveOrder { get; set; }

	public int Kill { get; set; }

	public int Delay { get; set; }

	/// <summary>为 true 表示存储的图格进入活动窗口后被此记录唤醒。</summary>
	public bool Deferred { get; set; }
}