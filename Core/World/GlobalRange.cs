using System;

namespace TerrariaInfiniteWorld.Core.World;

/// <summary>
/// Inclusive horizontal range in global tile coordinates.
/// </summary>
public readonly struct GlobalRange
{
	public GlobalRange(long leftInclusive, long rightInclusive)
	{
		if (rightInclusive < leftInclusive)
		{
			throw new ArgumentOutOfRangeException(nameof(rightInclusive));
		}

		LeftInclusive = leftInclusive;
		RightInclusive = rightInclusive;
	}

	public long LeftInclusive { get; }

	public long RightInclusive { get; }

	public long Width => RightInclusive - LeftInclusive + 1L;

	public bool Contains(long globalX)
	{
		return globalX >= LeftInclusive && globalX <= RightInclusive;
	}
}
