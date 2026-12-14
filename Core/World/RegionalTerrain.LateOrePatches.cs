using System.Collections.Generic;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal sealed partial class BatchField
    {
        internal readonly List<int> OrePatches=new();
        internal int _lateCopper, _lateIron;
        internal bool LateSolidTile(int x, int y)
        {
            TileSnapshot tile = Cell(x,y);
            return tile.HasTile && !tile.Inactive && !tile.HalfBlock && tile.Slope == 0 && LateSolid(tile.TileType) && !_settings.StructureRules.IsPlatform(tile.TileType);
        }
    }
}
