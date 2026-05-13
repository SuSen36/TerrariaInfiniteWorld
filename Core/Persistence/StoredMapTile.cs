namespace TerrariaInfiniteWorld.Core.Persistence;

public sealed class StoredMapTile
{
    public long GlobalX { get; set; }

    public int Y { get; set; }

    public ushort Type { get; set; }

    public byte Light { get; set; }

    public byte Color { get; set; }

    public byte[] Data { get; set; } = System.Array.Empty<byte>();
}
