using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.World;
using Xunit;

namespace TerrariaInfiniteWorld.Tests;

public sealed class FileChunkStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "tiw-tests-" + Guid.NewGuid());

    [Fact]
    public void ItSavesAndLoadsNegativeChunkCoordinates()
    {
        FileChunkStore store = new(_directory);
        ChunkCoord coord = new(-33, -1);
        ChunkData chunk = new(coord, 1, 1);
        chunk[0, 0] = new TileSnapshot
        {
            HasTile = true,
            TileType = 7
        };

        store.Save(chunk);
        ChunkData? loaded = store.Load(coord);

        Assert.NotNull(loaded);
        Assert.Equal((ushort)7, loaded[0, 0].TileType);
        Assert.False(chunk.Dirty);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
