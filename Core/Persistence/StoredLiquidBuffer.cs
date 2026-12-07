namespace TerrariaInfiniteWorld.Core.Persistence;

/// <summary>液体缓冲区条目的持久化 DTO。</summary>
public sealed class StoredLiquidBuffer
{
	public long GlobalX { get; set; }

	public int Y { get; set; }

	// 仅初始建图投影使用，队列入档仍沿用既有格式。
	public int? InitialWaveOrder { get; set; }
}
