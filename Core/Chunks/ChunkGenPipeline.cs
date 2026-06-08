using System;
using System.Collections.Generic;

namespace TerrariaInfiniteWorld.Core.Chunks;

/// <summary>
/// 区块生成管线。参考 InfWorld ChunkGen 设计。
/// 管理所有 ChunkGenPass 的注册、插入、替换和执行。
/// </summary>
public class ChunkGenPipeline
{
	private readonly List<ChunkGenPass> _passes = new();

	public IReadOnlyList<ChunkGenPass> Passes => _passes;

	public void AddPass(ChunkGenPass pass)
	{
		if (pass == null) throw new ArgumentNullException(nameof(pass));
		_passes.Add(pass);
	}

	public void InsertBefore(string targetName, ChunkGenPass pass)
	{
		int index = FindPassIndex(targetName);
		_passes.Insert(index, pass);
	}

	public void InsertAfter(string targetName, ChunkGenPass pass)
	{
		int index = FindPassIndex(targetName);
		_passes.Insert(index + 1, pass);
	}

	public void ReplacePass(string targetName, ChunkGenPass pass)
	{
		int index = FindPassIndex(targetName);
		_passes[index] = pass;
	}

	public ChunkGenPass? GetPass(string name)
	{
		return _passes.Find(p => p.Name == name);
	}

	public void Execute(ChunkGenContext ctx)
	{
		foreach (var pass in _passes)
		{
			pass.Apply(ctx);
		}
	}

	private int FindPassIndex(string name)
	{
		int index = _passes.FindIndex(p => p.Name == name);
		if (index < 0)
			throw new KeyNotFoundException($"Pass '{name}' not found in pipeline.");
		return index;
	}
}