namespace TerrariaInfiniteWorld.Core.Biomes;

/// <summary>
/// 群系过渡算法。参考 TerraCraft TransitionProxies。
/// 在群系边界处，上方保持当前群系，下方替换为相邻群系。
/// 分割线深度由过渡函数决定。
/// </summary>
public static class BiomeTransition
{
	/// <summary>
	/// 计算垂直分割线深度。参考 TerraCraft getTransitionLevel_Liner/Parabola/Discrete。
	/// </summary>
	/// <param name="type">过渡类型枚举</param>
	/// <param name="noise">确定性噪声值 [-1, 1]</param>
	/// <param name="distance">到边界的距离（格数）</param>
	/// <returns>分割线深度（从地表向下偏移的格数）</returns>
	public static int GetTransitionDepth(BiomeTransitionType type, double noise, int distance)
	{
		return type switch
		{
			BiomeTransitionType.Parabola => (int)(noise * 2 + distance * distance * 0.01),
			BiomeTransitionType.Discrete => (int)(noise * 2 + distance * 0.5),
			_ => (int)(noise * 2 + distance) // Linear
		};
	}
}