using System;

namespace TerrariaInfiniteWorld.Core.Segments;

/// <summary>
/// segment 几何参数：原版世界宽度、重叠宽度和核心宽度。
/// CoreWidth = WorldWidth - OverlapWidth * 2。
/// </summary>
public sealed class VanillaSegmentSettings
{
    public VanillaSegmentSettings(int worldWidth, int overlapWidth)
    {
        if (worldWidth <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(worldWidth));
        }

        if (overlapWidth < 0 || overlapWidth * 2 >= worldWidth)
        {
            throw new ArgumentOutOfRangeException(nameof(overlapWidth));
        }

        WorldWidth = worldWidth;
        OverlapWidth = overlapWidth;
        CoreWidth = worldWidth - overlapWidth * 2;
    }

    public int WorldWidth { get; }

    public int OverlapWidth { get; }

    public int CoreWidth { get; }
}
