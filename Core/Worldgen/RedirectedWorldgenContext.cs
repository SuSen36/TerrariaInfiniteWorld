using TerrariaInfiniteWorld.Core.Segments;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Worldgen;

/// <summary>
/// 重定向世界生成上下文。携带目标生成范围、窗口位置、重叠宽度等参数，
/// 供 GenPass 在正确的全局范围内运行。
/// </summary>
public sealed class RedirectedWorldgenContext
{
	public RedirectedWorldgenContext(long windowOriginX, int windowWidth, int worldHeight, GlobalRange generationRange, int overlapWidth, int worldSeed, long segmentIndex, VanillaSegmentEvil targetEvil)
	{
		WindowOriginX = windowOriginX;
		WindowWidth = windowWidth;
		WorldHeight = worldHeight;
		GenerationRange = generationRange;
		OverlapWidth = overlapWidth;
		WorldSeed = worldSeed;
		SegmentIndex = segmentIndex;
		TargetEvil = targetEvil;
	}

	public long WindowOriginX { get; }

	public int WindowWidth { get; }

	public int WorldHeight { get; }

	public GlobalRange GenerationRange { get; }

	public int OverlapWidth { get; }

	public int WorldSeed { get; }

	public long SegmentIndex { get; }

	public VanillaSegmentEvil TargetEvil { get; }

	public int WritableLeftLocalX => ClampGlobalToLocalX(GenerationRange.LeftInclusive - OverlapWidth);

	public int WritableRightLocalX => ClampGlobalToLocalX(GenerationRange.RightInclusive + OverlapWidth);

	public long LocalToGlobalX(int localX)
	{
		return WindowOriginX + localX;
	}

	public int GlobalToLocalX(long globalX)
	{
		return checked((int)(globalX - WindowOriginX));
	}

	public bool ContainsLocalX(int localX)
	{
		return localX >= 0 && localX < WindowWidth;
	}

	public bool ContainsGlobalX(long globalX)
	{
		return globalX >= WindowOriginX && globalX < WindowOriginX + WindowWidth;
	}

	public bool IntersectsLocalX(int localX)
	{
		if (!ContainsLocalX(localX))
		{
			return false;
		}

		return GenerationRange.Contains(LocalToGlobalX(localX));
	}

	public bool IntersectsWritableLocalX(int localX)
	{
		return localX >= WritableLeftLocalX && localX <= WritableRightLocalX;
	}

	private int ClampGlobalToLocalX(long globalX)
	{
		long localX = globalX - WindowOriginX;
		if (localX <= 0)
		{
			return 0;
		}

		if (localX >= WindowWidth)
		{
			return WindowWidth - 1;
		}

		return checked((int)localX);
	}
}
