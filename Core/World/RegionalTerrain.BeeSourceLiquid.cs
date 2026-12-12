using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        // 源在确定液量、最终墙和 Remix 分区后写入；母本只有在已有液体时才改变种类。
        private void ApplyBeeSourceLiquid((int X, int Y) at, bool insideBeeArea)
        {
            (int x, int y) = at;
            if (_settings.NotTheBees && insideBeeArea && y < _settings.Height - 180 && y <= _region._holeLavaLine + 2)
            {
                TileSnapshot tile = Cell(x, y);
                bool deepCoast = y > _region._rockLayer && (x < BeachDistance + 200 || x > _settings.Width - BeachDistance - 200);
                bool dungeonWall = tile.WallType is >= 7 and <= 9 or >= 94 and <= 99;
                ushort kind = deepCoast || dungeonWall ? (tile.LiquidType == LiquidID.Honey ? (ushort)LiquidID.Water : tile.LiquidType) : (ushort)LiquidID.Honey;
                if (tile.LiquidAmount > 0 && kind != tile.LiquidType) Cell(x, y, true).LiquidType = kind;
            }
        }
    }
}
