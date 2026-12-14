using System;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    [Flags]
    internal enum Edge : byte { None = 0, Up = 1, Down = 2, Left = 4, Right = 8 }
    private const int Air = -1, DirtMerge = -2, Same = 1;

    // KillTile 只给已挖空的中心传 resetFrame，前缀内实心邻格沿用变体 0。
    private static (short X, short Y, Edge Merged) WaveFrame(int up, int down, int left, int right,
        int upLeft, int upRight, int downLeft, int downRight)
    {
        return (up, down, left, right) switch
        {
            (DirtMerge, Same, Same, Same) => (144, 108, Edge.Up),
            (Same, DirtMerge, Same, Same) => (144, 90, Edge.Down),
            (Same, Same, DirtMerge, Same) => (162, 126, Edge.Left),
            (Same, Same, Same, DirtMerge) => (144, 126, Edge.Right),
            (DirtMerge, Same, DirtMerge, Same) => (36, 90, Edge.Up | Edge.Left),
            (DirtMerge, Same, Same, DirtMerge) => (54, 90, Edge.Up | Edge.Right),
            (Same, DirtMerge, DirtMerge, Same) => (36, 108, Edge.Down | Edge.Left),
            (Same, DirtMerge, Same, DirtMerge) => (54, 108, Edge.Down | Edge.Right),
            (Same, Same, DirtMerge, DirtMerge) => (180, 126, Edge.Left | Edge.Right),
            (DirtMerge, DirtMerge, Same, Same) => (144, 180, Edge.Up | Edge.Down),
            (DirtMerge, Same, DirtMerge, DirtMerge) => (198, 90, Edge.Up | Edge.Left | Edge.Right),
            (Same, DirtMerge, DirtMerge, DirtMerge) => (198, 144, Edge.Down | Edge.Left | Edge.Right),
            (DirtMerge, DirtMerge, Same, DirtMerge) => (216, 144, Edge.Up | Edge.Down | Edge.Right),
            (DirtMerge, DirtMerge, DirtMerge, Same) => (216, 90, Edge.Up | Edge.Down | Edge.Left),
            (DirtMerge, DirtMerge, DirtMerge, DirtMerge) => (108, 198, Edge.Up | Edge.Down | Edge.Left | Edge.Right),
            (Air, DirtMerge, Same, Same) => (234, 0, Edge.Down),
            (DirtMerge, Air, Same, Same) => (234, 18, Edge.Up),
            (Same, Same, Air, DirtMerge) => (234, 36, Edge.Right),
            (Same, Same, DirtMerge, Air) => (234, 54, Edge.Left),
            (DirtMerge, Same, Air, Same) => (72, 144, Edge.Up),
            (Same, DirtMerge, Air, Same) => (72, 90, Edge.Down),
            (DirtMerge, Same, Same, Air) => (90, 144, Edge.Up),
            (Same, DirtMerge, Same, Air) => (90, 90, Edge.Down),
            (Air, Same, DirtMerge, Same) => (0, 198, Edge.Left),
            (Air, Same, Same, DirtMerge) => (54, 198, Edge.Right),
            (Same, Air, DirtMerge, Same) => (0, 216, Edge.Left),
            (Same, Air, Same, DirtMerge) => (54, 216, Edge.Right),
            (DirtMerge, DirtMerge, Air, Air) => (108, 216, Edge.Up | Edge.Down),
            (DirtMerge, Same, Air, Air) => (126, 144, Edge.Up),
            (Same, DirtMerge, Air, Air) => (126, 90, Edge.Down),
            (Air, Air, DirtMerge, DirtMerge) => (162, 198, Edge.Left | Edge.Right),
            (Air, Air, DirtMerge, Same) => (0, 252, Edge.Left),
            (Air, Air, Same, DirtMerge) => (54, 252, Edge.Right),
            (DirtMerge, Air, Air, Air) => (108, 144, Edge.Up),
            (Air, DirtMerge, Air, Air) => (108, 90, Edge.Down),
            (Air, Air, DirtMerge, Air) => (0, 234, Edge.Left),
            (Air, Air, Air, DirtMerge) => (54, 234, Edge.Right),
            (Same, Same, Same, Same) when downRight == DirtMerge => (0, 90, Edge.None),
            (Same, Same, Same, Same) when downLeft == DirtMerge => (18, 90, Edge.None),
            (Same, Same, Same, Same) when upRight == DirtMerge => (0, 108, Edge.None),
            (Same, Same, Same, Same) when upLeft == DirtMerge => (18, 108, Edge.None),
            (Same, Same, Same, Same) when upLeft != Same && upRight != Same => (108, 18, Edge.None),
            (Same, Same, Same, Same) when downLeft != Same && downRight != Same => (108, 36, Edge.None),
            (Same, Same, Same, Same) when upLeft != Same && downLeft != Same => (180, 0, Edge.None),
            (Same, Same, Same, Same) when upRight != Same && downRight != Same => (198, 0, Edge.None),
            (Same, Same, Same, Same) => (18, 18, Edge.None),
            (not Same, Same, Same, Same) => (18, 0, Edge.None),
            (Same, not Same, Same, Same) => (18, 36, Edge.None),
            (Same, Same, not Same, Same) => (0, 0, Edge.None),
            (Same, Same, Same, not Same) => (72, 0, Edge.None),
            (not Same, Same, not Same, Same) => (0, 54, Edge.None),
            (not Same, Same, Same, not Same) => (18, 54, Edge.None),
            (Same, not Same, not Same, Same) => (0, 72, Edge.None),
            (Same, not Same, Same, not Same) => (18, 72, Edge.None),
            (Same, Same, not Same, not Same) => (90, 0, Edge.None),
            (not Same, not Same, Same, Same) => (108, 72, Edge.None),
            (not Same, Same, not Same, not Same) => (108, 0, Edge.None),
            (Same, not Same, not Same, not Same) => (108, 54, Edge.None),
            (not Same, not Same, not Same, Same) => (162, 0, Edge.None),
            (not Same, not Same, Same, not Same) => (216, 0, Edge.None),
            (not Same, not Same, not Same, not Same) => (162, 54, Edge.None),
        };
    }
}
