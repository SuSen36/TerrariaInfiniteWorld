using System;

namespace TerrariaInfiniteWorld.Core.Chunks;

/// <summary>
/// 基于委托的 <see cref="ChunkGenPass"/> 实现。
/// 设计参考原版 <c>Terraria.GameContent.Generation.PassLegacy</c>，
/// 允许用 <see cref="System.Action{ChunkGenContext}"/> 委托快速创建生成步骤，
/// 而不必为每个步骤创建独立的子类。
/// </summary>
public sealed class ChunkGenPassLegacy : ChunkGenPass
{
	private readonly Action<ChunkGenContext> _method;

	public ChunkGenPassLegacy(string name, Action<ChunkGenContext> method)
		: base(name, 1.0)
	{
		_method = method;
	}

	public ChunkGenPassLegacy(string name, double weight, Action<ChunkGenContext> method, bool isWorldScope = false)
		: base(name, weight, isWorldScope)
	{
		_method = method;
	}

	protected internal override void ApplyPass(ChunkGenContext context)
	{
		_method(context);
	}
}
