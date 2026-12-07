using System;

namespace TerrariaInfiniteWorld.Core.World;

/// <summary>
/// 2D 地形修正器接口。对应 Minecraft DensityFunction，用于可组合的逐列地形计算。
///
/// 与 MC 的关键差异：
///   - MC 的 FunctionContext 是 (blockX, blockY, blockZ) 3D 点
///   - 本接口的 TerrainContext 是 (GlobalX, Y) 2D 列内点
///   - GlobalX 是 long 类型，支持无限世界坐标
///
/// 对应 MC: net.minecraft.world.level.levelgen.DensityFunction
/// </summary>
public interface ITerrainModifier
{
	/// <summary>单点求值。对应 MC DensityFunction.compute(FunctionContext)。</summary>
	double Compute(TerrainContext ctx);

	/// <summary>
	/// 批量填充一列的值。对应 MC DensityFunction.fillArray(double[], ContextProvider)。
	/// 默认实现回退到逐点 Compute，子类可重写为批量实现以获得性能提升。
	/// </summary>
	void FillColumn(Span<double> column, ColumnContextProvider provider)
	{
		for (int i = 0; i < column.Length; i++)
		{
			column[i] = Compute(provider.ForIndex(i));
		}
	}

	/// <summary>值域下界。对应 MC DensityFunction.minValue()。</summary>
	double MinValue { get; }

	/// <summary>值域上界。对应 MC DensityFunction.maxValue()。</summary>
	double MaxValue { get; }

	// --- 默认组合方法（链式调用，对应 MC DensityFunction 的 default 方法）---

	/// <summary>夹紧到 [min, max]。对应 MC DensityFunction.clamp()。</summary>
	ITerrainModifier Clamp(double min, double max) => TerrainModifiers.Clamp(this, min, max);

	/// <summary>取绝对值。对应 MC DensityFunction.abs()。</summary>
	ITerrainModifier Abs() => TerrainModifiers.Map(this, TerrainModifiers.MappedType.Abs);

	/// <summary>平方。对应 MC DensityFunction.square()。</summary>
	ITerrainModifier Square() => TerrainModifiers.Map(this, TerrainModifiers.MappedType.Square);

	/// <summary>立方。对应 MC DensityFunction.cube()。</summary>
	ITerrainModifier Cube() => TerrainModifiers.Map(this, TerrainModifiers.MappedType.Cube);

	/// <summary>半负（正值不变，负值减半）。对应 MC DensityFunction.halfNegative()。</summary>
	ITerrainModifier HalfNegative() => TerrainModifiers.Map(this, TerrainModifiers.MappedType.HalfNegative);
}

/// <summary>
/// 2D 地形求值上下文。对应 MC DensityFunction.FunctionContext。
/// </summary>
public readonly struct TerrainContext
{
	/// <summary>全局 X 坐标（long，支持无限世界）。</summary>
	public long GlobalX { get; init; }

	/// <summary>Y 坐标（int）。</summary>
	public int Y { get; init; }

	public TerrainContext(long globalX, int y)
	{
		GlobalX = globalX;
		Y = y;
	}
}

/// <summary>
/// 列批量求值上下文提供器。对应 MC DensityFunction.ContextProvider。
/// </summary>
public readonly struct ColumnContextProvider
{
	private readonly long _globalX;
	private readonly int _startY;

	public ColumnContextProvider(long globalX, int startY)
	{
		_globalX = globalX;
		_startY = startY;
	}

	/// <summary>获取列中第 index 个位置的求值上下文。</summary>
	public TerrainContext ForIndex(int index) => new(_globalX, _startY + index);
}