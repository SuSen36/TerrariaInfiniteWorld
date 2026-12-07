using System;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Biomes;

/// <summary>
/// 1D 气候噪声生成器。
/// 对应 Minecraft 的 Climate / MultiNoise 系统的 2D 版本（水平方向）。
///
/// 提供三个独立的 1D value noise：
///   - Temperature：温度（0=冷，1=热）
///   - Humidity：湿度（0=干，1=湿）
///   - Continentalness：大陆性（0=海洋，1=内陆）
///
/// 每个噪声有多个八度，支持大尺度平滑变化。
/// 查询某点的 biome 通过在参数空间中找最近的 biome 参数点。
/// </summary>
public sealed class ClimateNoise
{
	private readonly bool _direct;
	private readonly ValueNoise1D _temperature;
	private readonly ValueNoise1D _humidity;
	private readonly ValueNoise1D _continentalness;

	private const int TemperatureOctaves = 3;
	private const int HumidityOctaves = 3;
	private const int ContinentalnessOctaves = 4;

	private const double TemperatureScale = 1.0 / 800.0;
	private const double HumidityScale = 1.0 / 600.0;
	private const double ContinentalnessScale = 1.0 / 1200.0;

	public ClimateNoise(int seed, bool direct = false)
	{
		_direct = direct;
		_temperature = new ValueNoise1D(seed + 100);
		_humidity = new ValueNoise1D(seed + 200);
		_continentalness = new ValueNoise1D(seed + 300);
	}

	public double GetTemperature(long globalX)
	{
		return _direct ? _temperature.SampleOctaves(globalX, 800, TemperatureOctaves) : _temperature.Fbm(globalX * TemperatureScale, TemperatureOctaves);
	}

	public double GetHumidity(long globalX)
	{
		return _direct ? _humidity.SampleOctaves(globalX, 600, HumidityOctaves) : _humidity.Fbm(globalX * HumidityScale, HumidityOctaves);
	}

	public double GetContinentalness(long globalX)
	{
		return _direct ? _continentalness.SampleOctaves(globalX, 1200, ContinentalnessOctaves) : _continentalness.Fbm(globalX * ContinentalnessScale, ContinentalnessOctaves);
	}

	public (double temp, double humid, double cont) GetAll(long globalX)
	{
		return (GetTemperature(globalX), GetHumidity(globalX), GetContinentalness(globalX));
	}

	/// <summary>
	/// 一维值噪声叠加分形布朗运动（FBM）。
	/// 基于确定性哈希的值噪声，不需要预计算表。
	/// </summary>
	private sealed class ValueNoise1D
	{
		private readonly int _seed;

		private readonly CoordinateNoise _coordinateNoise;

		public ValueNoise1D(int seed)
		{
			_seed = seed;
			_coordinateNoise = new CoordinateNoise(seed);
		}

		public double SampleOctaves(long x, int period, int octaves)
		{
			double value = 0d;
			double total = 0d;
			double weight = 1d;
			for (int i = 0; i < octaves; i++)
			{
				value += weight * _coordinateNoise.Sample(x, period >> i);
				total += weight;
				weight *= 0.5d;
			}
			return value / total;
		}

		public double Fbm(double x, int octaves)
		{
			double value = 0.0;
			double amplitude = 0.5;
			double frequency = 1.0;
			double maxValue = 0.0;

			for (int i = 0; i < octaves; i++)
			{
				value += amplitude * Noise(x * frequency);
				maxValue += amplitude;
				amplitude *= 0.5;
				frequency *= 2.0;
			}

			return value / maxValue;
		}

		private double Noise(double x)
		{
			int xi = (int)Math.Floor(x);
			double xf = x - xi;
			double u = Smooth(xf);
			return Lerp(Hash(xi), Hash(xi + 1), u);
		}

		private static double Smooth(double t) => t * t * (3.0 - 2.0 * t);

		private static double Lerp(double a, double b, double t) => a + (b - a) * t;

		private double Hash(int x)
		{
			unchecked
			{
				uint h = (uint)(x * 2654435761 ^ _seed * 1597334677);
				h ^= h >> 16;
				h *= 0x85ebca6b;
				h ^= h >> 13;
				h *= 0xc2b2ae35;
				h ^= h >> 16;
				return (double)h / uint.MaxValue;
			}
		}
	}
}
