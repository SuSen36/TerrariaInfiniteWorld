using System.Collections.Generic;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal readonly record struct CrackedBrickEffect(GlobalTilePosition Tile, ushort BrickType, bool Wet = false, ushort Liquid = default);
    internal readonly List<CrackedBrickEffect> CrackedBrickEffects = new();
    internal int PublishedCrackedBrickEffects { get; set; }

    internal sealed partial class BatchField
    {

        internal bool SmoothCanKill(int x, int y)
        {
            TileSnapshot tile = Cell(x, y), above = Cell(x, y - 1);
            bool allowed = tile.HasTile;
            if (above.HasTile)
            {
                ushort type = above.TileType;
                if (type is 21 or 26 or 72 or 77 or 88 or 467 or 488) allowed = false;
                else if (tile.TileType != type && TileID.Sets.IsATreeTrunk[type])
                    allowed &= above.FrameY >= 198 || above.FrameX == 66 && above.FrameY is >= 0 and <= 44 || above.FrameX == 88 && above.FrameY is >= 66 and <= 110;
                else if (type == 323 && tile.TileType != type && above.FrameX is 66 or 220) allowed = false;
                else if (type == 80 && tile.TileType != type && above.FrameX / 18 is 0 or 1 or 4 or 5) allowed = false;
            }
            return allowed;
        }
    }
}
