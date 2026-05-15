namespace TerrariaInfiniteWorld.Core.Segments;

public sealed class VanillaSegmentEvilRandomizer : IVanillaSegmentEvilProvider
{
	private readonly int _worldSeed;
	private readonly VanillaSegmentEvil _firstSegmentEvil;

	public VanillaSegmentEvilRandomizer(int worldSeed, bool firstSegmentCrimson)
	{
		_worldSeed = worldSeed;
		_firstSegmentEvil = firstSegmentCrimson ? VanillaSegmentEvil.Crimson : VanillaSegmentEvil.Corruption;
	}

	public VanillaSegmentEvil GetSegmentEvil(long segmentIndex)
	{
		if (segmentIndex == 0)
		{
			return _firstSegmentEvil;
		}

		return (VanillaSegmentSeed.Derive(_worldSeed, segmentIndex) & 1) == 0
			? VanillaSegmentEvil.Corruption
			: VanillaSegmentEvil.Crimson;
	}
}
