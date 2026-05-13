using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Worldgen;

public sealed class RedirectedWorldgenContext
{
	public RedirectedWorldgenContext(long windowOriginX, int windowWidth, int worldHeight, GlobalRange generationRange, int overlapWidth, int worldSeed)
	{
		WindowOriginX = windowOriginX;
		WindowWidth = windowWidth;
		WorldHeight = worldHeight;
		GenerationRange = generationRange;
		OverlapWidth = overlapWidth;
		WorldSeed = worldSeed;
	}

	public long WindowOriginX { get; }

	public int WindowWidth { get; }

	public int WorldHeight { get; }

	public GlobalRange GenerationRange { get; }

	public int OverlapWidth { get; }

	public int WorldSeed { get; }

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
}
