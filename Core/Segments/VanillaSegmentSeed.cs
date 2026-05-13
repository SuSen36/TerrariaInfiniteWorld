namespace TerrariaInfiniteWorld.Core.Segments;

public static class VanillaSegmentSeed
{
    public static int Derive(int worldSeed, long segmentIndex)
    {
        unchecked
        {
            long value = worldSeed;
            value ^= segmentIndex * -7046029254386353131L;
            value = (value ^ (value >> 30)) * -4658895280553007687L;
            value = (value ^ (value >> 27)) * -7723592293110705685L;
            value ^= value >> 31;
            return (int)(value & int.MaxValue);
        }
    }
}
