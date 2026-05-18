namespace TerrariaInfiniteWorld.Core.Segments;

public sealed class VanillaSegmentEvilRandomizer : IVanillaSegmentEvilProvider
{
	private readonly int _worldSeed;
	private readonly VanillaSegmentEvil _firstSegmentEvil;
	private readonly VanillaSegmentEvilMode _mode;
	private readonly bool _crimsonLeft;

	public VanillaSegmentEvilRandomizer(int worldSeed, bool firstSegmentCrimson)
		: this(worldSeed, firstSegmentCrimson, VanillaSegmentEvilMode.Single, false)
	{
	}

	public VanillaSegmentEvilRandomizer(int worldSeed, bool firstSegmentCrimson, VanillaSegmentEvilMode mode, bool crimsonLeft)
	{
		_worldSeed = worldSeed;
		_firstSegmentEvil = firstSegmentCrimson ? VanillaSegmentEvil.Crimson : VanillaSegmentEvil.Corruption;
		_mode = mode;
		_crimsonLeft = crimsonLeft;
	}

	public VanillaSegmentEvilMode Mode => _mode;

	public VanillaSegmentEvil GetSegmentEvil(long segmentIndex)
	{
		if (segmentIndex == 0)
		{
			return _firstSegmentEvil;
		}

		if (_mode == VanillaSegmentEvilMode.Dual)
		{
			return GetDualEvil(segmentIndex);
		}

		return (VanillaSegmentSeed.Derive(_worldSeed, segmentIndex) & 1) == 0
			? VanillaSegmentEvil.Corruption
			: VanillaSegmentEvil.Crimson;
	}

	private VanillaSegmentEvil GetDualEvil(long segmentIndex)
	{
		bool leftSide = segmentIndex < 0;
		bool isCrimsonSide = leftSide == _crimsonLeft;
		int hash = VanillaSegmentSeed.Derive(_worldSeed, segmentIndex);
		bool swap = (hash & 7) == 0;
		if (swap)
		{
			isCrimsonSide = !isCrimsonSide;
		}

		return isCrimsonSide ? VanillaSegmentEvil.Crimson : VanillaSegmentEvil.Corruption;
	}
}
