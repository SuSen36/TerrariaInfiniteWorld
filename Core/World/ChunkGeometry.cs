using System;

namespace TerrariaInfiniteWorld.Core.World;

/// <summary>
/// chunk 几何工具类。定义 chunk 默认尺寸（200×150），
/// 提供全局坐标↔chunk 坐标的转换，以及 FloorDiv/FloorMod 负数安全运算。
/// </summary>
public sealed class ChunkGeometry
{
    /// <summary>默认 chunk 宽度（图格），与 Terraria 网络 section 对齐。</summary>
    public const int DefaultWidth = 200;
    /// <summary>默认 chunk 高度（图格）。</summary>
    public const int DefaultHeight = 150;

    public ChunkGeometry(int width = DefaultWidth, int height = DefaultHeight)
    {
        if (width <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width));
        }

        if (height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(height));
        }

        Width = width;
        Height = height;
    }

    public int Width { get; }

    public int Height { get; }

    public ChunkCoord GetChunkCoord(long globalTileX, int tileY)
    {
        return new ChunkCoord(FloorDiv(globalTileX, Width), FloorDiv(tileY, Height));
    }

    public int GetLocalX(long globalTileX)
    {
        return FloorMod(globalTileX, Width);
    }

    public int GetLocalY(int tileY)
    {
        return FloorMod(tileY, Height);
    }

    public long GetChunkStartX(ChunkCoord coord)
    {
        return coord.X * Width;
    }

    public int GetChunkStartY(ChunkCoord coord)
    {
        return checked(coord.Y * Height);
    }

    public static long FloorDiv(long value, int divisor)
    {
        long quotient = value / divisor;
        long remainder = value % divisor;
        return remainder < 0 ? quotient - 1 : quotient;
    }

    public static int FloorDiv(int value, int divisor)
    {
        int quotient = value / divisor;
        int remainder = value % divisor;
        return remainder < 0 ? quotient - 1 : quotient;
    }

    public static int FloorMod(long value, int divisor)
    {
        long result = value % divisor;
        return (int)(result < 0 ? result + divisor : result);
    }

    public static int FloorMod(int value, int divisor)
    {
        int result = value % divisor;
        return result < 0 ? result + divisor : result;
    }
}
