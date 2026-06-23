using System;

namespace TerrariaInfiniteWorld.Core.World;

/// <summary>
/// 滑动视口窗口。表示当前在原版世界数组上的活跃区域，
/// OriginX 为全局 X 偏移，Width/Height 为原版世界尺寸。
/// </summary>
public sealed class ActiveWindow
{
    public ActiveWindow(long originX, int width, int height, int chunkWidth)
    {
        if (width <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width));
        }

        if (height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(height));
        }

        if (chunkWidth <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(chunkWidth));
        }

        if (width % chunkWidth != 0)
        {
            throw new ArgumentException("ActiveWindow width must be chunk-aligned.", nameof(width));
        }

        if (ChunkGeometry.FloorMod(originX, chunkWidth) != 0)
        {
            throw new ArgumentException("ActiveWindow origin must be chunk-aligned.", nameof(originX));
        }

        OriginX = originX;
        Width = width;
        Height = height;
        ChunkWidth = chunkWidth;
    }

    /// <summary>
    /// Global tile X represented by local tile X zero.
    /// </summary>
    public long OriginX { get; private set; }

    public int Width { get; }

    public int Height { get; }

    public int ChunkWidth { get; }

    public long RightExclusive => OriginX + Width;

    public long ToGlobalX(int localX)
    {
        if (localX < 0 || localX >= Width)
        {
            throw new ArgumentOutOfRangeException(nameof(localX));
        }

        return OriginX + localX;
    }

    public int ToLocalX(long globalX)
    {
        long localX = globalX - OriginX;
        if (localX < int.MinValue || localX > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(globalX));
        }

        return (int)localX;
    }

    public bool ContainsLocal(int localX, int localY)
    {
        return localX >= 0 && localX < Width && localY >= 0 && localY < Height;
    }

    public bool ContainsGlobal(long globalX, int tileY)
    {
        return globalX >= OriginX && globalX < RightExclusive && tileY >= 0 && tileY < Height;
    }

    public void MoveOrigin(long newOriginX)
    {
        if (ChunkGeometry.FloorMod(newOriginX, ChunkWidth) != 0)
        {
            throw new ArgumentException("ActiveWindow origin must be chunk-aligned.", nameof(newOriginX));
        }

        OriginX = newOriginX;
    }
}
