using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal sealed partial class BatchField
    {

        private void FrameBrokenTrapBoulder(int x, int y)
        {
            TileSnapshot tile = Cell(x, y);
            int offset = tile.FrameX / 18;
            int style = offset > 1 ? 36 : 0;
            int left = x - offset + style / 18;
            int top = y - tile.FrameY % 36 / 18;
            if (!_breakingCoastalObject && tile.HasTile && InsideDecorationRegion(left, top - 1) && InsideDecorationRegion(left + 1, top + 2))
            {
                bool intact = true;
                for (int col = left; col < left + 2; col++)
                for (int row = top; row < top + 2; row++)
                {
                    TileSnapshot part = Cell(col, row);
                    intact &= part.HasTile && part.TileType == tile.TileType && part.FrameX == (col - left) * 18 + style && part.FrameY == (row - top) * 18 + tile.FrameY / 36 * 36;
                }
                if (!intact || !CoastalSupport(left, top + 2) && !CoastalSupport(left + 1, top + 2) &&
                    !ProtectsBoulder(Cell(left, top - 1).TileType) && !ProtectsBoulder(Cell(left + 1, top - 1).TileType))
                {
                    _breakingCoastalObject = true;
                    for (int col = left; col < left + 2; col++)
                    for (int row = top; row < top + 2; row++)
                        if (Cell(col, row).TileType == tile.TileType) KillDecorationTile(col, row);
                    _breakingCoastalObject = false;
                }
            }

            bool ProtectsBoulder(ushort type) => _settings.DecorationRules.BasicChest[type] || type is 88 or 441 or 468 or 470 or 475;
        }
    }
}
