using System;
using TerrariaInfiniteWorld.Core.World.Carvers;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes;

/// <summary>
/// 洞穴雕刻管线 Pass。将一个 ICarver 包装为 ChunkGenPass。
/// 对应 Minecraft 的 NoiseChunkGenerator 中遍历 carvers 列表并执行的逻辑。
///
/// 使用方式：
///   pipeline.AddPass(new CarverPass("DirtLayerCaves",
///       new CaveCarver(dirtLayerConfig, seed), PassCategory.CaveAndCarving));
///
/// 对应 MC: NoiseChunkGenerator.applyCarvers() 中的 carver 遍历
/// </summary>
public sealed class CarverPass : ChunkGenPass
{
	private readonly ICarver _carver;

	public CarverPass(string name, ICarver carver, PassCategory category)
		: base(name, 1.0, category)
	{
		_carver = carver;
	}

	public override void Apply(ChunkGenContext ctx)
	{
		// 对应 MC isStartChunk：只有概率命中才雕刻
		if (!_carver.IsStartChunk(ctx))
			return;

		_carver.Carve(ctx);
	}
}