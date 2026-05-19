using System;
using System.Collections.Generic;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.WorldFeatures;

/// <summary>
/// 全局世界特征集合。管理所有已注册的世界特征，提供查找、添加、
/// 移除、坐标重映射和布局验证功能。
/// </summary>
// TODO: 按 ID 的线性查找（TryFind）在特征数量增多时效率低，可引入 Dictionary 索引
public sealed class GlobalWorldFeatureSet
{
	private readonly List<GlobalWorldFeature> _features = new();

	public IReadOnlyList<GlobalWorldFeature> Features => _features;

	public bool HasFeatures => _features.Count > 0;

	public void ReplaceAll(IEnumerable<GlobalWorldFeature> features)
	{
		_features.Clear();
		_features.AddRange(features);
	}

	public void AddOrReplace(GlobalWorldFeature feature)
	{
		for (int i = 0; i < _features.Count; i++)
		{
			if (_features[i].Id == feature.Id)
			{
				_features[i] = feature;
				return;
			}
		}

		_features.Add(feature);
	}

	public bool Contains(string id)
	{
		foreach (GlobalWorldFeature feature in _features)
		{
			if (feature.Id == id)
			{
				return true;
			}
		}

		return false;
	}

	public bool Remove(string id)
	{
		for (int i = 0; i < _features.Count; i++)
		{
			if (_features[i].Id != id)
			{
				continue;
			}

			_features.RemoveAt(i);
			return true;
		}

		return false;
	}

	public int RemoveWhere(Predicate<GlobalWorldFeature> predicate)
	{
		int removed = 0;
		for (int i = _features.Count - 1; i >= 0; i--)
		{
			if (!predicate(_features[i]))
			{
				continue;
			}

			_features.RemoveAt(i);
			removed++;
		}

		return removed;
	}

	public bool TryFind(string id, out GlobalWorldFeature feature)
	{
		foreach (GlobalWorldFeature candidate in _features)
		{
			if (candidate.Id != id)
			{
				continue;
			}

			feature = candidate;
			return true;
		}

		feature = null;
		return false;
	}

	public bool TryMapFeatureColumn(long globalX, int sourceWorldWidth, int overlapWidth, int coreWidth, out int sourceX)
	{
		foreach (GlobalWorldFeature feature in _features)
		{
			if (!feature.IsSourceIsolated)
			{
				continue;
			}

			if (feature.ContainsGlobalX(globalX))
			{
				sourceX = MapFeatureColumn(feature, globalX);
				return true;
			}

			if (TryMapRepeatedFeatureColumn(feature, globalX, sourceWorldWidth, overlapWidth, coreWidth, out sourceX))
			{
				return true;
			}
		}

		sourceX = 0;
		return false;
	}

	private static bool TryMapRepeatedFeatureColumn(GlobalWorldFeature feature, long globalX, int sourceWorldWidth, int overlapWidth, int coreWidth, out int sourceX)
	{
		sourceX = 0;
		if (sourceWorldWidth <= 0 || coreWidth <= 0 || feature.GlobalRange.Width <= 0 || feature.SourceRange.Width <= 0)
		{
			return false;
		}

		long repeatedSourceX = overlapWidth + ChunkGeometry.FloorMod(globalX, coreWidth);
		if (repeatedSourceX < 0 || repeatedSourceX >= sourceWorldWidth || !feature.ContainsGlobalX(repeatedSourceX))
		{
			return false;
		}

		sourceX = MapFeatureColumn(feature, repeatedSourceX);
		return true;
	}

	private static int MapFeatureColumn(GlobalWorldFeature feature, long globalX)
	{
		if (feature.Kind == GlobalWorldFeatureKind.Ocean)
		{
			return MapOceanFeatureColumn(feature, globalX);
		}

		return MapRepeatingFeatureColumn(feature, globalX);
	}

	private static int MapOceanFeatureColumn(GlobalWorldFeature feature, long globalX)
	{
		if (feature.Side == GlobalWorldFeatureSide.Left)
		{
			long distanceFromEdge = Math.Abs(globalX - feature.SourceRange.LeftInclusive);
			return checked((int)Math.Min(feature.SourceRange.RightInclusive, feature.SourceRange.LeftInclusive + distanceFromEdge));
		}

		if (feature.Side == GlobalWorldFeatureSide.Right)
		{
			long distanceFromEdge = Math.Abs(feature.SourceRange.RightInclusive - globalX);
			return checked((int)Math.Max(feature.SourceRange.LeftInclusive, feature.SourceRange.RightInclusive - distanceFromEdge));
		}

		return MapRepeatingFeatureColumn(feature, globalX);
	}

	private static int MapRepeatingFeatureColumn(GlobalWorldFeature feature, long globalX)
	{
		int sourceWidth = checked((int)feature.SourceRange.Width);
		long relativeX = globalX - feature.GlobalRange.LeftInclusive;
		return checked((int)(feature.SourceRange.LeftInclusive + ChunkGeometry.FloorMod(relativeX, sourceWidth)));
	}

	public bool IsIsolatedSourceColumn(int sourceX)
	{
		foreach (GlobalWorldFeature feature in _features)
		{
			if (feature.ContainsSourceX(sourceX))
			{
				return true;
			}
		}

		return false;
	}

	public int RemapAwayFromIsolatedSourceColumn(int sourceX, int sourceWorldWidth, long targetGlobalX)
	{
		if (sourceWorldWidth <= 0 || !IsIsolatedSourceColumn(sourceX))
		{
			return sourceX;
		}

		int start = ChunkGeometry.FloorMod(sourceX + 97 + ChunkGeometry.FloorMod(targetGlobalX, sourceWorldWidth), sourceWorldWidth);
		for (int offset = 0; offset < sourceWorldWidth; offset++)
		{
			int right = ChunkGeometry.FloorMod(start + offset, sourceWorldWidth);
			if (!IsIsolatedSourceColumn(right))
			{
				return right;
			}

			int left = ChunkGeometry.FloorMod(start - offset, sourceWorldWidth);
			if (!IsIsolatedSourceColumn(left))
			{
				return left;
			}
		}

		return sourceX;
	}

	public bool ValidateRequiredFirstViews(int sourceWorldWidth)
	{
		foreach (GlobalWorldFeature feature in _features)
		{
			if (!feature.RequiresFirstView)
			{
				continue;
			}

			if (feature.GlobalRange.Width <= 0 || feature.SourceRange.Width <= 0)
			{
				return false;
			}

			if (!IsFarSide(feature.GlobalRange, sourceWorldWidth))
			{
				return false;
			}
		}

		return true;
	}

	public bool ValidateVanillaFeatureLayout(int sourceWorldWidth)
	{
		return ValidateRequiredFirstViews(sourceWorldWidth) && ValidateSymmetricOceans(sourceWorldWidth);
	}

	private bool ValidateSymmetricOceans(int sourceWorldWidth)
	{
		return IsSymmetricOcean(FindFeature("terraria:ocean:left"), GlobalWorldFeatureSide.Left, sourceWorldWidth) &&
			IsSymmetricOcean(FindFeature("terraria:ocean:right"), GlobalWorldFeatureSide.Right, sourceWorldWidth);
	}

	private GlobalWorldFeature? FindFeature(string id)
	{
		return TryFind(id, out GlobalWorldFeature feature) ? feature : null;
	}

	private static bool IsSymmetricOcean(GlobalWorldFeature? feature, GlobalWorldFeatureSide side, int sourceWorldWidth)
	{
		if (feature == null || sourceWorldWidth <= 0 || feature.Kind != GlobalWorldFeatureKind.Ocean || feature.Side != side || !feature.IsSourceIsolated || feature.Status != GlobalWorldFeatureStatus.Generated)
		{
			return false;
		}

		long sourceWidth = feature.SourceRange.Width;
		if (sourceWidth <= 0 || sourceWidth > sourceWorldWidth || feature.GlobalRange.Width != sourceWidth * 2L - 1L)
		{
			return false;
		}

		if (side == GlobalWorldFeatureSide.Left)
		{
			return feature.SourceRange.LeftInclusive == 0 &&
				feature.SourceRange.RightInclusive == sourceWidth - 1L &&
				feature.GlobalRange.LeftInclusive == -(sourceWidth - 1L) &&
				feature.GlobalRange.RightInclusive == sourceWidth - 1L;
		}

		return feature.SourceRange.RightInclusive == sourceWorldWidth - 1L &&
			feature.SourceRange.LeftInclusive == sourceWorldWidth - sourceWidth &&
			feature.GlobalRange.LeftInclusive == feature.SourceRange.LeftInclusive &&
			feature.GlobalRange.RightInclusive == sourceWorldWidth + sourceWidth - 2L;
	}

	private static bool IsFarSide(GlobalRange range, int sourceWorldWidth)
	{
		long farBandWidth = Math.Max(1, sourceWorldWidth / 3L);
		return range.LeftInclusive <= farBandWidth || range.RightInclusive >= sourceWorldWidth - farBandWidth - 1L;
	}
}
