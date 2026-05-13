using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.World;
using Xunit;

namespace TerrariaInfiniteWorld.Tests;

public sealed class ChunkSerializerTests
{
    [Fact]
    public void ItRoundTripsChunkTiles()
    {
        ChunkData chunk = new(new ChunkCoord(-3, 2), 2, 2)
        {
            Generated = true
        };
        chunk[1, 0] = new TileSnapshot
        {
            HasTile = true,
            TileType = 1,
            WallType = 2,
            FrameX = 18,
            FrameY = 36,
            TileColor = 3,
            WallColor = 4,
            LiquidAmount = 128,
            LiquidKind = LiquidKind.Shimmer,
            Slope = 2,
            HalfBlock = true,
            WireRed = true,
            WireYellow = true,
            Actuator = true,
            FullbrightWall = true
        };

        using MemoryStream stream = new();
        ChunkSerializer.Write(stream, chunk);
        stream.Position = 0;

        ChunkData loaded = ChunkSerializer.Read(stream);

        Assert.Equal(chunk.Coord, loaded.Coord);
        Assert.True(loaded.Generated);
        TileSnapshot tile = loaded[1, 0];
        Assert.True(tile.HasTile);
        Assert.Equal((ushort)1, tile.TileType);
        Assert.Equal((ushort)2, tile.WallType);
        Assert.Equal((short)18, tile.FrameX);
        Assert.Equal((short)36, tile.FrameY);
        Assert.Equal((byte)128, tile.LiquidAmount);
        Assert.Equal(LiquidKind.Shimmer, tile.LiquidKind);
        Assert.True(tile.HalfBlock);
        Assert.True(tile.WireRed);
        Assert.True(tile.WireYellow);
        Assert.True(tile.Actuator);
        Assert.True(tile.FullbrightWall);
        Assert.False(loaded.Dirty);
    }
}
