using TerrariaInfiniteWorld.Core.World;
using Xunit;

namespace TerrariaInfiniteWorld.Tests;

public sealed class ChunkGeometryTests
{
    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(199, 0, 199)]
    [InlineData(200, 1, 0)]
    [InlineData(-1, -1, 199)]
    [InlineData(-200, -1, 0)]
    [InlineData(-201, -2, 199)]
    public void ItMapsGlobalXToFloorDividedChunks(long globalX, long expectedChunkX, int expectedLocalX)
    {
        ChunkGeometry geometry = new();

        ChunkCoord coord = geometry.GetChunkCoord(globalX, 0);

        Assert.Equal(expectedChunkX, coord.X);
        Assert.Equal(expectedLocalX, geometry.GetLocalX(globalX));
    }
}
