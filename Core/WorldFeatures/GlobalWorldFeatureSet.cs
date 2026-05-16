using System;
using System.Collections.Generic;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.WorldFeatures;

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

	public bool TryMapFeatureColumn(long globalX, out int sourceX)
	{
		foreach (GlobalWorldFeature feature in _features)
		{
			if (!feature.IsSourceIsolated || !feature.ContainsGlobalX(globalX))
			{
				continue;
			}

			int sourceWidth = checked((int)feature.SourceRange.Width);
			long relativeX = globalX - feature.GlobalRange.LeftInclusive;
			sourceX = checked((int)(feature.SourceRange.LeftInclusive + ChunkGeometry.FloorMod(relativeX, sourceWidth)));
			return true;
		}

		sourceX = 0;
		return false;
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

	private static bool IsFarSide(GlobalRange range, int sourceWorldWidth)
	{
		long farBandWidth = Math.Max(1, sourceWorldWidth / 3L);
		return range.LeftInclusive <= farBandWidth || range.RightInclusive >= sourceWorldWidth - farBandWidth - 1L;
	}
}
