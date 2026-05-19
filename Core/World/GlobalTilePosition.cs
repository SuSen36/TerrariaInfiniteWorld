namespace TerrariaInfiniteWorld.Core.World;

/// <summary>
/// Tile position that remains stable as the active window moves.
/// </summary>
public readonly record struct GlobalTilePosition(long X, int Y);
