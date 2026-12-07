using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

/// <summary>
/// 世界生成参数配置。对应 Minecraft NoiseSettings / NoiseGeneratorSettings。
///
/// 集中管理所有世界生成所需参数，替代分散在 ChunkGenerator 构造函数中的参数。
/// 对应 MC 的 NoiseSettings 数据类设计模式。
///
/// 对应 MC: net.minecraft.world.level.levelgen.NoiseGeneratorSettings
/// </summary>
public sealed class WorldGenSettings
{
	/// <summary>世界种子。</summary>
	public int Seed { get; }

	/// <summary>地表基准 Y（对应 MC seaLevel 概念）。</summary>
	public double WorldSurface { get; }

	/// <summary>岩层基准 Y。</summary>
	public double RockLayer { get; }

	/// <summary>世界最大 Y（对应 MC height）。</summary>
	public int MaxTilesY { get; }

	/// <summary>水域线 Y。</summary>
	public int WaterLine { get; }

	/// <summary>岩浆线 Y。</summary>
	public int LavaLine { get; }

	/// <summary>是否血腥世界（对应 MC 的 biome 选择开关）。</summary>
	public bool Crimson { get; }

	/// <summary>生成器版本号。</summary>
	public int GeneratorVersion { get; }
	public TerrainRegionSettings? Regions { get; init; }

	public WorldGenSettings(
		int seed, double worldSurface, double rockLayer, int maxTilesY,
		bool crimson = false, int generatorVersion = ChunkGenerator.DirectSamplingVersion)
	{
		Seed = seed;
		WorldSurface = worldSurface;
		RockLayer = rockLayer;
		MaxTilesY = maxTilesY;
		WaterLine = (int)((rockLayer + maxTilesY) / 2.0);
		LavaLine = WaterLine + 65;
		Crimson = crimson;
		GeneratorVersion = generatorVersion;
	}
}