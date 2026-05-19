namespace TerrariaInfiniteWorld.Core.World;

/// <summary>
/// Chunk coordinate using a long horizontal index for infinite traversal.
/// </summary>
public readonly record struct ChunkCoord(long X, int Y)
{
    public override string ToString() => $"{X}.{Y}";
}
