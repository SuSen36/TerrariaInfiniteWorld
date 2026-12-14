using System.Drawing;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal (GlobalTilePosition TopLeft, GlobalTilePosition BottomRight, int Rooms, GlobalTilePosition Altar)? TempleState { get; set; }

    internal sealed partial class BatchField
    {
        internal Point TempleOrigin { get; set; }
        internal Rectangle TempleBounds { get; set; }
        internal Rectangle TempleWriteBounds { get; set; }
        internal int TempleRooms { get; set; }
        internal int TempleAltarX { get; set; }
        internal int TempleAltarY { get; set; }
    }
}
