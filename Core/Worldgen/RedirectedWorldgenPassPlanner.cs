namespace TerrariaInfiniteWorld.Core.Worldgen;

/// <summary>
/// 世界生成 pass 筛选器。决定哪些 GenPass 应在 segment 条带中运行。
/// 当前实现：名称非空即可运行。
/// </summary>
// TODO: 可通过配置或黑名单机制排除不适合条带生成的 pass
public sealed class RedirectedWorldgenPassPlanner
{
	/// <summary>判断指定名称的 pass 是否应在条带生成中运行。</summary>
	public bool ShouldRunInStrip(string passName)
	{
		return !string.IsNullOrWhiteSpace(passName);
	}

	/// <summary>是否有候选 pass 可运行。</summary>
	public bool HasCandidatePasses => true;
}
