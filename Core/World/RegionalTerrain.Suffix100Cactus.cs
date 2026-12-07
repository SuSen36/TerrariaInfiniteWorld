using System;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private (int X, int Y) FindCactusFloor(int x, int y)
        {
            int root = x;
            while (Cell(root, y).HasTile && Cell(root, y).TileType == 80)
            {
                y++;
                if (Cell(root, y).HasTile && Cell(root, y).TileType == 80) continue;
                if (root >= x && Cell(root - 1, y).HasTile && Cell(root - 1, y).TileType == 80 && Cell(root - 1, y - 1).HasTile && Cell(root - 1, y - 1).TileType == 80) root--;
                if (root <= x && Cell(root + 1, y).HasTile && Cell(root + 1, y).TileType == 80 && Cell(root + 1, y - 1).HasTile && Cell(root + 1, y - 1).TileType == 80) root++;
            }
            return (root, y);
        }

        private void GrowCoastalCactus(int x, int y)
        {
            TileSnapshot tile = Cell(x, y);
            bool eligible = tile.HasTile && !tile.Inactive && !tile.HalfBlock && tile.TileType is 53 or 80 or 112 or 116 or 234 && Cell(x, y - 1).LiquidAmount == 0;
            if (eligible && (_settings.Remix && y > _region._worldSurface || !HasCoastalWater((x, y), CoastalWaterCheck.Cactus)))
            {
                if (tile.TileType == 80) GrowArm(x, y);
                else if (!Cell(x, y - 1).HasTile && !Cell(x - 1, y - 1).HasTile && !Cell(x + 1, y - 1).HasTile)
                {
                    int cacti = 0, sand = 0;
                    for (int col = x - 6; col <= x + 6; col++)
                    for (int row = y - 3; row <= y + 1; row++)
                    {
                        TileSnapshot nearby = Cell(col, row);
                        if (!nearby.HasTile) continue;
                        if (nearby.TileType == 80) cacti++;
                        if (nearby.TileType is 53 or 112 or 116 or 234 || ((ICoastalPlantRules)_settings.StructureRules).CanGrowCactus(nearby.TileType)) sand++;
                    }
                    if (cacti < 4 && sand > 10)
                    {
                        if (_random.Next(2) == 0) Cell(x, y, true).Slope = 0;
                        AddSegment(x, y - 1);
                    }
                }
            }

            void AddSegment(int col, int row)
            {
                ref TileSnapshot segment = ref Cell(col, row, true);
                segment.HasTile = true;
                segment.TileType = 80;
                FrameDecorationSquare(col, row);
            }

            void GrowArm(int col, int row)
            {
                (int root, int floor) = FindCactusFloor(col, row);
                int height = floor - 1 - row, side = col - root, size = 0;
                for (int cx = root - 2; cx <= root + 2; cx++)
                for (int cy = floor - 12; cy < floor; cy++)
                    if (Cell(cx, cy).HasTile && Cell(cx, cy).TileType == 80) size++;
                if (size < _random.Next(11, _settings.Drunk ? 20 : 13))
                {
                    if (side == 0 && height == 0)
                    {
                        if (!Cell(col, row - 1).HasTile) AddSegment(col, row - 1);
                    }
                    else if (side == 0)
                    {
                        int direction = _random.Next(3) - 1;
                        bool growSide = direction != 1 && Cell(col, row - 1).HasTile && Cell(col, row - 1).TileType == 80;
                        int dx = direction == -1 ? -1 : 1;
                        if (growSide && !Cell(col + dx, row).HasTile && !Cell(col + 2 * dx, row + 1).HasTile && !Cell(col + dx, row - 1).HasTile && !Cell(col + dx, row + 1).HasTile && !Cell(col + 2 * dx, row).HasTile) AddSegment(col + dx, row);
                        else if (height < _random.Next(2, 8) && !(Cell(col + 1, row - 1).HasTile && Cell(col + 1, row - 1).TileType == 80) && !Cell(col, row - 1).HasTile) AddSegment(col, row - 1);
                    }
                    else if (!Cell(col, row - 1).HasTile && !Cell(col, row - 2).HasTile && !Cell(col + side, row - 1).HasTile && Cell(col - side, row - 1).HasTile && Cell(col - side, row - 1).TileType == 80) AddSegment(col, row - 1);
                }
            }
        }

        private void FrameCoastalCactus(int x, int y)
        {
            (int root, int floor) = FindCactusFloor(x, y);
            TileSnapshot ground = Cell(root, floor);
            int side = x - root;
            int left = ActiveType(x - 1, y), right = ActiveType(x + 1, y), up = ActiveType(x, y - 1), down = ActiveType(x, y + 1);
            bool supported = ground.HasTile && !ground.Inactive && !ground.HalfBlock && ground.Slope == 0 && IsCactusGround(ground.TileType);
            supported &= side != 0 ? down == 80 || left == 80 || right == 80 : down == 80 || down >= 0 && IsCactusGround((ushort)down);
            if (!supported) KillCoastalDecoration(x, y);
            else
            {
                TileSnapshot tile = Cell(x, y);
                int fx = tile.FrameX, fy = tile.FrameY;
                if (up == 227) up = 80;
                if (side == 0)
                {
                    bool west = left == 80 && ActiveType(x - 1, y + 1) != 80 && Cell(x - 2, y).TileType != 80;
                    bool east = right == 80 && ActiveType(x + 1, y + 1) != 80;
                    fx = west ? (east ? 90 : 72) : (east ? 18 : 0);
                    fy = up != 80 ? 0 : west || east || down >= 0 && LateSolid((ushort)down) ? 36 : 18;
                }
                else if (side is -1 or 1)
                {
                    bool joined = (side == -1 ? right : left) == 80;
                    fx = side == -1 ? 54 : 36;
                    fy = up == 80 ? 18 : 0;
                    if (joined && down != 80)
                    {
                        fy = 36;
                        if (up != 80)
                        {
                            fx = 108;
                            if (side == 1) fy = 18;
                        }
                    }
                }
                if (tile.FrameX != fx || tile.FrameY != fy)
                {
                    ref TileSnapshot target = ref Cell(x, y, true);
                    target.FrameX = (short)fx;
                    target.FrameY = (short)fy;
                    FrameDecorationTile(x - 1, y);
                    FrameDecorationTile(x, y - 1);
                    FrameDecorationTile(x, y + 1);
                    FrameDecorationTile(x + 1, y);
                }
            }

            int ActiveType(int col, int row) => Cell(col, row).HasTile ? Cell(col, row).TileType : -1;
            bool IsCactusGround(ushort type) => type is 53 or 112 or 116 or 234 || ((ICoastalPlantRules)_settings.StructureRules).CanGrowCactus(type);
        }
    }
}
