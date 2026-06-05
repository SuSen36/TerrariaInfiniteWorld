using System.Collections.Generic;

namespace TerrariaInfiniteWorld.Core.Generation;

/// <summary>
/// 世界级特征描述。记录一个跨 chunk 的大型生成特征的位置和范围。
/// </summary>
public sealed record WorldFeature(string Name, long CenterGlobalX, int BoundingRadius);

/// <summary>
/// 世界级特征注册表。存储所有已预计算的世界级特征位置，
/// 并支持按 globalX 范围查询重叠的特征。
/// <para/>
/// 用于 chunk 过滤执行：每个 chunk 只执行与该 chunk 范围重叠的世界级特征。
/// </summary>
public sealed class WorldFeatureRegistry
{
	private readonly List<WorldFeature> _features = new();

	/// <summary>注册一个世界级特征。</summary>
	public void Register(WorldFeature feature) => _features.Add(feature);

	/// <summary>查询与指定 globalX 范围重叠的所有特征。</summary>
	public List<WorldFeature> QueryOverlapping(long minX, long maxX)
	{
		var result = new List<WorldFeature>();
		foreach (WorldFeature feature in _features)
		{
			long featureMin = feature.CenterGlobalX - feature.BoundingRadius;
			long featureMax = feature.CenterGlobalX + feature.BoundingRadius;
			if (featureMin <= maxX && featureMax >= minX)
			{
				result.Add(feature);
			}
		}
		return result;
	}

	/// <summary>查询与指定 globalX 范围重叠的指定名称的特征。</summary>
	public List<WorldFeature> QueryOverlapping(long minX, long maxX, string name)
	{
		var result = new List<WorldFeature>();
		foreach (WorldFeature feature in _features)
		{
			if (feature.Name != name)
				continue;
			long featureMin = feature.CenterGlobalX - feature.BoundingRadius;
			long featureMax = feature.CenterGlobalX + feature.BoundingRadius;
			if (featureMin <= maxX && featureMax >= minX)
			{
				result.Add(feature);
			}
		}
		return result;
	}

	/// <summary>查找指定名称的第一个特征，未找到返回 null。</summary>
	public WorldFeature? Find(string name)
	{
		foreach (WorldFeature feature in _features)
		{
			if (feature.Name == name)
				return feature;
		}
		return null;
	}

	/// <summary>清除所有已注册的特征。</summary>
	public void Clear() => _features.Clear();
}