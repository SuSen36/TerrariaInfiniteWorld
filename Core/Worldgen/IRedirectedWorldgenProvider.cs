namespace TerrariaInfiniteWorld.Core.Worldgen;

/// <summary>
/// 重定向世界生成提供者接口。在新 segment 范围内重新执行筛选后的原版 GenPass。
/// </summary>
public interface IRedirectedWorldgenProvider
{
	/// <summary>在指定上下文范围内运行世界生成 pass，成功返回 true。</summary>
	bool TryGenerate(RedirectedWorldgenContext context);
}
