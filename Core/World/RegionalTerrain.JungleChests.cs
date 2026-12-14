using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal readonly List<(GlobalTilePosition Center, GlobalTilePosition TopLeft, int Width, int Height)> JungleHuts = new();

    internal sealed partial class BatchField
    {
        internal List<Point> JungleChestCenters { get; } = new();

        internal bool CanPlaceJungleStructure(Rectangle area, int padding)
        {
            Rectangle search = Rectangle.Inflate(area, padding, padding);
            bool allowed = search.Left >= 0 && search.Top >= 0 && search.Right < _settings.Width && search.Bottom < _settings.Height;
            foreach (BatchField prior in _region._batch.OfType<BatchField>())
            {
                if (!allowed) break;
                if (!prior.ShimmerCenter.HasValue && prior.HiveOrigins.Count == 0 && prior.JungleChestCenters.Count == 0) continue;
                foreach (Rectangle occupied in prior.Structures)
                    if (search.IntersectsWith(occupied)) { allowed = false; break; }
            }
            foreach (Rectangle occupied in Structures)
                if (search.IntersectsWith(occupied)) { allowed = false; break; }
            for (int col = search.Left; allowed && col < search.Right; col++)
                for (int row = search.Top; allowed && row < search.Bottom; row++)
                {
                    TileSnapshot tile = Cell(col, row);
                    allowed = !tile.HasTile || tile.TileType is not (225 or 41 or 481 or 43 or 482 or 44 or 483 or 226 or 203 or 112 or 25 or 70 or 151 or 21 or 31 or 467 or 12 or 665 or 639);
                }
            return allowed;
        }
    }
}
