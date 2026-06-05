using System;
using Terraria;

namespace TerrariaInfiniteWorld.Core.Generation;

/// <summary>
/// 基于 <see cref="DeterministicTerrainGenerator.GetWorldSurface"/> 的地表高度图，
/// 替代原版 <c>Terraria.GameContent.Biomes.Desert.SurfaceMap</c>。
/// <para/>
/// 原版 SurfaceMap.FromArea 逐列扫描 Main.tile 查找地表 Y，
/// 本类用 GetWorldSurface 公式计算，不依赖已生成的 tile 数据。
/// API 与原版 SurfaceMap 兼容，可直接替换使用。
/// </summary>
public sealed class DeterministicSurfaceMap
{
	public readonly double Average;

	public readonly int Bottom;

	public readonly int Top;

	public readonly int X;

	private readonly short[] _heights;

	public int Width => _heights.Length;

	public short this[int absoluteX] => _heights[absoluteX - X];

	private DeterministicSurfaceMap(short[] heights, int x)
	{
		_heights = heights;
		X = x;
		int num = 0;
		int num2 = int.MaxValue;
		long num3 = 0;
		for (int i = 0; i < heights.Length; i++)
		{
			num3 += heights[i];
			num = Math.Max(num, heights[i]);
			num2 = Math.Min(num2, heights[i]);
		}
		// 与原版 SurfaceMap 一致：Bottom 不超过 worldSurface - 10
		if ((double)num > Main.worldSurface - 10.0)
		{
			num = (int)Main.worldSurface - 10;
		}
		Bottom = num;
		Top = num2;
		Average = (double)num3 / (double)_heights.Length;
	}

	/// <summary>
	/// 从指定起始 X 和宽度创建地表高度图。
	/// 用 <paramref name="getWorldSurface"/> 委托计算每列的地表 Y。
	/// </summary>
	/// <param name="startX">起始 X 坐标（全局）</param>
	/// <param name="width">宽度</param>
	/// <param name="getWorldSurface">地表高度计算委托，参数为全局 X，返回地表 Y</param>
	public static DeterministicSurfaceMap FromArea(int startX, int width, Func<long, double> getWorldSurface)
	{
		short[] array = new short[width];
		for (int i = 0; i < width; i++)
		{
			int globalX = startX + i;
			double surfaceY = getWorldSurface(globalX);
			array[i] = (short)Math.Clamp((int)surfaceY, 0, short.MaxValue);
		}
		return new DeterministicSurfaceMap(array, startX);
	}
}
