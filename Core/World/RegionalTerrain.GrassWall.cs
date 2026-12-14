using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal (int Count, int Limit)? GrassWallCount { get; set; }

    private sealed partial class BatchField
    {
        private const int DirtCountLimit = GrassWallPass.DirtCountLimit;

        public bool DecorationSolid(int x, int y)
        {
            TileSnapshot tile = Cell(x, y);
            return DecorationMaterialSolid(tile.TileType) && tile.HasTile && !tile.Inactive && !tile.HalfBlock && tile.Slope == 0;
        }
    }
}
