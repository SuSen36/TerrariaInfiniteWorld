using System.Collections.Generic;
using System.Drawing;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal sealed partial class BatchField
    {
        internal int HouseBastStatues;

        internal bool _placingCaveHouses;
        internal bool FramingCaveHouses => _placingCaveHouses;

        internal sealed record CaveHouseInput(IReadOnlyList<Rectangle> Protected, Rectangle DesertHive, IReadOnlyList<Point> Statues, IReadOnlySet<int> Trapped, ushort CrackedBrick, int BastCount, int BastLimit);
    }
}
