using System;

namespace TerrariaInfiniteWorld.Core.Segments;

public sealed class VanillaSegmentSettings
{
    public VanillaSegmentSettings(int sandboxWidth, int overlapWidth)
    {
        if (sandboxWidth <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sandboxWidth));
        }

        if (overlapWidth < 0 || overlapWidth * 2 >= sandboxWidth)
        {
            throw new ArgumentOutOfRangeException(nameof(overlapWidth));
        }

        SandboxWidth = sandboxWidth;
        OverlapWidth = overlapWidth;
        CoreWidth = sandboxWidth - overlapWidth * 2;
    }

    public int SandboxWidth { get; }

    public int OverlapWidth { get; }

    public int CoreWidth { get; }
}
