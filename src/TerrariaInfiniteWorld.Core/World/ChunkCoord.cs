namespace TerrariaInfiniteWorld.Core.World;

public readonly record struct ChunkCoord(long X, int Y)
{
    public override string ToString() => $"{X}.{Y}";
}
